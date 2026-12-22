using System.Security.Claims;
using Eventora_Project.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace Eventora.Tests.Authorization;

public class RoleClaimsSeederTests
{
    [Fact]
    public async Task SeedAsync_AdminRoleMissing_CreatesAdminAndAssignsAllPermissionClaims()
    {
        var roleManager = MockRoleManager();
        IdentityRole? createdAdmin = null;
        roleManager.Setup(m => m.FindByNameAsync("Admin")).ReturnsAsync((IdentityRole?)null);
        roleManager.Setup(m => m.FindByNameAsync("SocietyHead")).ReturnsAsync(new IdentityRole("SocietyHead"));
        roleManager.Setup(m => m.FindByNameAsync("Student")).ReturnsAsync(new IdentityRole("Student"));
        roleManager.Setup(m => m.CreateAsync(It.IsAny<IdentityRole>()))
            .Callback<IdentityRole>(r => { if (r.Name == "Admin") createdAdmin = r; })
            .ReturnsAsync(IdentityResult.Success);
        roleManager.Setup(m => m.GetClaimsAsync(It.IsAny<IdentityRole>()))
            .ReturnsAsync(new List<Claim>());

        var added = new List<(IdentityRole Role, Claim Claim)>();
        roleManager.Setup(m => m.AddClaimAsync(It.IsAny<IdentityRole>(), It.IsAny<Claim>()))
            .Callback<IdentityRole, Claim>((r, c) => added.Add((r, c)))
            .ReturnsAsync(IdentityResult.Success);

        await RoleClaimsSeeder.SeedAsync(BuildProvider(roleManager.Object));

        Assert.NotNull(createdAdmin);
        Assert.Equal("Admin", createdAdmin!.Name);
        Assert.Equal(PermissionClaims.All.Length, added.Count);
        Assert.All(added, x => Assert.Equal("Admin", x.Role.Name));
        Assert.Contains(added, x => x.Claim.Type == PermissionClaims.PermissionType && x.Claim.Value == PermissionClaims.CanApproveEvents);
        Assert.Contains(added, x => x.Claim.Type == PermissionClaims.PermissionType && x.Claim.Value == PermissionClaims.CanDeleteEvents);
        Assert.Contains(added, x => x.Claim.Type == PermissionClaims.PermissionType && x.Claim.Value == PermissionClaims.CanManageCategories);
        Assert.Contains(added, x => x.Claim.Type == PermissionClaims.PermissionType && x.Claim.Value == PermissionClaims.CanManageUsers);
        Assert.Contains(added, x => x.Claim.Type == PermissionClaims.PermissionType && x.Claim.Value == PermissionClaims.CanViewRegistrations);
    }

    [Fact]
    public async Task SeedAsync_AdminRoleAlreadyHasAllClaims_DoesNotAddDuplicates()
    {
        var adminRole = new IdentityRole("Admin");
        var roleManager = MockRoleManager();
        roleManager.Setup(m => m.FindByNameAsync("Admin")).ReturnsAsync(adminRole);
        roleManager.Setup(m => m.FindByNameAsync("SocietyHead")).ReturnsAsync(new IdentityRole("SocietyHead"));
        roleManager.Setup(m => m.FindByNameAsync("Student")).ReturnsAsync(new IdentityRole("Student"));
        roleManager.Setup(m => m.GetClaimsAsync(adminRole)).ReturnsAsync(new List<Claim>
        {
            new(PermissionClaims.PermissionType, PermissionClaims.CanApproveEvents),
            new(PermissionClaims.PermissionType, PermissionClaims.CanDeleteEvents),
            new(PermissionClaims.PermissionType, PermissionClaims.CanManageCategories),
            new(PermissionClaims.PermissionType, PermissionClaims.CanManageUsers),
            new(PermissionClaims.PermissionType, PermissionClaims.CanViewRegistrations)
        });

        await RoleClaimsSeeder.SeedAsync(BuildProvider(roleManager.Object));

        roleManager.Verify(m => m.CreateAsync(It.IsAny<IdentityRole>()), Times.Never);
        roleManager.Verify(m => m.AddClaimAsync(It.IsAny<IdentityRole>(), It.IsAny<Claim>()), Times.Never);
    }

    [Fact]
    public async Task SeedAsync_AdminRoleMissingRegistrationClaim_AddsOnlyMissingClaim()
    {
        var adminRole = new IdentityRole("Admin");
        var roleManager = MockRoleManager();
        roleManager.Setup(m => m.FindByNameAsync("Admin")).ReturnsAsync(adminRole);
        roleManager.Setup(m => m.FindByNameAsync("SocietyHead")).ReturnsAsync(new IdentityRole("SocietyHead"));
        roleManager.Setup(m => m.FindByNameAsync("Student")).ReturnsAsync(new IdentityRole("Student"));
        roleManager.Setup(m => m.GetClaimsAsync(adminRole)).ReturnsAsync(new List<Claim>
        {
            new(PermissionClaims.PermissionType, PermissionClaims.CanApproveEvents),
            new(PermissionClaims.PermissionType, PermissionClaims.CanDeleteEvents),
            new(PermissionClaims.PermissionType, PermissionClaims.CanManageCategories),
            new(PermissionClaims.PermissionType, PermissionClaims.CanManageUsers)
        });
        roleManager.Setup(m => m.AddClaimAsync(adminRole, It.IsAny<Claim>()))
            .ReturnsAsync(IdentityResult.Success);

        await RoleClaimsSeeder.SeedAsync(BuildProvider(roleManager.Object));

        roleManager.Verify(m => m.AddClaimAsync(adminRole,
            It.Is<Claim>(c => c.Type == PermissionClaims.PermissionType && c.Value == PermissionClaims.CanViewRegistrations)), Times.Once);
        roleManager.Verify(m => m.AddClaimAsync(adminRole,
            It.Is<Claim>(c => c.Value == PermissionClaims.CanApproveEvents)), Times.Never);
        roleManager.Verify(m => m.AddClaimAsync(adminRole,
            It.Is<Claim>(c => c.Value == PermissionClaims.CanManageCategories)), Times.Never);
        roleManager.Verify(m => m.AddClaimAsync(adminRole,
            It.Is<Claim>(c => c.Value == PermissionClaims.CanManageUsers)), Times.Never);
    }

    [Fact]
    public async Task SeedAsync_EnsuresStudentAndSocietyHeadRolesExist_WithoutAssigningPermissionClaims()
    {
        var adminRole = new IdentityRole("Admin");
        var roleManager = MockRoleManager();
        roleManager.Setup(m => m.FindByNameAsync("Admin")).ReturnsAsync(adminRole);
        roleManager.Setup(m => m.FindByNameAsync("Student")).ReturnsAsync((IdentityRole?)null);
        roleManager.Setup(m => m.FindByNameAsync("SocietyHead")).ReturnsAsync((IdentityRole?)null);
        roleManager.Setup(m => m.CreateAsync(It.Is<IdentityRole>(r => r.Name == "Student" || r.Name == "SocietyHead")))
            .ReturnsAsync(IdentityResult.Success);
        roleManager.Setup(m => m.GetClaimsAsync(adminRole)).ReturnsAsync(new List<Claim>
        {
            new(PermissionClaims.PermissionType, PermissionClaims.CanApproveEvents),
            new(PermissionClaims.PermissionType, PermissionClaims.CanDeleteEvents),
            new(PermissionClaims.PermissionType, PermissionClaims.CanManageCategories),
            new(PermissionClaims.PermissionType, PermissionClaims.CanManageUsers),
            new(PermissionClaims.PermissionType, PermissionClaims.CanViewRegistrations)
        });

        await RoleClaimsSeeder.SeedAsync(BuildProvider(roleManager.Object));

        roleManager.Verify(m => m.FindByNameAsync("Student"), Times.Once);
        roleManager.Verify(m => m.FindByNameAsync("SocietyHead"), Times.Once);
        roleManager.Verify(m => m.CreateAsync(It.Is<IdentityRole>(r => r.Name == "Student")), Times.Once);
        roleManager.Verify(m => m.CreateAsync(It.Is<IdentityRole>(r => r.Name == "SocietyHead")), Times.Once);
        roleManager.Verify(m => m.AddClaimAsync(
            It.Is<IdentityRole>(r => r.Name != "Admin"),
            It.IsAny<Claim>()), Times.Never);
        roleManager.Verify(m => m.GetClaimsAsync(It.Is<IdentityRole>(r => r.Name != "Admin")), Times.Never);
    }

    [Fact]
    public async Task SeedAsync_DoesNotAssignCanViewRegistrationsToStudentOrSocietyHeadRoles()
    {
        var roleManager = MockRoleManager();
        var adminRole = new IdentityRole("Admin");
        var studentRole = new IdentityRole("Student");
        var societyHeadRole = new IdentityRole("SocietyHead");
        roleManager.Setup(m => m.FindByNameAsync("Admin")).ReturnsAsync(adminRole);
        roleManager.Setup(m => m.FindByNameAsync("Student")).ReturnsAsync(studentRole);
        roleManager.Setup(m => m.FindByNameAsync("SocietyHead")).ReturnsAsync(societyHeadRole);
        roleManager.Setup(m => m.GetClaimsAsync(adminRole)).ReturnsAsync(new List<Claim>());
        roleManager.Setup(m => m.AddClaimAsync(adminRole, It.IsAny<Claim>()))
            .ReturnsAsync(IdentityResult.Success);

        await RoleClaimsSeeder.SeedAsync(BuildProvider(roleManager.Object));

        roleManager.Verify(m => m.AddClaimAsync(studentRole, It.IsAny<Claim>()), Times.Never);
        roleManager.Verify(m => m.AddClaimAsync(societyHeadRole, It.IsAny<Claim>()), Times.Never);
        roleManager.Verify(m => m.AddClaimAsync(
            It.IsAny<IdentityRole>(),
            It.Is<Claim>(c => c.Type == PermissionClaims.PermissionType && c.Value == PermissionClaims.CanViewRegistrations)),
            Times.Once);
    }

    [Fact]
    public async Task SeedAsync_DoesNotAssignCanDeleteEventsToStudentOrSocietyHeadRoles()
    {
        var roleManager = MockRoleManager();
        var adminRole = new IdentityRole("Admin");
        var studentRole = new IdentityRole("Student");
        var societyHeadRole = new IdentityRole("SocietyHead");
        roleManager.Setup(m => m.FindByNameAsync("Admin")).ReturnsAsync(adminRole);
        roleManager.Setup(m => m.FindByNameAsync("Student")).ReturnsAsync(studentRole);
        roleManager.Setup(m => m.FindByNameAsync("SocietyHead")).ReturnsAsync(societyHeadRole);
        roleManager.Setup(m => m.GetClaimsAsync(adminRole)).ReturnsAsync(new List<Claim>());
        roleManager.Setup(m => m.AddClaimAsync(adminRole, It.IsAny<Claim>()))
            .ReturnsAsync(IdentityResult.Success);

        await RoleClaimsSeeder.SeedAsync(BuildProvider(roleManager.Object));

        roleManager.Verify(m => m.AddClaimAsync(adminRole,
            It.Is<Claim>(c => c.Type == PermissionClaims.PermissionType && c.Value == PermissionClaims.CanDeleteEvents)), Times.Once);
        roleManager.Verify(m => m.AddClaimAsync(studentRole,
            It.Is<Claim>(c => c.Value == PermissionClaims.CanDeleteEvents)), Times.Never);
        roleManager.Verify(m => m.AddClaimAsync(societyHeadRole,
            It.Is<Claim>(c => c.Value == PermissionClaims.CanDeleteEvents)), Times.Never);
    }

    [Fact]
    public async Task SeedAsync_WhenCalledTwice_AddsEachPermissionOnlyOnce_AndDoesNotRecreateRoles()
    {
        var roleManager = MockRoleManager();
        var adminRole = new IdentityRole("Admin");
        var studentRole = new IdentityRole("Student");
        var societyHeadRole = new IdentityRole("SocietyHead");
        var existingClaims = new List<Claim>();
        var addedClaims = new List<Claim>();

        roleManager.Setup(m => m.FindByNameAsync("Admin")).ReturnsAsync(adminRole);
        roleManager.Setup(m => m.FindByNameAsync("Student")).ReturnsAsync(studentRole);
        roleManager.Setup(m => m.FindByNameAsync("SocietyHead")).ReturnsAsync(societyHeadRole);
        roleManager.Setup(m => m.GetClaimsAsync(adminRole)).ReturnsAsync(() => existingClaims.ToList());
        roleManager.Setup(m => m.AddClaimAsync(adminRole, It.IsAny<Claim>()))
            .Callback<IdentityRole, Claim>((_, claim) =>
            {
                existingClaims.Add(claim);
                addedClaims.Add(claim);
            })
            .ReturnsAsync(IdentityResult.Success);

        await RoleClaimsSeeder.SeedAsync(BuildProvider(roleManager.Object));
        await RoleClaimsSeeder.SeedAsync(BuildProvider(roleManager.Object));

        Assert.Equal(PermissionClaims.All.Length, addedClaims.Count);
        foreach (var permission in PermissionClaims.All)
        {
            Assert.Single(addedClaims, claim =>
                claim.Type == PermissionClaims.PermissionType && claim.Value == permission);
        }

        roleManager.Verify(m => m.CreateAsync(It.IsAny<IdentityRole>()), Times.Never);
        roleManager.Verify(m => m.AddClaimAsync(
            It.Is<IdentityRole>(r => r.Name != "Admin"),
            It.IsAny<Claim>()), Times.Never);
    }

    private static IServiceProvider BuildProvider(RoleManager<IdentityRole> roleManager)
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => roleManager);
        return services.BuildServiceProvider();
    }

    private static Mock<RoleManager<IdentityRole>> MockRoleManager()
    {
        var store = new Mock<IRoleStore<IdentityRole>>();
        return new Mock<RoleManager<IdentityRole>>(store.Object, null!, null!, null!, null!);
    }
}
