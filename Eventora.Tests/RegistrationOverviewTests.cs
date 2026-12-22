using Eventora_Project.Data;
using Eventora_Project.Models;
using Eventora_Project.Repositories;
using Eventora_Project.Repositories.Results;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Eventora.Tests;

public class RegistrationOverviewTests
{
    [Fact]
    public async Task GetOverviewForEventAsync_ReturnsPaginatedProjectionsAndTotalCount()
    {
        var connectionString = CreateConnectionString();
        await using var context = CreateContext(connectionString);

        try
        {
            await context.Database.EnsureCreatedAsync();
            await SeedAsync(context);
            context.ChangeTracker.Clear();

            var repository = new RegistrationRepository(context);
            var result = await repository.GetOverviewForEventAsync(1, 2, 2);

            Assert.NotNull(result);
            Assert.Equal(1, result!.EventId);
            Assert.Equal(2, result.Page);
            Assert.Equal(2, result.PageSize);
            Assert.Equal(3, result.TotalCount);

            var item = Assert.Single(result.Items);
            Assert.Equal("Student A", item.StudentName);
            Assert.Equal("Confirmed", item.Status);
            Assert.Equal(new DateTime(2026, 12, 18, 9, 0, 0, DateTimeKind.Utc), item.RegisteredAt);
            Assert.Empty(context.ChangeTracker.Entries());

            var projectedFields = typeof(RegistrationOverviewItem)
                .GetProperties()
                .Select(property => property.Name)
                .OrderBy(name => name)
                .ToArray();
            Assert.Equal(
                new[] { "RegisteredAt", "RegistrationId", "Status", "StudentName" },
                projectedFields);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
            SqlConnection.ClearAllPools();
        }
    }

    [Fact]
    public async Task GetOverviewForEventAsync_WhenEventDoesNotExist_ReturnsNull()
    {
        var connectionString = CreateConnectionString();
        await using var context = CreateContext(connectionString);

        try
        {
            await context.Database.EnsureCreatedAsync();

            var repository = new RegistrationRepository(context);
            var result = await repository.GetOverviewForEventAsync(999, 1, 10);

            Assert.Null(result);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
            SqlConnection.ClearAllPools();
        }
    }

    private static string CreateConnectionString()
    {
        var databaseName = $"Eventora_RegistrationOverviewTests_{Guid.NewGuid():N}";
        return $"Data Source=(localdb)\\MSSQLLocalDB;Initial Catalog={databaseName};Integrated Security=True;TrustServerCertificate=True";
    }

    private static ApplicationDbContext CreateContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        return new ApplicationDbContext(options);
    }

    private static async Task SeedAsync(ApplicationDbContext context)
    {
        context.Users.AddRange(
            new ApplicationUser
            {
                Id = "head-1",
                FullName = "Society Head",
                UserName = "head@example.com",
                NormalizedUserName = "HEAD@EXAMPLE.COM"
            },
            new ApplicationUser
            {
                Id = "student-a",
                FullName = "Student A",
                UserName = "a@example.com",
                NormalizedUserName = "A@EXAMPLE.COM"
            },
            new ApplicationUser
            {
                Id = "student-b",
                FullName = "Student B",
                UserName = "b@example.com",
                NormalizedUserName = "B@EXAMPLE.COM"
            },
            new ApplicationUser
            {
                Id = "student-c",
                FullName = "Student C",
                UserName = "c@example.com",
                NormalizedUserName = "C@EXAMPLE.COM"
            });
        await context.SaveChangesAsync();

        var firstEvent = new Event
        {
            Title = "Tech Talk",
            Description = "Technology event",
            EventDate = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc),
            Venue = "Main Hall",
            City = "Lahore",
            AvailableSeats = 10,
            TotalCapacity = 10,
            Status = "Approved",
            CategoryId = 1,
            SocietyHeadId = "head-1"
        };
        var secondEvent = new Event
        {
            Title = "Sports Day",
            Description = "Sports event",
            EventDate = new DateTime(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc),
            Venue = "Ground",
            City = "Lahore",
            AvailableSeats = 10,
            TotalCapacity = 10,
            Status = "Approved",
            CategoryId = 2,
            SocietyHeadId = "head-1"
        };
        context.Events.AddRange(firstEvent, secondEvent);
        await context.SaveChangesAsync();

        context.Registrations.AddRange(
            new Registration
            {
                EventId = firstEvent.Id,
                StudentId = "student-a",
                RegisteredAt = new DateTime(2026, 12, 18, 9, 0, 0, DateTimeKind.Utc),
                Status = "Confirmed"
            },
            new Registration
            {
                EventId = firstEvent.Id,
                StudentId = "student-b",
                RegisteredAt = new DateTime(2026, 12, 19, 9, 0, 0, DateTimeKind.Utc),
                Status = "Confirmed"
            },
            new Registration
            {
                EventId = firstEvent.Id,
                StudentId = "student-c",
                RegisteredAt = new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc),
                Status = "Cancelled"
            },
            new Registration
            {
                EventId = secondEvent.Id,
                StudentId = "student-a",
                RegisteredAt = new DateTime(2026, 12, 21, 9, 0, 0, DateTimeKind.Utc),
                Status = "Confirmed"
            });
        await context.SaveChangesAsync();
    }
}
