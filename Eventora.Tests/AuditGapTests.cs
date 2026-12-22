using Eventora_Project.Caching;
using Eventora_Project.Controllers;
using Eventora_Project.Hubs;
using Eventora_Project.Models;
using Eventora_Project.Repositories.Interfaces;
using Eventora_Project.Services;
using Eventora_Project.ViewComponents;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Moq;

namespace Eventora.Tests;

public class AuditGapTests
{
    [Fact]
    public async Task SocietyHeadController_CreateEvent_SetsPendingStatusCapacityAndOwner()
    {
        var events = new Mock<IEventRepository>();
        var categories = new Mock<ICategoryRepository>();
        categories.Setup(c => c.ExistsAsync(1)).ReturnsAsync(true);
        var cache = new CategoryCache(categories.Object, new MemoryCache(new MemoryCacheOptions()));
        var userManager = MockUserManager("head-1");
        var controller = new SocietyHeadController(events.Object, categories.Object, cache, userManager.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
            TempData = new TempDataDictionary(new DefaultHttpContext(), Mock.Of<ITempDataProvider>())
        };
        var model = new Event
        {
            Title = "Audit Workshop",
            CategoryId = 1,
            EventDate = new DateTime(2027, 5, 1, 10, 0, 0),
            Venue = "Hall A",
            City = "Lahore",
            AvailableSeats = 40,
            Description = "Test"
        };

        var result = await controller.CreateEvent(model);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(SocietyHeadController.Dashboard), redirect.ActionName);
        Assert.Equal(0, model.Id);
        Assert.Equal("head-1", model.SocietyHeadId);
        Assert.Equal("Pending", model.Status);
        Assert.Equal(40, model.TotalCapacity);
        Assert.Equal(40, model.AvailableSeats);
        Assert.Equal("Event submitted for Admin approval!", controller.TempData["Success"]);
        events.Verify(e => e.AddAsync(It.Is<Event>(x => x.Status == "Pending" && x.SocietyHeadId == "head-1")), Times.Once);
    }

    [Fact]
    public async Task SocietyHeadController_CreateEvent_WithInvalidCategory_DoesNotPersist()
    {
        var events = new Mock<IEventRepository>();
        var categories = new Mock<ICategoryRepository>();
        categories.Setup(c => c.ExistsAsync(99)).ReturnsAsync(false);
        categories.Setup(c => c.GetOrderedByNameAsync()).ReturnsAsync(new List<Category>());
        var cache = new CategoryCache(categories.Object, new MemoryCache(new MemoryCacheOptions()));
        var controller = new SocietyHeadController(events.Object, categories.Object, cache, MockUserManager("head-1").Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
            TempData = new TempDataDictionary(new DefaultHttpContext(), Mock.Of<ITempDataProvider>())
        };
        var model = new Event
        {
            Title = "Bad Category",
            CategoryId = 99,
            EventDate = new DateTime(2027, 5, 1, 10, 0, 0),
            AvailableSeats = 10
        };

        var result = await controller.CreateEvent(model);

        Assert.IsType<ViewResult>(result);
        Assert.Equal("Please correct the highlighted fields and try again.", controller.TempData["Error"]);
        events.Verify(e => e.AddAsync(It.IsAny<Event>()), Times.Never);
    }

    [Fact]
    public async Task EventCategoriesViewComponent_ReturnsOrderedCategoriesFromCache()
    {
        var categories = new Mock<ICategoryRepository>();
        categories.Setup(c => c.GetOrderedByNameAsync())
            .ReturnsAsync(new List<Category> { new() { Id = 1, Name = "Academic" }, new() { Id = 2, Name = "Sports" } });
        var cache = new CategoryCache(categories.Object, new MemoryCache(new MemoryCacheOptions()));
        var component = new EventCategoriesViewComponent(cache);

        var result = await component.InvokeAsync();

        var model = Assert.IsType<List<Category>>(Assert.IsType<ViewViewComponentResult>(result).ViewData!.Model);
        Assert.Equal(new[] { "Academic", "Sports" }, model.Select(c => c.Name));
        categories.Verify(c => c.GetOrderedByNameAsync(), Times.Once);
    }

    [Fact]
    public async Task UpcomingEventsViewComponent_FiltersPastEventsOrdersAndHonorsCount()
    {
        var now = DateTime.Now;
        var events = new Mock<IEventRepository>();
        events.Setup(e => e.GetApprovedAsync(null, 0))
            .ReturnsAsync(new List<Event>
            {
                new() { Id = 1, Title = "Past", EventDate = now.AddDays(-1) },
                new() { Id = 2, Title = "Later", EventDate = now.AddDays(5) },
                new() { Id = 3, Title = "Sooner", EventDate = now.AddDays(2) },
                new() { Id = 4, Title = "Latest", EventDate = now.AddDays(9) },
                new() { Id = 5, Title = "Fourth", EventDate = now.AddDays(7) }
            });
        var component = new UpcomingEventsViewComponent(events.Object);

        var result = await component.InvokeAsync(3);

        var model = Assert.IsType<List<Event>>(Assert.IsType<ViewViewComponentResult>(result).ViewData!.Model);
        Assert.Equal(new[] { "Sooner", "Later", "Fourth" }, model.Select(e => e.Title));
    }

    [Fact]
    public async Task UpcomingEventsViewComponent_WhenCountLessThanOne_DefaultsToThree()
    {
        var now = DateTime.Now;
        var events = new Mock<IEventRepository>();
        events.Setup(e => e.GetApprovedAsync(null, 0))
            .ReturnsAsync(Enumerable.Range(1, 5)
                .Select(i => new Event { Id = i, Title = $"E{i}", EventDate = now.AddDays(i) })
                .ToList());
        var component = new UpcomingEventsViewComponent(events.Object);

        var result = await component.InvokeAsync(0);

        var model = Assert.IsType<List<Event>>(Assert.IsType<ViewViewComponentResult>(result).ViewData!.Model);
        Assert.Equal(3, model.Count);
    }

    [Fact]
    public async Task EventStatusNotificationSender_SendsApprovedMessageToSocietyHeadUser()
    {
        var client = new Mock<IClientProxy>();
        var clients = new Mock<IHubClients>();
        clients.Setup(c => c.User("head-1")).Returns(client.Object);
        var hubContext = new Mock<IHubContext<NotificationHub>>();
        hubContext.SetupGet(h => h.Clients).Returns(clients.Object);
        var sender = new EventStatusNotificationSender(hubContext.Object, Mock.Of<ILogger<EventStatusNotificationSender>>());

        await sender.SendStatusChangedAsync("head-1", "Tech Talk", "Approved");

        var invocation = Assert.Single(client.Invocations);
        Assert.Equal("SendCoreAsync", invocation.Method.Name);
        Assert.Equal("ReceiveEventStatusNotification", invocation.Arguments[0]);
        var args = Assert.IsAssignableFrom<object?[]>(invocation.Arguments[1]);
        var payload = Assert.Single(args);
        Assert.Contains("Your event \"Tech Talk\" has been approved.", payload!.ToString());
        Assert.Contains("Approved", payload!.ToString());
    }

    [Fact]
    public async Task EventStatusNotificationSender_WhenSocietyHeadIdEmpty_DoesNotSend()
    {
        var clients = new Mock<IHubClients>();
        var hubContext = new Mock<IHubContext<NotificationHub>>();
        hubContext.SetupGet(h => h.Clients).Returns(clients.Object);
        var sender = new EventStatusNotificationSender(hubContext.Object, Mock.Of<ILogger<EventStatusNotificationSender>>());

        await sender.SendStatusChangedAsync("", "Tech Talk", "Approved");

        clients.Verify(c => c.User(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public void Program_ExceptionHandlerIsRegisteredBeforeRequestLoggingMiddleware()
    {
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Eventora Project", "Program.cs"));
        var handlerIndex = source.IndexOf("app.UseExceptionHandler(\"/Home/Error\")", StringComparison.Ordinal);
        var loggingIndex = source.IndexOf("app.UseMiddleware<Eventora_Project.Middleware.RequestLoggingMiddleware>()", StringComparison.Ordinal);

        Assert.True(handlerIndex >= 0, "UseExceptionHandler not found in Program.cs");
        Assert.True(loggingIndex >= 0, "RequestLoggingMiddleware registration not found in Program.cs");
        Assert.True(handlerIndex < loggingIndex, "RequestLoggingMiddleware must be downstream of UseExceptionHandler so handled production exceptions are logged at Error level.");
    }

    private static Mock<UserManager<ApplicationUser>> MockUserManager(string userId)
    {
        var store = new Mock<IUserStore<ApplicationUser>>();
        var manager = new Mock<UserManager<ApplicationUser>>(store.Object, null!, null!, null!, null!, null!, null!, null!, null!);
        manager.Setup(m => m.GetUserId(It.IsAny<System.Security.Claims.ClaimsPrincipal>())).Returns(userId);
        return manager;
    }
}
