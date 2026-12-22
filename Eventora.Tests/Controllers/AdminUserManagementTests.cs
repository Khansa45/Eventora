using System.Reflection;
using Eventora_Project.Authorization;
using Eventora_Project.Caching;
using Eventora_Project.Controllers;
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

public class AdminUserManagementTests
{
    [Fact]
    public void UsersAction_RequiresGetAdminRoleAndCanManageUsersPolicy()
    {
        var controllerType = typeof(AdminController);
        var classAuthorize = controllerType.GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>().ToList();
        var method = controllerType.GetMethod(nameof(AdminController.Users));
        Assert.NotNull(method);

        var methodAuthorize = method!.GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>().ToList();

        Assert.Contains(classAuthorize, a => a.Roles == "Admin");
        Assert.NotEmpty(method.GetCustomAttributes(typeof(HttpGetAttribute), true).Cast<HttpGetAttribute>());
        Assert.Empty(method.GetCustomAttributes(typeof(HttpPostAttribute), true).Cast<HttpPostAttribute>());
        Assert.Contains(methodAuthorize, a => a.Policy == AuthorizationPolicies.CanManageUsers);
        Assert.DoesNotContain(methodAuthorize, a => !string.IsNullOrEmpty(a.Roles));
    }

    [Fact]
    public async Task Users_WhenValid_ReturnsViewWithPagedResultAndFilters()
    {
        var usersRepo = new Mock<IUserManagementRepository>();
        var page = new UserManagementPageResult(
            new[] { new UserManagementListItem("u1", "Alice", "alice@example.com", "STU-1", new[] { "Student" }, "Active", true) },
            1, 10, 1, 1);
        usersRepo.Setup(r => r.GetUsersAsync("alice", "Student", "Active", 1, 10)).ReturnsAsync(page);

        var controller = CreateController(usersRepo.Object);
        var result = await controller.Users(" alice ", "Student", "Active", 1, 10);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("Users", view.ViewName);
        var model = Assert.IsType<UserManagementPageResult>(view.Model);
        Assert.Single(model.Items);
        Assert.Equal("alice", controller.ViewData["Search"]);
        Assert.Equal("Student", controller.ViewData["RoleFilter"]);
        Assert.Equal("Active", controller.ViewData["StatusFilter"]);
        usersRepo.Verify(r => r.GetUsersAsync("alice", "Student", "Active", 1, 10), Times.Once);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(-1, 10)]
    [InlineData(1, 0)]
    [InlineData(1, 51)]
    public async Task Users_WhenPaginationInvalid_ReturnsBadRequest(int page, int pageSize)
    {
        var usersRepo = new Mock<IUserManagementRepository>();
        var controller = CreateController(usersRepo.Object);

        var result = await controller.Users(null, null, null, page, pageSize);

        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        var msg = badRequest.Value!.GetType().GetProperty("message")?.GetValue(badRequest.Value)?.ToString();
        Assert.Equal("Invalid pagination parameters.", msg);
        usersRepo.Verify(r => r.GetUsersAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task Users_WhenNoResults_ReturnsEmptyViewModel()
    {
        var usersRepo = new Mock<IUserManagementRepository>();
        var empty = new UserManagementPageResult(Array.Empty<UserManagementListItem>(), 1, 10, 0, 0);
        usersRepo.Setup(r => r.GetUsersAsync(null, null, null, 1, 10)).ReturnsAsync(empty);

        var controller = CreateController(usersRepo.Object);
        var result = await controller.Users();

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<UserManagementPageResult>(view.Model);
        Assert.Empty(model.Items);
        Assert.Equal(0, model.TotalCount);
    }

    [Fact]
    public void UserDetailsAction_RequiresGetAdminRoleAndCanManageUsersPolicy()
    {
        var controllerType = typeof(AdminController);
        var classAuthorize = controllerType.GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>().ToList();
        var method = controllerType.GetMethod(nameof(AdminController.UserDetails));
        Assert.NotNull(method);

        var methodAuthorize = method!.GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>().ToList();

        Assert.Contains(classAuthorize, a => a.Roles == "Admin");
        Assert.NotEmpty(method.GetCustomAttributes(typeof(HttpGetAttribute), true).Cast<HttpGetAttribute>());
        Assert.Empty(method.GetCustomAttributes(typeof(HttpPostAttribute), true).Cast<HttpPostAttribute>());
        Assert.Contains(methodAuthorize, a => a.Policy == AuthorizationPolicies.CanManageUsers);
        Assert.DoesNotContain(methodAuthorize, a => !string.IsNullOrEmpty(a.Roles));
    }

    [Fact]
    public async Task UserDetails_WhenUserExists_ReturnsViewWithDetailModel()
    {
        var usersRepo = new Mock<IUserManagementRepository>();
        var detail = new UserManagementDetail(
            "u1", "Alice", "alice@example.com", "STU-1", new[] { "Student" }, "Active", true,
            2, 3,
            new[] { new UserOwnedEventItem(1, "Event A", DateTime.UtcNow, "Approved") },
            new[] { new UserRegistrationItem(10, 5, "Event B", DateTime.UtcNow, "Confirmed") });
        usersRepo.Setup(r => r.GetUserDetailsAsync("u1", 5)).ReturnsAsync(detail);

        var controller = CreateController(usersRepo.Object);
        var result = await controller.UserDetails("u1");

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("UserDetails", view.ViewName);
        var model = Assert.IsType<UserManagementDetail>(view.Model);
        Assert.Equal("u1", model.UserId);
        Assert.Equal(2, model.TotalEventsOwned);
        Assert.Equal(3, model.TotalRegistrations);
        Assert.Single(model.RecentEvents);
        Assert.Single(model.RecentRegistrations);
        usersRepo.Verify(r => r.GetUserDetailsAsync("u1", 5), Times.Once);
    }

    [Fact]
    public async Task UserDetails_WhenUserMissing_ReturnsNotFound()
    {
        var usersRepo = new Mock<IUserManagementRepository>();
        usersRepo.Setup(r => r.GetUserDetailsAsync("missing", 5)).ReturnsAsync((UserManagementDetail?)null);

        var controller = CreateController(usersRepo.Object);
        var result = await controller.UserDetails("missing");

        var notFound = Assert.IsType<NotFoundObjectResult>(result);
        var msg = notFound.Value!.GetType().GetProperty("message")?.GetValue(notFound.Value)?.ToString();
        Assert.Equal("User not found.", msg);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task UserDetails_WhenIdInvalid_ReturnsNotFoundWithoutQuery(string? id)
    {
        var usersRepo = new Mock<IUserManagementRepository>();
        var controller = CreateController(usersRepo.Object);

        var result = await controller.UserDetails(id!);

        Assert.IsType<NotFoundObjectResult>(result);
        usersRepo.Verify(r => r.GetUserDetailsAsync(It.IsAny<string>(), It.IsAny<int>()), Times.Never);
    }

    private static AdminController CreateController(IUserManagementRepository usersRepo)
    {
        var categories = Mock.Of<ICategoryRepository>();
        var categoryCache = new CategoryCache(categories, new MemoryCache(new MemoryCacheOptions()));
        var controller = new AdminController(
            Mock.Of<IEventRepository>(),
            Mock.Of<IRegistrationRepository>(),
            Mock.Of<IEventStatusNotificationSender>(),
            categories,
            categoryCache,
            usersRepo, Mock.Of<IUserRoleManagementService>());
        var httpContext = new DefaultHttpContext();
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>());
        return controller;
    }
}


