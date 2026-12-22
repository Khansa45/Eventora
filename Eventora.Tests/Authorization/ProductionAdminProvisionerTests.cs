using Eventora_Project.Data;
using Eventora_Project.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace Eventora.Tests.Authorization;

public class ProductionAdminProvisionerTests
{
    [Fact]
    public async Task ProvisionAsync_ValidRequest_CreatesAdminAndAssignsRole()
    {
        var roleManager = MockRoleManager();
        roleManager.Setup(m => m.RoleExistsAsync("Admin")).ReturnsAsync(false);
        roleManager.Setup(m => m.CreateAsync(It.Is<IdentityRole>(r => r.Name == "Admin"))).ReturnsAsync(IdentityResult.Success);

        var userManager = MockUserManager();
        userManager.Setup(m => m.FindByEmailAsync("admin@pucit.edu.pk")).ReturnsAsync((ApplicationUser?)null);
        userManager.Setup(m => m.GetUsersInRoleAsync("Admin")).ReturnsAsync(new List<ApplicationUser>());
        ApplicationUser? created = null;
        string? password = null;
        userManager.Setup(m => m.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()))
            .Callback<ApplicationUser, string>((u, p) => { created = u; password = p; })
            .ReturnsAsync(IdentityResult.Success);
        userManager.Setup(m => m.AddToRoleAsync(It.IsAny<ApplicationUser>(), "Admin")).ReturnsAsync(IdentityResult.Success);

        await ProductionAdminProvisioner.ProvisionAsync(
            BuildProvider(userManager.Object, roleManager.Object),
            Env("1", "admin@pucit.edu.pk", "Pass#12345", "Production Admin"));

        Assert.NotNull(created);
        Assert.Equal("admin@pucit.edu.pk", created!.Email);
        Assert.Equal("admin@pucit.edu.pk", created.UserName);
        Assert.Equal("Production Admin", created.FullName);
        Assert.True(created.EmailConfirmed);
        Assert.Equal("Pass#12345", password);
        userManager.Verify(m => m.AddToRoleAsync(created, "Admin"), Times.Once);
    }

    [Fact]
    public async Task ProvisionAsync_MissingFlag_Refuses()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ProductionAdminProvisioner.ProvisionAsync(BuildProvider(MockUserManager().Object, MockRoleManager().Object), Env(null, "admin@pucit.edu.pk", "Pass#12345", null)));
        Assert.Contains("EVENTORA_ALLOW_ADMIN_PROVISIONING", ex.Message);
    }

    [Fact]
    public async Task ProvisionAsync_MissingCredentials_ThrowsClearError()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ProductionAdminProvisioner.ProvisionAsync(BuildProvider(MockUserManager().Object, MockRoleManager().Object), Env("1", null, "Pass#12345", null)));
        Assert.Contains("EVENTORA_ADMIN_EMAIL", ex.Message);
    }

    [Fact]
    public async Task ProvisionAsync_InvalidEmail_ThrowsClearError()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ProductionAdminProvisioner.ProvisionAsync(BuildProvider(MockUserManager().Object, MockRoleManager().Object), Env("1", "not-an-email", "Pass#12345", null)));
        Assert.Contains("valid email", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ProvisionAsync_ExistingTargetAccount_RefusesWithoutChanges()
    {
        var userManager = MockUserManager();
        userManager.Setup(m => m.FindByEmailAsync("admin@pucit.edu.pk")).ReturnsAsync(new ApplicationUser { Email = "admin@pucit.edu.pk" });
        var roleManager = MockRoleManager();
        roleManager.Setup(m => m.RoleExistsAsync("Admin")).ReturnsAsync(true);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ProductionAdminProvisioner.ProvisionAsync(BuildProvider(userManager.Object, roleManager.Object), Env("1", "admin@pucit.edu.pk", "Pass#12345", null)));

        Assert.Contains("already exists", ex.Message);
        userManager.Verify(m => m.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()), Times.Never);
        userManager.Verify(m => m.AddToRoleAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ProvisionAsync_AdminAlreadyExists_Refuses()
    {
        var userManager = MockUserManager();
        userManager.Setup(m => m.FindByEmailAsync("new-admin@pucit.edu.pk")).ReturnsAsync((ApplicationUser?)null);
        userManager.Setup(m => m.GetUsersInRoleAsync("Admin")).ReturnsAsync(new List<ApplicationUser> { new() { Email = "existing@pucit.edu.pk" } });
        var roleManager = MockRoleManager();
        roleManager.Setup(m => m.RoleExistsAsync("Admin")).ReturnsAsync(true);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ProductionAdminProvisioner.ProvisionAsync(BuildProvider(userManager.Object, roleManager.Object), Env("1", "new-admin@pucit.edu.pk", "Pass#12345", null)));

        Assert.Contains("Admin account already exists", ex.Message);
        userManager.Verify(m => m.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ProvisionAsync_InvalidPassword_DoesNotCreateOrAssignRole()
    {
        var roleManager = MockRoleManager();
        roleManager.Setup(m => m.RoleExistsAsync("Admin")).ReturnsAsync(true);
        var userManager = MockUserManager();
        userManager.Setup(m => m.FindByEmailAsync("admin@pucit.edu.pk")).ReturnsAsync((ApplicationUser?)null);
        userManager.Setup(m => m.GetUsersInRoleAsync("Admin")).ReturnsAsync(new List<ApplicationUser>());
        userManager.Setup(m => m.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()))
            .ReturnsAsync(IdentityResult.Failed(new IdentityError { Description = "Passwords must be at least 8 characters." }));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ProductionAdminProvisioner.ProvisionAsync(BuildProvider(userManager.Object, roleManager.Object), Env("1", "admin@pucit.edu.pk", "Bad#1", null)));

        Assert.Contains("Could not create admin account", ex.Message);
        Assert.Contains("Passwords must be at least 8 characters.", ex.Message);
        Assert.DoesNotContain("Bad#1", ex.Message);
        userManager.Verify(m => m.AddToRoleAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()), Times.Never);
        userManager.Verify(m => m.DeleteAsync(It.IsAny<ApplicationUser>()), Times.Never);
    }

    [Fact]
    public async Task ProvisionAsync_RoleAssignmentFailure_DeletesCreatedUser()
    {
        var roleManager = MockRoleManager();
        roleManager.Setup(m => m.RoleExistsAsync("Admin")).ReturnsAsync(true);
        var userManager = MockUserManager();
        userManager.Setup(m => m.FindByEmailAsync("admin@pucit.edu.pk")).ReturnsAsync((ApplicationUser?)null);
        userManager.Setup(m => m.GetUsersInRoleAsync("Admin")).ReturnsAsync(new List<ApplicationUser>());
        ApplicationUser? created = null;
        userManager.Setup(m => m.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()))
            .Callback<ApplicationUser, string>((u, _) => created = u)
            .ReturnsAsync(IdentityResult.Success);
        userManager.Setup(m => m.AddToRoleAsync(It.IsAny<ApplicationUser>(), "Admin"))
            .ReturnsAsync(IdentityResult.Failed(new IdentityError { Description = "role add failed" }));
        userManager.Setup(m => m.DeleteAsync(It.IsAny<ApplicationUser>())).ReturnsAsync(IdentityResult.Success);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ProductionAdminProvisioner.ProvisionAsync(BuildProvider(userManager.Object, roleManager.Object), Env("1", "admin@pucit.edu.pk", "Pass#12345", null)));

        Assert.Contains("Could not assign role", ex.Message);
        Assert.NotNull(created);
        userManager.Verify(m => m.DeleteAsync(created!), Times.Once);
    }

    private static Func<string, string?> Env(string? allow, string? email, string? password, string? fullName)
    {
        var values = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [ProductionAdminProvisioner.AllowEnvironmentVariable] = allow,
            [ProductionAdminProvisioner.AdminEmailVariable] = email,
            [ProductionAdminProvisioner.AdminPasswordVariable] = password,
            [ProductionAdminProvisioner.AdminFullNameVariable] = fullName
        };
        return name => values.TryGetValue(name, out var value) ? value : null;
    }

    private static IServiceProvider BuildProvider(UserManager<ApplicationUser> userManager, RoleManager<IdentityRole> roleManager)
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => userManager);
        services.AddScoped(_ => roleManager);
        return services.BuildServiceProvider();
    }

    private static Mock<UserManager<ApplicationUser>> MockUserManager()
    {
        var store = new Mock<IUserStore<ApplicationUser>>();
        return new Mock<UserManager<ApplicationUser>>(store.Object, null!, null!, null!, null!, null!, null!, null!, null!);
    }

    private static Mock<RoleManager<IdentityRole>> MockRoleManager()
    {
        var store = new Mock<IRoleStore<IdentityRole>>();
        return new Mock<RoleManager<IdentityRole>>(store.Object, null!, null!, null!, null!);
    }
}
