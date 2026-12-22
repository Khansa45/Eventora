using System.Security.Claims;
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

public class AdminUserRoleManagementTests
{
    [Fact]
    public void ChangeUserRole_RequiresPostAntiforgeryAndCanManageUsersPolicy()
    {
        var method = typeof(AdminController).GetMethod(nameof(AdminController.ChangeUserRole));
        Assert.NotNull(method);

        Assert.NotEmpty(method!.GetCustomAttributes(typeof(HttpPostAttribute), true));
        Assert.NotEmpty(method.GetCustomAttributes(typeof(ValidateAntiForgeryTokenAttribute), true));

        var auth = method.GetCustomAttributes(typeof(AuthorizeAttribute), true).Cast<AuthorizeAttribute>().Single();
        Assert.Equal(AuthorizationPolicies.CanManageUsers, auth.Policy);
    }

    [Fact]
    public async Task ChangeUserRole_WhenSucceeded_SetsSuccessAndRedirectsToDetails()
    {
        var service = new Mock<IUserRoleManagementService>();
        service.Setup(s => s.ChangeRoleAsync("u1", "Student", "admin-1"))
            .ReturnsAsync(new UserRoleChangeResult(UserRoleChangeOutcome.Succeeded, "Role updated to 'Student'."));
        var controller = CreateController(service.Object, "admin-1");

        var result = await controller.ChangeUserRole("u1", "Student");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminController.UserDetails), redirect.ActionName);
        Assert.Equal("u1", redirect.RouteValues?["id"]);
        Assert.Equal("Role updated to 'Student'.", controller.TempData["Success"]);
    }

    [Fact]
    public async Task ChangeUserRole_WhenSelfDemotionBlocked_SetsError()
    {
        var service = new Mock<IUserRoleManagementService>();
        service.Setup(s => s.ChangeRoleAsync("admin-1", "Student", "admin-1"))
            .ReturnsAsync(new UserRoleChangeResult(UserRoleChangeOutcome.SelfDemotionBlocked, "You cannot remove your own Admin role."));
        var controller = CreateController(service.Object, "admin-1");

        var result = await controller.ChangeUserRole("admin-1", "Student");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminController.UserDetails), redirect.ActionName);
        Assert.Equal("You cannot remove your own Admin role.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task ChangeUserRole_WhenTargetMissing_RedirectsToUsersWithError()
    {
        var service = new Mock<IUserRoleManagementService>();
        service.Setup(s => s.ChangeRoleAsync("missing", "Admin", "admin-1"))
            .ReturnsAsync(new UserRoleChangeResult(UserRoleChangeOutcome.NotFound, "User not found."));
        var controller = CreateController(service.Object, "admin-1");

        var result = await controller.ChangeUserRole("missing", "Admin");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminController.Users), redirect.ActionName);
        Assert.Equal("User not found.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task ChangeUserRole_WhenInvalidRole_SetsError()
    {
        var service = new Mock<IUserRoleManagementService>();
        service.Setup(s => s.ChangeRoleAsync("u1", "SuperAdmin", "admin-1"))
            .ReturnsAsync(new UserRoleChangeResult(UserRoleChangeOutcome.InvalidRole, "Select a valid role."));
        var controller = CreateController(service.Object, "admin-1");

        var result = await controller.ChangeUserRole("u1", "SuperAdmin");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminController.UserDetails), redirect.ActionName);
        Assert.Equal("Select a valid role.", controller.TempData["Error"]);
    }

    private static AdminController CreateController(IUserRoleManagementService service, string currentAdminId)
    {
        var categories = Mock.Of<ICategoryRepository>();
        var categoryCache = new CategoryCache(categories, new MemoryCache(new MemoryCacheOptions()));
        var controller = new AdminController(
            Mock.Of<IEventRepository>(),
            Mock.Of<IRegistrationRepository>(),
            Mock.Of<IEventStatusNotificationSender>(),
            categories,
            categoryCache,
            Mock.Of<IUserManagementRepository>(),
            service);

        var httpContext = new DefaultHttpContext();
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, currentAdminId),
            new Claim(ClaimTypes.Role, "Admin")
        }, "TestAuth"));
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>());
        return controller;
    }
}
