using Eventora_Project.Caching;
using Eventora_Project.Controllers;
using Eventora_Project.Models;
using Eventora_Project.Repositories.Interfaces;
using Eventora_Project.Repositories.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using System.Security.Claims;

namespace Eventora.Tests.Controllers;

public class StudentControllerTests
{
    [Fact]
    public async Task RegisterEvent_WhenAlreadyRegistered_ReturnsFailureAndDoesNotAttemptSeatDecrement()
    {
        var events = new Mock<IEventRepository>();
        var registrations = new Mock<IRegistrationRepository>();
        registrations.Setup(r => r.ExistsForStudentAsync(5, "student-1")).ReturnsAsync(true);
        var categories = new Mock<ICategoryRepository>();
        var controller = CreateController(events.Object, registrations.Object, categories.Object, "student-1");
        controller.ControllerContext.HttpContext.Request.Headers["X-Requested-With"] = "XMLHttpRequest";

        var result = await controller.RegisterEvent(5);

        var json = Assert.IsType<JsonResult>(result);
        var payload = json.Value!;
        Assert.False((bool)payload.GetType().GetProperty("success")!.GetValue(payload)!);
        Assert.Equal("You are already registered for this event.", payload.GetType().GetProperty("message")!.GetValue(payload));
        registrations.Verify(r => r.TryRegisterWithSeatDecrementAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<DateTime>()), Times.Never);
    }

    [Fact]
    public async Task RegisterEvent_Success_ReturnsSuccessPayload()
    {
        var events = new Mock<IEventRepository>();
        var registrations = new Mock<IRegistrationRepository>();
        registrations.Setup(r => r.ExistsForStudentAsync(5, "student-1")).ReturnsAsync(false);
        registrations.Setup(r => r.TryRegisterWithSeatDecrementAsync(5, "student-1", It.IsAny<DateTime>()))
            .ReturnsAsync(RegistrationOutcome.Success);
        var categories = new Mock<ICategoryRepository>();
        var controller = CreateController(events.Object, registrations.Object, categories.Object, "student-1");
        controller.ControllerContext.HttpContext.Request.Headers["X-Requested-With"] = "XMLHttpRequest";

        var result = await controller.RegisterEvent(5);

        var json = Assert.IsType<JsonResult>(result);
        var payload = json.Value!;
        Assert.True((bool)payload.GetType().GetProperty("success")!.GetValue(payload)!);
        Assert.Equal("You are registered for the event!", payload.GetType().GetProperty("message")!.GetValue(payload));
    }

    [Fact]
    public async Task RegisterEvent_NoSeats_ReturnsFailureMessage()
    {
        var events = new Mock<IEventRepository>();
        var registrations = new Mock<IRegistrationRepository>();
        registrations.Setup(r => r.ExistsForStudentAsync(5, "student-1")).ReturnsAsync(false);
        registrations.Setup(r => r.TryRegisterWithSeatDecrementAsync(5, "student-1", It.IsAny<DateTime>()))
            .ReturnsAsync(RegistrationOutcome.NoSeats);
        var categories = new Mock<ICategoryRepository>();
        var controller = CreateController(events.Object, registrations.Object, categories.Object, "student-1");
        controller.ControllerContext.HttpContext.Request.Headers["X-Requested-With"] = "XMLHttpRequest";

        var result = await controller.RegisterEvent(5);

        var json = Assert.IsType<JsonResult>(result);
        var payload = json.Value!;
        Assert.False((bool)payload.GetType().GetProperty("success")!.GetValue(payload)!);
        Assert.Equal("No seats are available for this event.", payload.GetType().GetProperty("message")!.GetValue(payload));
    }

    [Fact]
    public async Task RegisterEvent_DuplicateOutcome_ReturnsDuplicateMessage()
    {
        var events = new Mock<IEventRepository>();
        var registrations = new Mock<IRegistrationRepository>();
        registrations.Setup(r => r.ExistsForStudentAsync(5, "student-1")).ReturnsAsync(false);
        registrations.Setup(r => r.TryRegisterWithSeatDecrementAsync(5, "student-1", It.IsAny<DateTime>()))
            .ReturnsAsync(RegistrationOutcome.Duplicate);
        var categories = new Mock<ICategoryRepository>();
        var controller = CreateController(events.Object, registrations.Object, categories.Object, "student-1");
        controller.ControllerContext.HttpContext.Request.Headers["X-Requested-With"] = "XMLHttpRequest";

        var result = await controller.RegisterEvent(5);

        var json = Assert.IsType<JsonResult>(result);
        var payload = json.Value!;
        Assert.False((bool)payload.GetType().GetProperty("success")!.GetValue(payload)!);
        Assert.Equal("You are already registered for this event.", payload.GetType().GetProperty("message")!.GetValue(payload));
    }

    [Fact]
    public async Task CancelRegistration_WhenOwnedRegistrationExists_DelegatesAndSetsSuccess()
    {
        var events = new Mock<IEventRepository>();
        var registrations = new Mock<IRegistrationRepository>();
        registrations.Setup(r => r.GetByIdAndStudentAsync(77, "student-1"))
            .ReturnsAsync(new Registration { Id = 77, EventId = 5, StudentId = "student-1" });
        registrations.Setup(r => r.CancelOwnedWithSeatReturnAsync(77, "student-1"))
            .ReturnsAsync(CancellationOutcome.Success);
        var categories = new Mock<ICategoryRepository>();
        var controller = CreateController(events.Object, registrations.Object, categories.Object, "student-1");

        var result = await controller.CancelRegistration(77);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(StudentController.Dashboard), redirect.ActionName);
        registrations.Verify(r => r.CancelOwnedWithSeatReturnAsync(77, "student-1"), Times.Once);
        Assert.Equal("Registration cancelled.", controller.TempData["Success"]);
    }

    [Fact]
    public async Task CancelRegistration_WhenRegistrationNotOwned_ReturnsErrorAndDoesNotCancel()
    {
        var events = new Mock<IEventRepository>();
        var registrations = new Mock<IRegistrationRepository>();
        registrations.Setup(r => r.GetByIdAndStudentAsync(77, "student-1"))
            .ReturnsAsync((Registration?)null);
        var categories = new Mock<ICategoryRepository>();
        var controller = CreateController(events.Object, registrations.Object, categories.Object, "student-1");

        var result = await controller.CancelRegistration(77);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(StudentController.Dashboard), redirect.ActionName);
        registrations.Verify(r => r.CancelOwnedWithSeatReturnAsync(It.IsAny<int>(), It.IsAny<string>()), Times.Never);
        Assert.Equal("Registration not found.", controller.TempData["Error"]);
    }

    private static StudentController CreateController(
        IEventRepository events,
        IRegistrationRepository registrations,
        ICategoryRepository categories,
        string userId)
    {
        var store = new Mock<IUserStore<ApplicationUser>>();
        var userManager = new Mock<UserManager<ApplicationUser>>(store.Object, null!, null!, null!, null!, null!, null!, null!, null!);
        userManager.Setup(m => m.GetUserId(It.IsAny<ClaimsPrincipal>())).Returns(userId);

        var categoryCache = new CategoryCache(categories, new MemoryCache(new MemoryCacheOptions()));
        var controller = new StudentController(events, registrations, categoryCache, userManager.Object);
        var httpContext = new DefaultHttpContext();
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId),
            new Claim(ClaimTypes.Name, "student@pucit.edu.pk")
        }, "TestAuth"));
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>());
        return controller;
    }
}
