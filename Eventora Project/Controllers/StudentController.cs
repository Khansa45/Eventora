using Eventora_Project.Caching;
using Eventora_Project.Models;
using Eventora_Project.Repositories.Interfaces;
using Eventora_Project.Repositories.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using System.Text.Json;

namespace Eventora_Project.Controllers
{
    [Authorize(Roles = "Student")]
    public class StudentController : Controller
    {
        private const string RecentlyViewedEventsSessionKeyPrefix = "RecentlyViewedEventIds";
        private const int RecentlyViewedEventsMaxCount = 5;

        private readonly IEventRepository _events;
        private readonly IRegistrationRepository _registrations;
        private readonly CategoryCache _categories;
        private readonly UserManager<ApplicationUser> _userManager;

        public StudentController(
            IEventRepository events,
            IRegistrationRepository registrations,
            CategoryCache categories,
            UserManager<ApplicationUser> userManager)
        {
            _events = events;
            _registrations = registrations;
            _categories = categories;
            _userManager = userManager;
        }

        public async Task<IActionResult> Dashboard(string? search = null, int categoryId = 0)
        {
            var approvedEvents = await _events.GetApprovedAsync(search, categoryId);

            var userId = _userManager.GetUserId(User);
            var registrations = string.IsNullOrEmpty(userId)
                ? new List<Registration>()
                : await _registrations.GetByStudentWithEventAsync(userId);

            ViewBag.MyRegistrations = registrations;
            ViewBag.RegisteredEventIds = registrations.Select(r => r.EventId).ToList();
            ViewBag.Categories = await _categories.GetOrderedAsync();
            ViewBag.RecentlyViewedEvents = await GetRecentlyViewedEventsAsync();

            return View("StdDashboard", approvedEvents);
        }

        public async Task<IActionResult> MyRegistrations() => await Dashboard();

        [HttpGet]
        public async Task<IActionResult> EventDetailsPartial(int id)
        {
            var approvedEvent = await _events.GetApprovedByIdAsync(id);
            if (approvedEvent == null)
                return NotFound();

            TrackRecentlyViewedEvent(id);

            var userId = _userManager.GetUserId(User);
            ViewBag.IsRegistered = !string.IsNullOrEmpty(userId)
                && await _registrations.ExistsForStudentAsync(id, userId);

            return PartialView("_StudentEventDetails", approvedEvent);
        }

        [HttpGet]
        public async Task<IActionResult> EventListPartial(string? search = null, int categoryId = 0)
        {
            var approvedEvents = await _events.GetApprovedAsync(search, categoryId);

            var userId = _userManager.GetUserId(User);
            var registrations = string.IsNullOrEmpty(userId)
                ? new List<Registration>()
                : await _registrations.GetByStudentWithEventAsync(userId);

            ViewBag.RegisteredEventIds = registrations.Select(r => r.EventId).ToList();
            return PartialView("_StudentEventList", approvedEvents);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RegisterEvent(int eventId)
        {
            var userId = _userManager.GetUserId(User);
            if (string.IsNullOrEmpty(userId))
                return AuthenticationRequiredResult();

            if (await _registrations.ExistsForStudentAsync(eventId, userId))
            {
                const string message = "You are already registered for this event.";
                return RegistrationResult(false, message, eventId);
            }

            try
            {
                var outcome = await _registrations.TryRegisterWithSeatDecrementAsync(
                    eventId,
                    userId,
                    DateTime.Now);

                var message = GetRegistrationMessage(outcome);
                return RegistrationResult(outcome == RegistrationOutcome.Success, message, eventId);
            }
            catch (Exception)
            {
                return RegistrationResult(false, "Registration could not be completed. Please try again.", eventId);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelRegistration(int registrationId)
        {
            var userId = _userManager.GetUserId(User);
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            var registration = await _registrations.GetByIdAndStudentAsync(registrationId, userId);

            if (registration == null)
            {
                TempData["Error"] = "Registration not found.";
                return RedirectToAction(nameof(Dashboard));
            }

            try
            {
                var outcome = await _registrations.CancelOwnedWithSeatReturnAsync(registrationId, userId);

                switch (outcome)
                {
                    case CancellationOutcome.Success:
                        TempData["Success"] = "Registration cancelled.";
                        break;
                    case CancellationOutcome.SeatRestoreFailed:
                        TempData["Error"] = "Registration could not be cancelled because the event seat count could not be updated. Please refresh and try again.";
                        break;
                    case CancellationOutcome.RegistrationNotFound:
                        TempData["Error"] = "Registration not found.";
                        break;
                }
            }
            catch (Exception)
            {
                TempData["Error"] = "Registration could not be cancelled. Please try again.";
            }

            return RedirectToAction(nameof(Dashboard));
        }

        private bool IsAjaxRequest()
        {
            return Request.Headers["X-Requested-With"] == "XMLHttpRequest";
        }

        private IActionResult AuthenticationRequiredResult()
        {
            if (!IsAjaxRequest())
                return Challenge();

            return new JsonResult(new { success = false, message = "Authentication required." })
            {
                StatusCode = 401
            };
        }

        private IActionResult RegistrationResult(bool success, string message, int eventId)
        {
            if (!IsAjaxRequest())
            {
                if (success)
                    TempData["Success"] = message;
                else
                    TempData["Error"] = message;

                return RedirectToAction(nameof(Dashboard));
            }

            return Json(new { success, message, eventId });
        }

        private static string GetRegistrationMessage(RegistrationOutcome outcome)
        {
            return outcome switch
            {
                RegistrationOutcome.Success => "You are registered for the event!",
                RegistrationOutcome.Duplicate => "You are already registered for this event.",
                RegistrationOutcome.NotFound => "Event not found.",
                RegistrationOutcome.NotApproved => "This event is not open for registration.",
                RegistrationOutcome.NoSeats => "No seats are available for this event.",
                _ => "Registration could not be completed. Please try again."
            };
        }

        private string? GetRecentlyViewedEventsSessionKey()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return string.IsNullOrWhiteSpace(userId)
                ? null
                : $"{RecentlyViewedEventsSessionKeyPrefix}:{userId}";
        }

        private List<int> GetRecentlyViewedEventIds()
        {
            var sessionKey = GetRecentlyViewedEventsSessionKey();
            if (string.IsNullOrWhiteSpace(sessionKey))
                return new List<int>();

            var sessionValue = HttpContext.Session.GetString(sessionKey);
            if (string.IsNullOrWhiteSpace(sessionValue))
                return new List<int>();

            try
            {
                var ids = JsonSerializer.Deserialize<List<int>>(sessionValue);
                return ids?
                    .Where(id => id > 0)
                    .Distinct()
                    .Take(RecentlyViewedEventsMaxCount)
                    .ToList() ?? new List<int>();
            }
            catch (JsonException)
            {
                HttpContext.Session.Remove(sessionKey);
                return new List<int>();
            }
        }

        private void TrackRecentlyViewedEvent(int eventId)
        {
            if (eventId <= 0)
                return;

            var sessionKey = GetRecentlyViewedEventsSessionKey();
            if (string.IsNullOrWhiteSpace(sessionKey))
                return;

            var ids = GetRecentlyViewedEventIds();
            ids.RemoveAll(id => id == eventId);
            ids.Insert(0, eventId);

            if (ids.Count > RecentlyViewedEventsMaxCount)
                ids = ids.Take(RecentlyViewedEventsMaxCount).ToList();

            HttpContext.Session.SetString(sessionKey, JsonSerializer.Serialize(ids));
        }

        private async Task<List<Event>> GetRecentlyViewedEventsAsync()
        {
            var ids = GetRecentlyViewedEventIds();
            if (ids.Count == 0)
                return new List<Event>();

            var events = new List<Event>();
            var validIds = new List<int>();

            foreach (var id in ids)
            {
                var approvedEvent = await _events.GetApprovedByIdAsync(id);
                if (approvedEvent == null)
                    continue;

                events.Add(approvedEvent);
                validIds.Add(id);
            }

            var sessionKey = GetRecentlyViewedEventsSessionKey();
            if (!string.IsNullOrWhiteSpace(sessionKey))
            {
                if (validIds.Count == 0)
                {
                    HttpContext.Session.Remove(sessionKey);
                }
                else if (!validIds.SequenceEqual(ids))
                {
                    HttpContext.Session.SetString(sessionKey, JsonSerializer.Serialize(validIds));
                }
            }

            return events;
        }
    }
}
