using Eventora_Project.Data;
using Eventora_Project.Repositories.Interfaces;
using Eventora_Project.Repositories.Results;
using Microsoft.EntityFrameworkCore;

namespace Eventora_Project.Repositories
{
    public class UserManagementRepository : IUserManagementRepository
    {
        private const int DefaultPageSize = 10;
        private const int MaxPageSize = 50;

        private readonly ApplicationDbContext _context;

        public UserManagementRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<UserManagementPageResult> GetUsersAsync(
            string? search,
            string? role,
            string? status,
            int page,
            int pageSize)
        {
            var normalizedPage = page < 1 ? 1 : page;
            var normalizedPageSize = pageSize < 1 ? DefaultPageSize : Math.Min(pageSize, MaxPageSize);
            var now = DateTimeOffset.UtcNow;

            IQueryable<Models.ApplicationUser> query = _context.Users.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(u =>
                    (u.FullName != null && u.FullName.ToLower().Contains(term)) ||
                    (u.Email != null && u.Email.ToLower().Contains(term)) ||
                    (u.StudentIdNumber != null && u.StudentIdNumber.ToLower().Contains(term)));
            }

            if (!string.IsNullOrWhiteSpace(role) && !string.Equals(role, "All", StringComparison.OrdinalIgnoreCase))
            {
                var roleName = role.Trim();
                query = query.Where(u =>
                    _context.UserRoles.Any(ur =>
                        ur.UserId == u.Id &&
                        _context.Roles.Any(r => r.Id == ur.RoleId && r.Name == roleName)));
            }

            if (string.Equals(status, "Active", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(u => u.LockoutEnd == null || u.LockoutEnd <= now);
            }
            else if (string.Equals(status, "Locked", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(u => u.LockoutEnd != null && u.LockoutEnd > now);
            }

            var totalCount = await query.CountAsync();
            var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)normalizedPageSize);
            if (totalPages > 0 && normalizedPage > totalPages)
            {
                normalizedPage = totalPages;
            }

            var users = await query
                .OrderBy(u => u.FullName)
                .ThenBy(u => u.Email)
                .Skip((normalizedPage - 1) * normalizedPageSize)
                .Take(normalizedPageSize)
                .Select(u => new
                {
                    u.Id,
                    u.FullName,
                    u.Email,
                    u.StudentIdNumber,
                    u.EmailConfirmed,
                    u.LockoutEnd
                })
                .ToListAsync();

            var userIds = users.Select(u => u.Id).ToList();

            var roleRows = await (from ur in _context.UserRoles.AsNoTracking()
                                  join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
                                  where userIds.Contains(ur.UserId)
                                  select new { ur.UserId, RoleName = r.Name ?? string.Empty })
                .ToListAsync();

            var rolesByUser = roleRows
                .GroupBy(x => x.UserId)
                .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(x => x.RoleName).OrderBy(x => x).ToList());

            var items = users.Select(u =>
            {
                rolesByUser.TryGetValue(u.Id, out var roles);
                var isLocked = u.LockoutEnd.HasValue && u.LockoutEnd.Value > now;
                return new UserManagementListItem(
                    u.Id,
                    u.FullName ?? string.Empty,
                    u.Email ?? string.Empty,
                    u.StudentIdNumber,
                    roles ?? Array.Empty<string>(),
                    isLocked ? "Locked" : "Active",
                    u.EmailConfirmed);
            }).ToList();

            return new UserManagementPageResult(items, normalizedPage, normalizedPageSize, totalCount, totalPages);
        }

        public async Task<UserManagementDetail?> GetUserDetailsAsync(string userId, int recentCount = 5)
        {
            if (string.IsNullOrWhiteSpace(userId))
            {
                return null;
            }

            var normalizedRecentCount = recentCount < 1 ? 5 : Math.Min(recentCount, 20);
            var now = DateTimeOffset.UtcNow;

            var user = await _context.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => new
                {
                    u.Id,
                    u.FullName,
                    u.Email,
                    u.StudentIdNumber,
                    u.EmailConfirmed,
                    u.LockoutEnd
                })
                .FirstOrDefaultAsync();

            if (user == null)
            {
                return null;
            }

            var roles = await (from ur in _context.UserRoles.AsNoTracking()
                               join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
                               where ur.UserId == userId
                               select r.Name ?? string.Empty)
                .OrderBy(name => name)
                .ToListAsync();

            var totalEventsOwned = await _context.Events
                .AsNoTracking()
                .CountAsync(e => e.SocietyHeadId == userId);

            var totalRegistrations = await _context.Registrations
                .AsNoTracking()
                .CountAsync(r => r.StudentId == userId);

            var recentEvents = await _context.Events
                .AsNoTracking()
                .Where(e => e.SocietyHeadId == userId)
                .OrderByDescending(e => e.EventDate)
                .ThenByDescending(e => e.Id)
                .Take(normalizedRecentCount)
                .Select(e => new UserOwnedEventItem(e.Id, e.Title, e.EventDate, e.Status))
                .ToListAsync();

            var recentRegistrations = await _context.Registrations
                .AsNoTracking()
                .Where(r => r.StudentId == userId)
                .OrderByDescending(r => r.RegisteredAt)
                .ThenByDescending(r => r.Id)
                .Take(normalizedRecentCount)
                .Select(r => new UserRegistrationItem(
                    r.Id,
                    r.EventId,
                    r.Event != null ? r.Event.Title : string.Empty,
                    r.RegisteredAt,
                    r.Status))
                .ToListAsync();

            var isLocked = user.LockoutEnd.HasValue && user.LockoutEnd.Value > now;

            return new UserManagementDetail(
                user.Id,
                user.FullName ?? string.Empty,
                user.Email ?? string.Empty,
                user.StudentIdNumber,
                roles,
                isLocked ? "Locked" : "Active",
                user.EmailConfirmed,
                totalEventsOwned,
                totalRegistrations,
                recentEvents,
                recentRegistrations);
        }
    }
}
