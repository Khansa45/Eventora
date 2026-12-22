using Eventora_Project.Controllers;
using Eventora_Project.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Moq;

namespace Eventora.Tests.Controllers;

public class AccountControllerTests
{
    [Fact]
    public async Task Login_ValidAdminCredentials_RedirectsToAdminDashboard()
    {
        var user = new ApplicationUser { Email = "admin@pucit.edu.pk", UserName = "admin@pucit.edu.pk" };
        var userManager = MockUserManager(user);
        userManager.Setup(m => m.GetRolesAsync(user)).ReturnsAsync(new List<string> { "Admin" });
        var signInManager = MockSignInManager(userManager);
        signInManager.Setup(s => s.PasswordSignInAsync("admin@pucit.edu.pk", "Pass#123", false, true))
            .ReturnsAsync(Microsoft.AspNetCore.Identity.SignInResult.Success);
        var roleManager = MockRoleManager();
        var controller = CreateController(userManager.Object, signInManager.Object, roleManager.Object);

        var result = await controller.Login("admin@pucit.edu.pk", "Pass#123", false, null);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Dashboard", redirect.ActionName);
        Assert.Equal("Admin", redirect.ControllerName);
    }

    [Fact]
    public async Task Login_ValidCredentialsWithMismatchedPortal_SignsOutAndReturnsViewWithError()
    {
        var user = new ApplicationUser { Email = "head@pucit.edu.pk", UserName = "head@pucit.edu.pk" };
        var userManager = MockUserManager(user);
        userManager.Setup(m => m.GetRolesAsync(user)).ReturnsAsync(new List<string> { "SocietyHead" });
        var signInManager = MockSignInManager(userManager);
        signInManager.Setup(s => s.PasswordSignInAsync("head@pucit.edu.pk", "Pass#123", false, true))
            .ReturnsAsync(Microsoft.AspNetCore.Identity.SignInResult.Success);
        signInManager.Setup(s => s.SignOutAsync()).Returns(Task.CompletedTask).Verifiable();
        var roleManager = MockRoleManager();
        var controller = CreateController(userManager.Object, signInManager.Object, roleManager.Object);

        var result = await controller.Login("head@pucit.edu.pk", "Pass#123", false, "Admin");

        Assert.IsType<ViewResult>(result);
        signInManager.Verify(s => s.SignOutAsync(), Times.Once);
        Assert.Equal("These credentials do not match the selected portal.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task Login_InvalidPassword_ReturnsViewWithInvalidCredentialsError()
    {
        var userManager = MockUserManager();
        var signInManager = MockSignInManager(userManager);
        signInManager.Setup(s => s.PasswordSignInAsync("student@pucit.edu.pk", "bad", false, true))
            .ReturnsAsync(Microsoft.AspNetCore.Identity.SignInResult.Failed);
        var roleManager = MockRoleManager();
        var controller = CreateController(userManager.Object, signInManager.Object, roleManager.Object);

        var result = await controller.Login("student@pucit.edu.pk", "bad", false, "Student");

        Assert.IsType<ViewResult>(result);
        Assert.Equal("Invalid email or password.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task Login_LockedOutAccount_ReturnsViewWithLockoutError()
    {
        var userManager = MockUserManager();
        var signInManager = MockSignInManager(userManager);
        signInManager.Setup(s => s.PasswordSignInAsync("student@pucit.edu.pk", "Pass#123", false, true))
            .ReturnsAsync(Microsoft.AspNetCore.Identity.SignInResult.LockedOut);
        var roleManager = MockRoleManager();
        var controller = CreateController(userManager.Object, signInManager.Object, roleManager.Object);

        var result = await controller.Login("student@pucit.edu.pk", "Pass#123", false, "Student");

        Assert.IsType<ViewResult>(result);
        Assert.Equal("Your account is locked. Please try again later.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task Register_InvalidModel_DoesNotCreateUser()
    {
        var userManager = MockUserManager();
        var signInManager = MockSignInManager(userManager);
        var roleManager = MockRoleManager();
        var controller = CreateController(userManager.Object, signInManager.Object, roleManager.Object);
        controller.ModelState.AddModelError("Email", "Required");

        var result = await controller.Register(new RegisterViewModel());

        Assert.IsType<ViewResult>(result);
        userManager.Verify(m => m.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Register_NonPucitEmail_AddsModelErrorAndDoesNotCreateUser()
    {
        var userManager = MockUserManager();
        var signInManager = MockSignInManager(userManager);
        var roleManager = MockRoleManager();
        var controller = CreateController(userManager.Object, signInManager.Object, roleManager.Object);

        var model = ValidStudentModel();
        model.Email = "student@gmail.com";

        var result = await controller.Register(model);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Same(model, view.Model);
        Assert.True(controller.ModelState.ContainsKey(nameof(RegisterViewModel.Email)));
        userManager.Verify(m => m.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Register_ValidStudent_CreatesUserAssignsStudentRoleAndSignsIn()
    {
        var userManager = MockUserManager();
        ApplicationUser? createdUser = null;
        string? createdPassword = null;
        userManager.Setup(m => m.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()))
            .Callback<ApplicationUser, string>((u, p) => { createdUser = u; createdPassword = p; })
            .ReturnsAsync(IdentityResult.Success);
        userManager.Setup(m => m.AddToRoleAsync(It.IsAny<ApplicationUser>(), "Student"))
            .ReturnsAsync(IdentityResult.Success)
            .Verifiable();
        var signInManager = MockSignInManager(userManager);
        signInManager.Setup(s => s.SignInAsync(It.IsAny<ApplicationUser>(), false, null))
            .Returns(Task.CompletedTask)
            .Verifiable();
        var roleManager = MockRoleManager();
        roleManager.Setup(r => r.RoleExistsAsync("Student")).ReturnsAsync(true);
        var controller = CreateController(userManager.Object, signInManager.Object, roleManager.Object);

        var result = await controller.Register(ValidStudentModel());

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Dashboard", redirect.ActionName);
        Assert.Equal("Student", redirect.ControllerName);
        Assert.NotNull(createdUser);
        Assert.Equal("bsef24m001@pucit.edu.pk", createdUser!.Email);
        Assert.Equal("bsef24m001@pucit.edu.pk", createdUser.UserName);
        Assert.Equal("Test Student", createdUser.FullName);
        Assert.Equal("BSEF24M001", createdUser.StudentIdNumber);
        Assert.Equal("Pass#12345", createdPassword);
        userManager.Verify(m => m.AddToRoleAsync(createdUser, "Student"), Times.Once);
        signInManager.Verify(s => s.SignInAsync(createdUser, false, null), Times.Once);
    }

    [Fact]
    public async Task Register_StudentRoleMissing_CreatesRoleBeforeAssigning()
    {
        var userManager = MockUserManager();
        userManager.Setup(m => m.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()))
            .ReturnsAsync(IdentityResult.Success);
        userManager.Setup(m => m.AddToRoleAsync(It.IsAny<ApplicationUser>(), "Student"))
            .ReturnsAsync(IdentityResult.Success);
        var signInManager = MockSignInManager(userManager);
        signInManager.Setup(s => s.SignInAsync(It.IsAny<ApplicationUser>(), false, null)).Returns(Task.CompletedTask);
        var roleManager = MockRoleManager();
        roleManager.Setup(r => r.RoleExistsAsync("Student")).ReturnsAsync(false);
        roleManager.Setup(r => r.CreateAsync(It.Is<IdentityRole>(r => r.Name == "Student")))
            .ReturnsAsync(IdentityResult.Success)
            .Verifiable();
        var controller = CreateController(userManager.Object, signInManager.Object, roleManager.Object);

        var result = await controller.Register(ValidStudentModel());

        Assert.IsType<RedirectToActionResult>(result);
        roleManager.Verify(r => r.CreateAsync(It.Is<IdentityRole>(r => r.Name == "Student")), Times.Once);
    }

    private static RegisterViewModel ValidStudentModel() => new()
    {
        FullName = "  Test Student  ",
        Email = "  BSEF24M001@PUCIT.EDU.PK  ",
        StudentId = "  BSEF24M001  ",
        Password = "Pass#12345",
        ConfirmPassword = "Pass#12345"
    };

    private static AccountController CreateController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        RoleManager<IdentityRole> roleManager)
    {
        var controller = new AccountController(userManager, signInManager, roleManager);
        var httpContext = new DefaultHttpContext();
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>());
        return controller;
    }

    private static Mock<UserManager<ApplicationUser>> MockUserManager(ApplicationUser? findByEmailUser = null)
    {
        var store = new Mock<IUserStore<ApplicationUser>>();
        var manager = new Mock<UserManager<ApplicationUser>>(store.Object, null!, null!, null!, null!, null!, null!, null!, null!);
        manager.Setup(m => m.FindByEmailAsync(It.IsAny<string>())).ReturnsAsync(findByEmailUser);
        return manager;
    }

    private static Mock<SignInManager<ApplicationUser>> MockSignInManager(Mock<UserManager<ApplicationUser>> userManager)
    {
        var contextAccessor = new Mock<IHttpContextAccessor>();
        contextAccessor.Setup(a => a.HttpContext).Returns(new DefaultHttpContext());
        var claimsFactory = new Mock<IUserClaimsPrincipalFactory<ApplicationUser>>();
        return new Mock<SignInManager<ApplicationUser>>(
            userManager.Object,
            contextAccessor.Object,
            claimsFactory.Object,
            null!, null!, null!, null!);
    }

    private static Mock<RoleManager<IdentityRole>> MockRoleManager()
    {
        var store = new Mock<IRoleStore<IdentityRole>>();
        return new Mock<RoleManager<IdentityRole>>(store.Object, null!, null!, null!, null!);
    }
}
