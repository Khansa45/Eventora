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
using Microsoft.Extensions.Configuration;
using Moq;

namespace Eventora.Tests;

public class EventStatusWorkflowTests
{
    [Fact]
    public async Task UpdateStatusAsync_WhenPending_UpdatesStatusAtomically()
    {
        var connectionString = CreateConnectionString();
        await using var context = CreateContext(connectionString);

        try
        {
            await context.Database.EnsureCreatedAsync();
            var eventId = await SeedPendingEventAsync(context);
            context.ChangeTracker.Clear();

            var repository = new EventRepository(context, CreateConfiguration(connectionString));
            var result = await repository.UpdateStatusAsync(eventId, "Pending", "Approved");

            Assert.Equal(EventStatusUpdateResultKind.Updated, result.Kind);
            Assert.Equal("Tech Talk", result.Title);
            Assert.Equal("head-1", result.SocietyHeadId);

            var updated = await context.Events.AsNoTracking().SingleAsync(e => e.Id == eventId);
            Assert.Equal("Approved", updated.Status);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
            SqlConnection.ClearAllPools();
        }
    }

    [Fact]
    public async Task UpdateStatusAsync_WhenNotPending_ReturnsConflictWithoutChangingStatus()
    {
        var connectionString = CreateConnectionString();
        await using var context = CreateContext(connectionString);

        try
        {
            await context.Database.EnsureCreatedAsync();
            var eventId = await SeedPendingEventAsync(context);
            var ev = await context.Events.SingleAsync(e => e.Id == eventId);
            ev.Status = "Rejected";
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var repository = new EventRepository(context, CreateConfiguration(connectionString));
            var result = await repository.UpdateStatusAsync(eventId, "Pending", "Approved");

            Assert.Equal(EventStatusUpdateResultKind.Conflict, result.Kind);
            Assert.Equal("Tech Talk", result.Title);
            Assert.Null(result.SocietyHeadId);

            var unchanged = await context.Events.AsNoTracking().SingleAsync(e => e.Id == eventId);
            Assert.Equal("Rejected", unchanged.Status);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
            SqlConnection.ClearAllPools();
        }
    }

    [Fact]
    public async Task UpdateStatusAsync_WhenMissing_ReturnsNotFound()
    {
        var connectionString = CreateConnectionString();
        await using var context = CreateContext(connectionString);

        try
        {
            await context.Database.EnsureCreatedAsync();

            var repository = new EventRepository(context, CreateConfiguration(connectionString));
            var result = await repository.UpdateStatusAsync(999, "Pending", "Approved");

            Assert.Equal(EventStatusUpdateResultKind.NotFound, result.Kind);
            Assert.Null(result.Title);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
            SqlConnection.ClearAllPools();
        }
    }

    [Fact]
    public async Task UpdateStatusAsync_ConcurrentApproveAndReject_OnlyOneSucceeds()
    {
        var connectionString = CreateConnectionString();
        await using var context = CreateContext(connectionString);

        try
        {
            await context.Database.EnsureCreatedAsync();
            var eventId = await SeedPendingEventAsync(context);
            context.ChangeTracker.Clear();

            var repo1 = new EventRepository(CreateContext(connectionString), CreateConfiguration(connectionString));
            var repo2 = new EventRepository(CreateContext(connectionString), CreateConfiguration(connectionString));

            var approveTask = repo1.UpdateStatusAsync(eventId, "Pending", "Approved");
            var rejectTask = repo2.UpdateStatusAsync(eventId, "Pending", "Rejected");
            var results = await Task.WhenAll(approveTask, rejectTask);

            Assert.Single(results, r => r.Kind == EventStatusUpdateResultKind.Updated);
            Assert.Single(results, r => r.Kind == EventStatusUpdateResultKind.Conflict);

            var updated = await context.Events.AsNoTracking().SingleAsync(e => e.Id == eventId);
            Assert.True(updated.Status == "Approved" || updated.Status == "Rejected");
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
            SqlConnection.ClearAllPools();
        }
    }

    [Fact]
    public async Task ApproveEvent_WhenUpdateSucceeds_SendsSingleNotification()
    {
        var events = new Mock<IEventRepository>();
        var registrations = new Mock<IRegistrationRepository>();
        var sender = new Mock<IEventStatusNotificationSender>();
        var categories = new Mock<ICategoryRepository>();
        var categoryCache = new CategoryCache(categories.Object, new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()));

        events.Setup(r => r.UpdateStatusAsync(5, "Pending", "Approved"))
            .ReturnsAsync(new EventStatusUpdateResult(EventStatusUpdateResultKind.Updated, "Tech Talk", "head-1"));

        var controller = CreateController(events.Object, registrations.Object, sender.Object, categories.Object, categoryCache);
        var result = await controller.ApproveEvent(5);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminController.Dashboard), redirect.ActionName);
        sender.Verify(s => s.SendStatusChangedAsync("head-1", "Tech Talk", "Approved", It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal("'Tech Talk' approved!", controller.TempData["Success"]);
    }

    [Fact]
    public async Task ApproveEvent_WhenConflict_DoesNotSendNotification()
    {
        var events = new Mock<IEventRepository>();
        var registrations = new Mock<IRegistrationRepository>();
        var sender = new Mock<IEventStatusNotificationSender>();
        var categories = new Mock<ICategoryRepository>();
        var categoryCache = new CategoryCache(categories.Object, new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()));

        events.Setup(r => r.UpdateStatusAsync(5, "Pending", "Approved"))
            .ReturnsAsync(new EventStatusUpdateResult(EventStatusUpdateResultKind.Conflict, "Tech Talk"));

        var controller = CreateController(events.Object, registrations.Object, sender.Object, categories.Object, categoryCache);
        var result = await controller.ApproveEvent(5);

        Assert.IsType<RedirectToActionResult>(result);
        sender.Verify(s => s.SendStatusChangedAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal("'Tech Talk' is no longer pending.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task RejectEvent_WhenNotFound_DoesNotSendNotification()
    {
        var events = new Mock<IEventRepository>();
        var registrations = new Mock<IRegistrationRepository>();
        var sender = new Mock<IEventStatusNotificationSender>();
        var categories = new Mock<ICategoryRepository>();
        var categoryCache = new CategoryCache(categories.Object, new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()));

        events.Setup(r => r.UpdateStatusAsync(5, "Pending", "Rejected"))
            .ReturnsAsync(new EventStatusUpdateResult(EventStatusUpdateResultKind.NotFound, null));

        var controller = CreateController(events.Object, registrations.Object, sender.Object, categories.Object, categoryCache);
        var result = await controller.RejectEvent(5);

        Assert.IsType<RedirectToActionResult>(result);
        sender.Verify(s => s.SendStatusChangedAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal("Event not found.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task ApproveEvent_WhenRepositoryThrows_DoesNotSendNotification()
    {
        var events = new Mock<IEventRepository>();
        var registrations = new Mock<IRegistrationRepository>();
        var sender = new Mock<IEventStatusNotificationSender>();
        var categories = new Mock<ICategoryRepository>();
        var categoryCache = new CategoryCache(categories.Object, new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()));

        events.Setup(r => r.UpdateStatusAsync(5, "Pending", "Approved"))
            .ThrowsAsync(new InvalidOperationException("db failure"));

        var controller = CreateController(events.Object, registrations.Object, sender.Object, categories.Object, categoryCache);

        await Assert.ThrowsAsync<InvalidOperationException>(() => controller.ApproveEvent(5));
        sender.Verify(s => s.SendStatusChangedAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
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
        var databaseName = $"Eventora_StatusTests_{Guid.NewGuid():N}";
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

    private static async Task<int> SeedPendingEventAsync(ApplicationDbContext context)
    {
        var societyHead = new ApplicationUser
        {
            Id = "head-1",
            FullName = "Society Head",
            UserName = "head@example.com",
            NormalizedUserName = "HEAD@EXAMPLE.COM"
        };

        context.Users.Add(societyHead);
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
            Status = "Pending",
            CategoryId = 1,
            SocietyHeadId = societyHead.Id
        };

        context.Events.Add(ev);
        await context.SaveChangesAsync();
        return ev.Id;
    }
}






