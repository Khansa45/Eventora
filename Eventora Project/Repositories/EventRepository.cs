using Dapper;
using Eventora_Project.Data;
using Eventora_Project.Models;
using Eventora_Project.Repositories.Interfaces;
using Eventora_Project.Repositories.Results;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Eventora_Project.Repositories
{
    public class EventRepository : IEventRepository
    {
        private readonly ApplicationDbContext _context;
        private readonly IConfiguration _configuration;

        public EventRepository(ApplicationDbContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        public async Task<List<Event>> GetAllForAdminAsync()
        {
            return await _context.Events
                .Include(e => e.Category)
                .Include(e => e.SocietyHead)
                .Include(e => e.Registrations)
                .OrderByDescending(e => e.Id)
                .ToListAsync();
        }

        public async Task<List<Event>> GetForSocietyHeadAsync(string societyHeadId)
        {
            return await _context.Events
                .Include(e => e.Category)
                .Include(e => e.Registrations)
                .Where(e => e.SocietyHeadId == societyHeadId)
                .OrderByDescending(e => e.EventDate)
                .ToListAsync();
        }

        public async Task<List<Event>> GetApprovedAsync(string? search, int categoryId)
        {
            IQueryable<Event> eventsQuery = _context.Events
                .Include(e => e.Category)
                .Where(e => e.Status == "Approved");

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                eventsQuery = eventsQuery.Where(e =>
                    e.Title.ToLower().Contains(term) ||
                    e.City.ToLower().Contains(term));
            }

            if (categoryId > 0)
            {
                eventsQuery = eventsQuery.Where(e => e.CategoryId == categoryId);
            }

            return await eventsQuery
                .OrderBy(e => e.EventDate)
                .ToListAsync();
        }

        public async Task<Event?> GetApprovedByIdAsync(int id)
        {
            return await _context.Events
                .AsNoTracking()
                .Include(e => e.Category)
                .FirstOrDefaultAsync(e => e.Id == id && e.Status == "Approved");
        }

        public async Task<Event?> GetOwnedByIdAsync(int id, string societyHeadId)
        {
            var connectionString = _configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("DefaultConnection is not configured.");

            await using var connection = new SqlConnection(connectionString);

            const string sql = @"
SELECT [Id],
       [Title],
       [Description],
       [EventDate],
       [Venue],
       [City],
       [AvailableSeats],
       [TotalCapacity],
       [Status],
       [CategoryId],
       [SocietyHeadId]
FROM [Events]
WHERE [Id] = @Id AND [SocietyHeadId] = @SocietyHeadId;";

            return await connection.QueryFirstOrDefaultAsync<Event>(
                sql,
                new { Id = id, SocietyHeadId = societyHeadId });
        }

        public async Task AddAsync(Event entity)
        {
            _context.Events.Add(entity);
            await _context.SaveChangesAsync();
        }

        public async Task<EventStatusUpdateResult> UpdateStatusAsync(
            int id,
            string expectedStatus,
            string newStatus)
        {
            var connectionString = _configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("DefaultConnection is not configured.");

            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync();

            const string updateSql = @"
UPDATE [Events]
SET [Status] = @NewStatus
OUTPUT DELETED.[Title], DELETED.[SocietyHeadId]
WHERE [Id] = @Id AND [Status] = @ExpectedStatus;";

            var updated = (await connection.QueryAsync<UpdatedEventRow>(
                updateSql,
                new { Id = id, ExpectedStatus = expectedStatus, NewStatus = newStatus })).FirstOrDefault();

            if (updated != null)
            {
                return new EventStatusUpdateResult(
                    EventStatusUpdateResultKind.Updated,
                    updated.Title,
                    updated.SocietyHeadId);
            }

            const string existingSql = @"
SELECT [Title], [Status]
FROM [Events]
WHERE [Id] = @Id;";

            var existing = await connection.QueryFirstOrDefaultAsync<ExistingEventRow>(
                existingSql,
                new { Id = id });

            if (existing == null)
            {
                return new EventStatusUpdateResult(EventStatusUpdateResultKind.NotFound, null);
            }

            return new EventStatusUpdateResult(EventStatusUpdateResultKind.Conflict, existing.Title);
        }

        public async Task<EventEditResult> UpdateOwnedEventAndRecalculateSeatsAsync(
            Event model,
            int newCapacity,
            string societyHeadId)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var updated = await _context.Database.ExecuteSqlInterpolatedAsync($@"
UPDATE e
SET Title = {model.Title ?? string.Empty},
    Description = {model.Description ?? string.Empty},
    EventDate = {model.EventDate},
    Venue = {model.Venue ?? string.Empty},
    City = {model.City ?? string.Empty},
    CategoryId = {model.CategoryId},
    Status = {"Pending"},
    TotalCapacity = {newCapacity},
    AvailableSeats = {newCapacity} - (
        SELECT COUNT(*) FROM Registrations r
        WHERE r.EventId = e.Id AND r.Status = {"Confirmed"})
FROM Events e
WHERE e.Id = {model.Id} AND e.SocietyHeadId = {societyHeadId}
  AND {newCapacity} >= (
        SELECT COUNT(*) FROM Registrations r
        WHERE r.EventId = e.Id AND r.Status = {"Confirmed"});");

                if (updated == 1)
                {
                    await transaction.CommitAsync();
                    return new EventEditResult(EventEditOutcome.Updated, 0);
                }

                var ownedExists = await _context.Events.AsNoTracking()
                    .AnyAsync(e => e.Id == model.Id && e.SocietyHeadId == societyHeadId);

                var confirmedRegistrations = await _context.Registrations
                    .CountAsync(r => r.EventId == model.Id && r.Status == "Confirmed");

                await transaction.RollbackAsync();

                if (!ownedExists)
                {
                    return new EventEditResult(EventEditOutcome.NotFoundOrNotOwned, confirmedRegistrations);
                }

                if (newCapacity < confirmedRegistrations)
                {
                    return new EventEditResult(EventEditOutcome.CapacityBelowRegistrations, confirmedRegistrations);
                }

                return new EventEditResult(EventEditOutcome.NotFoundOrNotOwned, confirmedRegistrations);
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        public async Task<EventDeleteResult> DeleteWithRegistrationsAsync(int id)
        {
            var connectionString = _configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("DefaultConnection is not configured.");

            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            try
            {
                const string deleteSql = @"
DECLARE @deleted TABLE ([Title] nvarchar(120));

DELETE FROM [Events]
OUTPUT DELETED.[Title] INTO @deleted([Title])
WHERE [Id] = @Id
  AND NOT EXISTS (
      SELECT 1
      FROM [Registrations]
      WHERE [EventId] = @Id);

SELECT [Title] FROM @deleted;";

                var title = await connection.QueryFirstOrDefaultAsync<string>(
                    new CommandDefinition(deleteSql, new { Id = id }, transaction));

                if (title != null)
                {
                    await transaction.CommitAsync();
                    return new EventDeleteResult(EventDeleteOutcome.Deleted, title);
                }

                var existing = await connection.QueryFirstOrDefaultAsync<EventDeleteState>(
                    new CommandDefinition(@"
SELECT e.[Title], COUNT(r.[Id]) AS [RegistrationCount]
FROM [Events] e
LEFT JOIN [Registrations] r ON r.[EventId] = e.[Id]
WHERE e.[Id] = @Id
GROUP BY e.[Title];", new { Id = id }, transaction));

                await transaction.RollbackAsync();

                if (existing == null)
                {
                    return new EventDeleteResult(EventDeleteOutcome.NotFound, null);
                }

                if (existing.RegistrationCount > 0)
                {
                    return new EventDeleteResult(EventDeleteOutcome.HasRegistrations, existing.Title);
                }

                return new EventDeleteResult(EventDeleteOutcome.NotFound, existing.Title);
            }
            catch (SqlException ex) when (ex.Number == 547)
            {
                await transaction.RollbackAsync();

                var existingTitle = await connection.QueryFirstOrDefaultAsync<string>(
                    new CommandDefinition("SELECT [Title] FROM [Events] WHERE [Id] = @Id;", new { Id = id }));
                if (existingTitle == null)
                {
                    return new EventDeleteResult(EventDeleteOutcome.NotFound, null);
                }

                return new EventDeleteResult(EventDeleteOutcome.HasRegistrations, existingTitle);
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        public async Task<EventDeleteResult> DeleteOwnedWithRegistrationsAsync(int id, string societyHeadId)
        {
            var ev = await _context.Events
                .Include(e => e.Registrations)
                .FirstOrDefaultAsync(e => e.Id == id && e.SocietyHeadId == societyHeadId);

            if (ev == null)
            {
                return new EventDeleteResult(EventDeleteOutcome.NotFound, null);
            }

            var title = ev.Title;
            _context.Registrations.RemoveRange(ev.Registrations);
            _context.Events.Remove(ev);
            await _context.SaveChangesAsync();
            return new EventDeleteResult(EventDeleteOutcome.Deleted, title);
        }

        private sealed class UpdatedEventRow
        {
            public string? Title { get; set; }
            public string? SocietyHeadId { get; set; }
        }

        private sealed class ExistingEventRow
        {
            public string? Title { get; set; }
            public string? Status { get; set; }
        }

        private sealed class EventDeleteState
        {
            public string? Title { get; set; }
            public int RegistrationCount { get; set; }
        }
    }
}
