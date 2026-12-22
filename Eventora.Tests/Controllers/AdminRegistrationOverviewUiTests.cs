using System.Reflection;
using Eventora_Project.Authorization;
using Eventora_Project.Caching;
using Eventora_Project.Controllers;
using Eventora_Project.Models;
using Eventora_Project.Repositories.Interfaces;
using Eventora_Project.Repositories.Results;
using Eventora_Project.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Caching.Memory;
using Moq;

namespace Eventora.Tests.Controllers;

public class AdminRegistrationOverviewUiTests
{
    [Fact]
    public void RegistrationsAction_RequiresGetAdminRoleAndCanViewRegistrationsPolicy()
    {
        var controllerType = typeof(AdminController);
        var classAuthorize = controllerType.GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>()
            .ToList();
        var method = controllerType.GetMethod(nameof(AdminController.Registrations));
        Assert.NotNull(method);

        var methodAuthorize = method!.GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>()
            .ToList();

        Assert.Contains(classAuthorize, a => a.Roles == "Admin");
        Assert.NotEmpty(method.GetCustomAttributes(typeof(HttpGetAttribute), true).Cast<HttpGetAttribute>());
        Assert.Empty(method.GetCustomAttributes(typeof(HttpPostAttribute), true).Cast<HttpPostAttribute>());
        Assert.Contains(methodAuthorize, a => a.Policy == AuthorizationPolicies.CanViewRegistrations);
        Assert.DoesNotContain(methodAuthorize, a => !string.IsNullOrEmpty(a.Roles));
    }

    [Fact]
    public void RegistrationOverviewEndpoint_RemainsGetSecureAndDoesNotRequireAntiforgery()
    {
        var method = typeof(AdminController).GetMethod(nameof(AdminController.RegistrationOverview));
        Assert.NotNull(method);

        Assert.NotEmpty(method!.GetCustomAttributes(typeof(HttpGetAttribute), true).Cast<HttpGetAttribute>());
        Assert.Empty(method.GetCustomAttributes(typeof(HttpPostAttribute), true).Cast<HttpPostAttribute>());
        Assert.Empty(method.GetCustomAttributes(typeof(ValidateAntiForgeryTokenAttribute), true).Cast<ValidateAntiForgeryTokenAttribute>());

        var policy = method.GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>()
            .Single(a => !string.IsNullOrEmpty(a.Policy));
        Assert.Equal(AuthorizationPolicies.CanViewRegistrations, policy.Policy);
    }

    [Fact]
    public async Task Registrations_ReturnsViewWithAllEventsAndConfiguredPageSize()
    {
        var events = new List<Event>
        {
            new() { Id = 1, Title = "Tech Talk", Status = "Approved" },
            new() { Id = 2, Title = "Career Fair", Status = "Pending" }
        };
        var eventsRepo = new Mock<IEventRepository>();
        eventsRepo.Setup(r => r.GetAllForAdminAsync()).ReturnsAsync(events);
        var registrationsRepo = new Mock<IRegistrationRepository>();
        var controller = CreateController(eventsRepo.Object, registrationsRepo.Object);

        var result = await controller.Registrations();

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("Registrations", view.ViewName);
        Assert.Same(events, view.Model);
        Assert.Equal(20, controller.ViewData["RegistrationPageSize"]);
        eventsRepo.Verify(r => r.GetAllForAdminAsync(), Times.Once);
        registrationsRepo.Verify(
            r => r.GetOverviewForEventAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>()),
            Times.Never);
    }

    [Fact]
    public async Task Registrations_WhenNoEvents_ReturnsEmptyViewWithoutRegistrationQuery()
    {
        var events = new List<Event>();
        var eventsRepo = new Mock<IEventRepository>();
        eventsRepo.Setup(r => r.GetAllForAdminAsync()).ReturnsAsync(events);
        var registrationsRepo = new Mock<IRegistrationRepository>();
        var controller = CreateController(eventsRepo.Object, registrationsRepo.Object);

        var result = await controller.Registrations();

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsAssignableFrom<IEnumerable<Event>>(view.Model);
        Assert.Empty(model);
        registrationsRepo.Verify(
            r => r.GetOverviewForEventAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>()),
            Times.Never);
    }

    [Fact]
    public async Task RegistrationOverview_WhenEventHasNoRegistrations_ReturnsEmptyJsonPage()
    {
        var overview = new RegistrationOverviewPage(7, 1, 20, 0, Array.Empty<RegistrationOverviewItem>());
        var registrationsRepo = new Mock<IRegistrationRepository>();
        registrationsRepo.Setup(r => r.GetOverviewForEventAsync(7, 1, 20)).ReturnsAsync(overview);
        var controller = CreateController(Mock.Of<IEventRepository>(), registrationsRepo.Object);

        var result = await controller.RegistrationOverview(7, 1, 20);

        var json = Assert.IsType<JsonResult>(result);
        Assert.Equal(200, json.StatusCode);
        Assert.Equal(7, GetProperty(json.Value!, "eventId"));
        Assert.Equal(1, GetProperty(json.Value!, "page"));
        Assert.Equal(20, GetProperty(json.Value!, "pageSize"));
        Assert.Equal(0, GetProperty(json.Value!, "totalCount"));
        var items = Assert.IsAssignableFrom<System.Collections.IEnumerable>(GetProperty(json.Value!, "registrations"));
        Assert.Empty(items.Cast<object>());
        registrationsRepo.Verify(r => r.GetOverviewForEventAsync(7, 1, 20), Times.Once);
    }

    [Fact]
    public void AdminDashboard_ContainsRegistrationOverviewNavigationLink()
    {
        var dashboard = ReadProjectFile("Eventora Project/Views/Admin/AdminDashboard.cshtml");

        Assert.Contains("asp-controller=\"Admin\" asp-action=\"Registrations\"", dashboard);
    }

    [Fact]
    public void RegistrationOverviewView_UsesExistingEndpointAndShowsRequiredColumns()
    {
        var view = ReadProjectFile("Eventora Project/Views/Admin/Registrations.cshtml");

        Assert.Contains("Url.Action(\"RegistrationOverview\", \"Admin\")", view);
        Assert.Contains("id=\"eventSelect\"", view);
        Assert.Contains("id=\"registrationTableBody\"", view);
        Assert.Contains("Student Name", view);
        Assert.Contains("Registration Date", view);
        Assert.Contains("Status", view);
        Assert.Contains("id=\"registrationCountText\"", view);
        Assert.Contains("id=\"registrationPagination\"", view);
        Assert.Contains("@Html.AntiForgeryToken()", view);
        Assert.Contains("data-bs-target=\"#adminNavOffcanvas\"", view);
    }

    [Fact]
    public void RegistrationOverviewScript_UsesSecureGetRequestsWithPaginationParameters()
    {
        var script = ReadProjectFile("Eventora Project/wwwroot/js/admin-registration-overview.js");

        Assert.Contains("fetch(endpoint", script);
        Assert.Contains("method: \"GET\"", script);
        Assert.Contains("credentials: \"same-origin\"", script);
        Assert.Contains("new URLSearchParams", script);
        Assert.Contains("eventId:", script);
        Assert.Contains("page:", script);
        Assert.Contains("pageSize:", script);
        Assert.Contains("data.registrations", script);
        Assert.Contains("button.dataset.page", script);
        Assert.DoesNotContain("method: \"POST\"", script);
    }

    private static AdminController CreateController(
        IEventRepository events,
        IRegistrationRepository registrations)
    {
        var categories = Mock.Of<ICategoryRepository>();
        var categoryCache = new CategoryCache(categories, new MemoryCache(new MemoryCacheOptions()));
        var controller = new AdminController(
            events,
            registrations,
            Mock.Of<IEventStatusNotificationSender>(),
            categories,
            categoryCache,
            Mock.Of<IUserManagementRepository>(),
            Mock.Of<IUserRoleManagementService>());
        var httpContext = new DefaultHttpContext();
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>());
        return controller;
    }

    private static object? GetProperty(object target, string propertyName)
    {
        return target.GetType().GetProperty(propertyName)?.GetValue(target);
    }

    private static string ReadProjectFile(string relativePath)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Eventora Project.slnx")))
            {
                var path = Path.Combine(directory.FullName, relativePath);
                Assert.True(File.Exists(path), "Missing project file: " + relativePath);
                return File.ReadAllText(path);
            }
            directory = directory.Parent;
        }

        throw new FileNotFoundException("Could not locate solution root.", relativePath);
    }
}
