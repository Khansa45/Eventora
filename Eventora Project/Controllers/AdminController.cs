using System.Security.Claims;
using Eventora_Project.Authorization;
using Eventora_Project.Caching;
using Eventora_Project.Models;
using Eventora_Project.Repositories.Interfaces;
using Eventora_Project.Repositories.Results;
using Eventora_Project.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Eventora_Project.Controllers
{
    [Authorize(Roles = "Admin")]
    public class AdminController : Controller
    {
        private const int MaxCategoryNameLength = 50;
        private const int DefaultRegistrationPageSize = 20;
        private const int MaxRegistrationPageSize = 50;
        private const int DefaultUserPageSize = 10;
        private const int MaxUserPageSize = 50;
        private const string CategoryEventForeignKeyName = "FK_Events_Categories_CategoryId";
        private const string CategoryInUseMessage = "This category cannot be deleted because existing events still use it.";

        private readonly IEventRepository _events;
        private readonly IRegistrationRepository _registrations;
        private readonly IEventStatusNotificationSender _notificationSender;
        private readonly ICategoryRepository _categories;
        private readonly CategoryCache _categoryCache;
        private readonly IUserManagementRepository _users;
        private readonly IUserRoleManagementService _userRoles;

        public AdminController(
            IEventRepository events,
            IRegistrationRepository registrations,
            IEventStatusNotificationSender notificationSender,
            ICategoryRepository categories,
            CategoryCache categoryCache,
            IUserManagementRepository users,
            IUserRoleManagementService userRoles)
        {
            _events = events;
            _registrations = registrations;
            _notificationSender = notificationSender;
            _categories = categories;
            _categoryCache = categoryCache;
            _users = users;
            _userRoles = userRoles;
        }

        // READ: All events & stats
        public async Task<IActionResult> Dashboard()
        {
            var allEvents = await _events.GetAllForAdminAsync();

            ViewBag.TotalEvents = allEvents.Count;
            ViewBag.PendingCount = allEvents.Count(e => e.Status == "Pending");
            ViewBag.ApprovedCount = allEvents.Count(e => e.Status == "Approved");
            ViewBag.RejectedCount = allEvents.Count(e => e.Status == "Rejected");
            ViewBag.Categories = await _categories.GetOrderedByNameAsync();
            return View("AdminDashboard", allEvents);
        }

        [HttpGet]
        [Authorize(Policy = AuthorizationPolicies.CanManageUsers)]
        public async Task<IActionResult> Users(
            string? search = null,
            string? role = null,
            string? status = null,
            int page = 1,
            int pageSize = DefaultUserPageSize)
        {
            if (page <= 0 || pageSize <= 0 || pageSize > MaxUserPageSize)
            {
                return BadRequest(new { message = "Invalid pagination parameters." });
            }

            var normalizedSearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
            var normalizedRole = NormalizeUserFilter(role);
            var normalizedStatus = NormalizeUserFilter(status);
            var result = await _users.GetUsersAsync(normalizedSearch, normalizedRole, normalizedStatus, page, pageSize);

            ViewBag.Search = normalizedSearch;
            ViewBag.RoleFilter = normalizedRole ?? "All";
            ViewBag.StatusFilter = normalizedStatus ?? "All";
            ViewBag.PageSize = result.PageSize;

            return View("Users", result);
        }

        [HttpGet]
        [Authorize(Policy = AuthorizationPolicies.CanManageUsers)]
        public async Task<IActionResult> UserDetails(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return NotFound(new { message = "User not found." });
            }

            var user = await _users.GetUserDetailsAsync(id.Trim());
            if (user == null)
            {
                return NotFound(new { message = "User not found." });
            }

            ViewBag.CurrentAdminUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return View("UserDetails", user);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = AuthorizationPolicies.CanManageUsers)]
        public async Task<IActionResult> ChangeUserRole(string userId, string role)
        {
            if (string.IsNullOrWhiteSpace(userId))
            {
                TempData["Error"] = "User not found.";
                return RedirectToAction(nameof(Users));
            }

            var currentAdminUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _userRoles.ChangeRoleAsync(userId.Trim(), role?.Trim() ?? string.Empty, currentAdminUserId ?? string.Empty);

            switch (result.Outcome)
            {
                case UserRoleChangeOutcome.Succeeded:
                    TempData["Success"] = result.Message;
                    break;
                case UserRoleChangeOutcome.AlreadyInRole:
                    TempData["Info"] = result.Message;
                    break;
                case UserRoleChangeOutcome.NotFound:
                    TempData["Error"] = result.Message;
                    return RedirectToAction(nameof(Users));
                default:
                    TempData["Error"] = result.Message;
                    break;
            }

            return RedirectToAction(nameof(UserDetails), new { id = userId.Trim() });
        }

        // UPDATE: Approve Event
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = AuthorizationPolicies.CanApproveEvents)]
        public async Task<IActionResult> ApproveEvent(int id)
        {
            var result = await _events.UpdateStatusAsync(id, "Pending", "Approved");
            if (result.Kind == EventStatusUpdateResultKind.NotFound)
            {
                TempData["Error"] = "Event not found.";
            }
            else if (result.Kind == EventStatusUpdateResultKind.Conflict)
            {
                TempData["Error"] = $"'{result.Title}' is no longer pending.";
            }
            else if (result.Kind == EventStatusUpdateResultKind.Updated)
            {
                TempData["Success"] = $"'{result.Title}' approved!";
                await _notificationSender.SendStatusChangedAsync(
                    result.SocietyHeadId,
                    result.Title,
                    "Approved",
                    HttpContext.RequestAborted);
            }

            return RedirectToAction(nameof(Dashboard));
        }

        // UPDATE: Reject Event
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = AuthorizationPolicies.CanApproveEvents)]
        public async Task<IActionResult> RejectEvent(int id)
        {
            var result = await _events.UpdateStatusAsync(id, "Pending", "Rejected");
            if (result.Kind == EventStatusUpdateResultKind.NotFound)
            {
                TempData["Error"] = "Event not found.";
            }
            else if (result.Kind == EventStatusUpdateResultKind.Conflict)
            {
                TempData["Error"] = $"'{result.Title}' is no longer pending.";
            }
            else if (result.Kind == EventStatusUpdateResultKind.Updated)
            {
                TempData["Success"] = $"'{result.Title}' rejected.";
                await _notificationSender.SendStatusChangedAsync(
                    result.SocietyHeadId,
                    result.Title,
                    "Rejected",
                    HttpContext.RequestAborted);
            }

            return RedirectToAction(nameof(Dashboard));
        }

        // DELETE: Delete any event
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = AuthorizationPolicies.CanDeleteEvents)]
        public async Task<IActionResult> DeleteEvent(int id)
        {
            var result = await _events.DeleteWithRegistrationsAsync(id);
            if (result.Outcome == EventDeleteOutcome.NotFound)
            {
                TempData["Error"] = "Event not found.";
            }
            else if (result.Outcome == EventDeleteOutcome.HasRegistrations)
            {
                TempData["Error"] = $"'{result.Title}' cannot be deleted because students have already registered for it.";
            }
            else
            {
                TempData["Success"] = $"'{result.Title}' deleted.";
            }

            return RedirectToAction(nameof(Dashboard));
        }

        [HttpGet]
        [Authorize(Policy = AuthorizationPolicies.CanViewRegistrations)]
        public async Task<IActionResult> Registrations()
        {
            var events = await _events.GetAllForAdminAsync();
            ViewBag.RegistrationPageSize = DefaultRegistrationPageSize;
            ViewBag.MaxRegistrationPageSize = MaxRegistrationPageSize;
            return View("Registrations", events);
        }

        [HttpGet]
        [Authorize(Policy = AuthorizationPolicies.CanViewRegistrations)]
        public async Task<IActionResult> RegistrationOverview(
            int eventId,
            int page = 1,
            int pageSize = DefaultRegistrationPageSize)
        {
            if (eventId <= 0 || page <= 0 || pageSize <= 0 || pageSize > MaxRegistrationPageSize)
            {
                return BadRequest(new { message = "Invalid event or pagination parameters." });
            }

            var overview = await _registrations.GetOverviewForEventAsync(eventId, page, pageSize);
            if (overview == null)
            {
                return NotFound(new { message = "Event not found." });
            }

            return new JsonResult(new
            {
                eventId = overview.EventId,
                page = overview.Page,
                pageSize = overview.PageSize,
                totalCount = overview.TotalCount,
                registrations = overview.Items.Select(item => new
                {
                    registrationId = item.RegistrationId,
                    studentName = item.StudentName,
                    registeredAt = item.RegisteredAt,
                    status = item.Status
                })
                .ToList()
            })
            {
                StatusCode = 200
            };
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = AuthorizationPolicies.CanManageCategories)]
        public async Task<IActionResult> CreateCategory(string? name)
        {
            if (!TryNormalizeCategoryName(name, out var normalizedName))
            {
                return CategoryResult(false, $"Category name is required and cannot exceed {MaxCategoryNameLength} characters.");
            }

            if (await _categories.NameExistsAsync(normalizedName))
            {
                return CategoryResult(false, "A category with this name already exists.");
            }

            var category = new Category { Name = normalizedName };
            await _categories.AddAsync(category);
            _categoryCache.Invalidate();

            return CategoryResult(true, $"Category '{normalizedName}' created.", category.Id, category.Name);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = AuthorizationPolicies.CanManageCategories)]
        public async Task<IActionResult> EditCategory(int id, string? name)
        {
            if (id <= 0 || !TryNormalizeCategoryName(name, out var normalizedName))
            {
                return CategoryResult(false, "A valid category and name are required.");
            }

            var category = await _categories.GetByIdAsync(id);
            if (category == null)
            {
                return CategoryResult(false, "Category not found.");
            }

            if (await _categories.NameExistsAsync(normalizedName, id))
            {
                return CategoryResult(false, "A category with this name already exists.");
            }

            category.Name = normalizedName;
            await _categories.UpdateAsync(category);
            _categoryCache.Invalidate();

            return CategoryResult(true, $"Category '{normalizedName}' updated.", category.Id, category.Name);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = AuthorizationPolicies.CanManageCategories)]
        public async Task<IActionResult> DeleteCategory(int id)
        {
            if (id <= 0)
            {
                return CategoryResult(false, "Category not found.");
            }

            var category = await _categories.GetByIdAsync(id);
            if (category == null)
            {
                return CategoryResult(false, "Category not found.");
            }

            if (await _categories.HasEventsAsync(id))
            {
                return CategoryResult(false, CategoryInUseMessage);
            }

            try
            {
                await _categories.DeleteAsync(category);
            }
            catch (DbUpdateException exception) when (IsCategoryEventForeignKeyViolation(exception))
            {
                return CategoryResult(false, CategoryInUseMessage);
            }

            _categoryCache.Invalidate();

            return CategoryResult(true, $"Category '{category.Name}' deleted.", category.Id, category.Name);
        }

        private static string? NormalizeUserFilter(string? value)
        {
            if (string.IsNullOrWhiteSpace(value) || string.Equals(value, "All", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return value.Trim();
        }

        private static bool TryNormalizeCategoryName(string? name, out string normalizedName)
        {
            normalizedName = name?.Trim() ?? string.Empty;
            return normalizedName.Length > 0 && normalizedName.Length <= MaxCategoryNameLength;
        }

        private static bool IsCategoryEventForeignKeyViolation(DbUpdateException exception)
        {
            for (Exception? current = exception; current != null; current = current.InnerException)
            {
                if (!current.Message.Contains(CategoryEventForeignKeyName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (current.Message.Contains("REFERENCE constraint", StringComparison.OrdinalIgnoreCase) ||
                    current.Message.Contains("FOREIGN KEY constraint", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private IActionResult CategoryResult(
            bool success,
            string message,
            int categoryId = 0,
            string? categoryName = null)
        {
            return new JsonResult(new
            {
                success,
                message,
                categoryId,
                name = categoryName
            })
            {
                StatusCode = success ? 200 : 400
            };
        }
    }
}





