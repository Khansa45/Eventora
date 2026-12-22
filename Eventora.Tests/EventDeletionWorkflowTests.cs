using Eventora_Project.Caching;
using Eventora_Project.Controllers;
using Eventora_Project.Data;
using Eventora_Project.Models;
using Eventora_Project.Repositories;
using Eventora_Project.Repositories.Interfaces;
using Eventora_Project.Repositories.Results;
using Eventora_Project.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Moq;

namespace Eventora.Tests;

public class EventDeletionWorkflowTests
{
    [Fact]
    public async Task DeleteWithRegistrationsAsync_WhenNoRegistrations_DeletesEventOnly()
    {
        var connectionString = CreateConnectionString();
        await using var context = CreateContext(connectionString);

        try
        {
            await context.Database.EnsureCreatedAsync();
            var eventId = await SeedEventAsync(context, withRegistration: false);
            context.ChangeTracker.Clear();

            var repository = new EventRepository(context, CreateConfiguration(connectionString));
            var result = await repository.DeleteWithRegistrationsAsync(eventId);

            Assert.Equal(EventDeleteOutcome.Deleted, result.Outcome);
            Assert.True(result.Deleted);
            Assert.Equal("Tech Talk", result.Title);
            Assert.False(await context.Events.AsNoTracking().AnyAsync(e => e.Id == eventId));
            Assert.Equal(0, await context.Registrations.AsNoTracking().CountAsync());
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
            SqlConnection.ClearAllPools();
        }
    }

    [Fact]
    public async Task DeleteWithRegistrationsAsync_WhenRegistrationsExist_ReturnsConflictAndPreservesData()
    {
        var connectionString = CreateConnectionString();
        await using var context = CreateContext(connectionString);

        try
        {
            await context.Database.EnsureCreatedAsync();
            var eventId = await SeedEventAsync(context, withRegistration: true);
            context.ChangeTracker.Clear();

            var repository = new EventRepository(context, CreateConfiguration(connectionString));
            var result = await repository.DeleteWithRegistrationsAsync(eventId);

            Assert.Equal(EventDeleteOutcome.HasRegistrations, result.Outcome);
            Assert.False(result.Deleted);
            Assert.Equal("Tech Talk", result.Title);
            Assert.True(await context.Events.AsNoTracking().AnyAsync(e => e.Id == eventId));
            Assert.Equal(1, await context.Registrations.AsNoTracking().CountAsync(r => r.EventId == eventId));
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
            SqlConnection.ClearAllPools();
        }
    }

    [Fact]
    public async Task DeleteWithRegistrationsAsync_WhenMissing_ReturnsNotFound()
    {
        var connectionString = CreateConnectionString();
        await using var context = CreateContext(connectionString);

        try
        {
            await context.Database.EnsureCreatedAsync();

            var repository = new EventRepository(context, CreateConfiguration(connectionString));
            var result = await repository.DeleteWithRegistrationsAsync(999);

            Assert.Equal(EventDeleteOutcome.NotFound, result.Outcome);
            Assert.False(result.Deleted);
            Assert.Null(result.Title);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
            SqlConnection.ClearAllPools();
        }
    }

    [Fact]
    public async Task DeleteWithRegistrationsAsync_WhenRegistrationInsertedConcurrently_DoesNotDeleteEventOrRegistration()
    {
        var connectionString = CreateConnectionString();
        await using var context = CreateContext(connectionString);

        try
        {
            await context.Database.EnsureCreatedAsync();
            var (eventId, studentId) = await SeedEventAndStudentAsync(context);
            context.ChangeTracker.Clear();

            var repository = new EventRepository(CreateContext(connectionString), CreateConfiguration(connectionString));

            await using var blocker = new SqlConnection(connectionString);
            await blocker.OpenAsync();
            await using var tx = blocker.BeginTransaction();
            await using (var hold = blocker.CreateCommand())
            {
                hold.Transaction = tx;
                hold.CommandText = @"
INSERT INTO [Registrations] ([EventId], [StudentId], [RegisteredAt], [Status])
VALUES (@EventId, @StudentId, @RegisteredAt, @Status);";
                hold.Parameters.Add(new SqlParameter("@EventId", eventId));
                hold.Parameters.Add(new SqlParameter("@StudentId", studentId));
                hold.Parameters.Add(new SqlParameter("@RegisteredAt", new DateTime(2026, 12, 21, 9, 0, 0, DateTimeKind.Utc)));
                hold.Parameters.Add(new SqlParameter("@Status", "Confirmed"));
                await hold.ExecuteNonQueryAsync();
            }

            var deleteTask = repository.DeleteWithRegistrationsAsync(eventId);
            var completed = await Task.WhenAny(deleteTask, Task.Delay(1500));
            Assert.NotSame(deleteTask, completed);

            await tx.CommitAsync();
            var result = await deleteTask;

            Assert.Equal(EventDeleteOutcome.HasRegistrations, result.Outcome);
            Assert.True(await context.Events.AsNoTracking().AnyAsync(e => e.Id == eventId));
            Assert.Equal(1, await context.Registrations.AsNoTracking().CountAsync(r => r.EventId == eventId && r.StudentId == studentId));
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
            SqlConnection.ClearAllPools();
        }
    }

    [Fact]
    public async Task DeleteEvent_WhenHasRegistrations_ReturnsClearErrorAndNoDelete()
    {
        var events = new Mock<IEventRepository>();
        var registrations = new Mock<IRegistrationRepository>();
        var sender = new Mock<IEventStatusNotificationSender>();
        var categories = new Mock<ICategoryRepository>();
        var categoryCache = new CategoryCache(categories.Object, new MemoryCache(new MemoryCacheOptions()));

        events.Setup(r => r.DeleteWithRegistrationsAsync(5))
            .ReturnsAsync(new EventDeleteResult(EventDeleteOutcome.HasRegistrations, "Tech Talk"));

        var controller = CreateController(events.Object, registrations.Object, sender.Object, categories.Object, categoryCache);
        var result = await controller.DeleteEvent(5);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminController.Dashboard), redirect.ActionName);
        Assert.Equal("'Tech Talk' cannot be deleted because students have already registered for it.", controller.TempData["Error"]);
        events.Verify(r => r.DeleteWithRegistrationsAsync(5), Times.Once);
    }

    [Fact]
    public async Task DeleteEvent_WhenMissing_ReturnsNotFoundError()
    {
        var events = new Mock<IEventRepository>();
        var registrations = new Mock<IRegistrationRepository>();
        var sender = new Mock<IEventStatusNotificationSender>();
        var categories = new Mock<ICategoryRepository>();
        var categoryCache = new CategoryCache(categories.Object, new MemoryCache(new MemoryCacheOptions()));

        events.Setup(r => r.DeleteWithRegistrationsAsync(5))
            .ReturnsAsync(new EventDeleteResult(EventDeleteOutcome.NotFound, null));

        var controller = CreateController(events.Object, registrations.Object, sender.Object, categories.Object, categoryCache);
        var result = await controller.DeleteEvent(5);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Event not found.", controller.TempData["Error"]);
    }

    private static AdminController CreateController(
        IEventRepository events,
        IRegistrationRepository registrations,
        IEventStatusNotificationSender sender,
        ICategoryRepository categories,
        CategoryCache categoryCache)
    {
        var httpContext = new DefaultHttpContext();
        var tempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>());
        return new AdminController(events, registrations, sender, categories, categoryCache, Mock.Of<IUserManagementRepository>(), Mock.Of<IUserRoleManagementService>())
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
            TempData = tempData
        };
    }

    private static string CreateConnectionString()
    {
        var databaseName = $"Eventora_DeleteTests_{Guid.NewGuid():N}";
        return $"Data Source=(localdb)\\MSSQLLocalDB;Initial Catalog={databaseName};Integrated Security=True;TrustServerCertificate=True";
    }

    private static ApplicationDbContext CreateContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        return new ApplicationDbContext(options);
    }

    private static IConfiguration CreateConfiguration(string connectionString)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = connectionString
            })
            .Build();
    }

    private static async Task<int> SeedEventAsync(ApplicationDbContext context, bool withRegistration)
    {
        var (eventId, _) = await SeedEventAndStudentAsync(context, withRegistration);
        return eventId;
    }

    private static async Task<(int eventId, string studentId)> SeedEventAndStudentAsync(ApplicationDbContext context, bool withRegistration = false)
    {
        var societyHead = new ApplicationUser
        {
            Id = "head-1",
            FullName = "Society Head",
            UserName = "head@example.com",
            NormalizedUserName = "HEAD@EXAMPLE.COM"
        };
        var student = new ApplicationUser
        {
            Id = "student-1",
            FullName = "Student One",
            UserName = "student@example.com",
            NormalizedUserName = "STUDENT@EXAMPLE.COM"
        };

        context.Users.AddRange(societyHead, student);
        await context.SaveChangesAsync();

        var ev = new Event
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
            SocietyHeadId = societyHead.Id
        };
        context.Events.Add(ev);
        await context.SaveChangesAsync();

        if (withRegistration)
        {
            context.Registrations.Add(new Registration
            {
                EventId = ev.Id,
                StudentId = student.Id,
                RegisteredAt = new DateTime(2026, 12, 18, 9, 0, 0, DateTimeKind.Utc),
                Status = "Confirmed"
            });
            await context.SaveChangesAsync();
        }

        return (ev.Id, student.Id);
    }
}




