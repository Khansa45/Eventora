using System.Security.Claims;
using Eventora_Project.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;

namespace Eventora.Tests.Authorization;

public class AuthorizationPolicyTests
{
    [Fact]
    public async Task CanApproveEventsPolicy_RequiresCanApproveEventsClaim()
    {
        var policy = await GetPolicyAsync(AuthorizationPolicies.CanApproveEvents);
        var user = UserWithPermissions(PermissionClaims.CanApproveEvents);

        var result = await AuthorizeAsync(user, policy);

        Assert.True(result.Succeeded);
        AssertClaimRequirement(policy, PermissionClaims.CanApproveEvents);
    }

    [Fact]
    public async Task CanDeleteEventsPolicy_RequiresCanDeleteEventsClaim()
    {
        var policy = await GetPolicyAsync(AuthorizationPolicies.CanDeleteEvents);
        var user = UserWithPermissions(PermissionClaims.CanDeleteEvents);

        var result = await AuthorizeAsync(user, policy);

        Assert.True(result.Succeeded);
        AssertClaimRequirement(policy, PermissionClaims.CanDeleteEvents);
    }

    [Fact]
    public async Task CanManageCategoriesPolicy_RequiresCanManageCategoriesClaim()

    {
        var policy = await GetPolicyAsync(AuthorizationPolicies.CanManageCategories);
        var user = UserWithPermissions(PermissionClaims.CanManageCategories);

        var result = await AuthorizeAsync(user, policy);

        Assert.True(result.Succeeded);
        AssertClaimRequirement(policy, PermissionClaims.CanManageCategories);
    }

    [Fact]
    public async Task CanManageUsersPolicy_RequiresCanManageUsersClaim()
    {
        var policy = await GetPolicyAsync(AuthorizationPolicies.CanManageUsers);
        var user = UserWithPermissions(PermissionClaims.CanManageUsers);

        var result = await AuthorizeAsync(user, policy);

        Assert.True(result.Succeeded);
        AssertClaimRequirement(policy, PermissionClaims.CanManageUsers);
    }

    [Fact]
    public async Task CanViewRegistrationsPolicy_RequiresCanViewRegistrationsClaim()
    {
        var policy = await GetPolicyAsync(AuthorizationPolicies.CanViewRegistrations);
        var user = UserWithPermissions(PermissionClaims.CanViewRegistrations);

        var result = await AuthorizeAsync(user, policy);

        Assert.True(result.Succeeded);
        AssertClaimRequirement(policy, PermissionClaims.CanViewRegistrations);
    }

    [Fact]
    public async Task Policy_DeniesUserWithoutRequiredClaim()
    {
        var policy = await GetPolicyAsync(AuthorizationPolicies.CanApproveEvents);
        var user = UserWithPermissions(PermissionClaims.CanManageCategories, PermissionClaims.CanManageUsers);

        var result = await AuthorizeAsync(user, policy);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task Policy_DeniesAuthenticatedUserWithNoPermissionClaims()
    {
        var policy = await GetPolicyAsync(AuthorizationPolicies.CanManageUsers);
        var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, "student@pucit.edu.pk") }, "TestAuth");
        var user = new ClaimsPrincipal(identity);

        var result = await AuthorizeAsync(user, policy);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task CanViewRegistrationsPolicy_DeniesUserWithoutClaim()
    {
        var policy = await GetPolicyAsync(AuthorizationPolicies.CanViewRegistrations);
        var user = UserWithPermissions(
            PermissionClaims.CanApproveEvents,
            PermissionClaims.CanManageCategories,
            PermissionClaims.CanManageUsers);

        var result = await AuthorizeAsync(user, policy);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task CanDeleteEventsPolicy_DeniesUserWithoutClaim()
    {
        var policy = await GetPolicyAsync(AuthorizationPolicies.CanDeleteEvents);
        var user = UserWithPermissions(
            PermissionClaims.CanApproveEvents,
            PermissionClaims.CanManageCategories,
            PermissionClaims.CanManageUsers,
            PermissionClaims.CanViewRegistrations);

        var result = await AuthorizeAsync(user, policy);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task Policy_DeniesUserWithWrongClaimType()

    {
        var policy = await GetPolicyAsync(AuthorizationPolicies.CanApproveEvents);
        var identity = new ClaimsIdentity(new[]
        {
            new Claim("role-permission", PermissionClaims.CanApproveEvents)
        }, "TestAuth");
        var user = new ClaimsPrincipal(identity);

        var result = await AuthorizeAsync(user, policy);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public void AdminController_KeepsAdminRoleAndApprovePolicyEnforcedTogether()
    {
        var controllerType = typeof(Eventora_Project.Controllers.AdminController);
        var classAuthorize = controllerType.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), true)
            .Cast<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>()
            .ToList();

        var approve = controllerType.GetMethod(nameof(Eventora_Project.Controllers.AdminController.ApproveEvent));
        var reject = controllerType.GetMethod(nameof(Eventora_Project.Controllers.AdminController.RejectEvent));

        var approveAuthorize = approve!.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), true)
            .Cast<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>()
            .ToList();
        var rejectAuthorize = reject!.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), true)
            .Cast<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>()
            .ToList();

        Assert.Contains(classAuthorize, a => a.Roles == "Admin");
        Assert.Contains(approveAuthorize, a => a.Policy == AuthorizationPolicies.CanApproveEvents);
        Assert.Contains(rejectAuthorize, a => a.Policy == AuthorizationPolicies.CanApproveEvents);
        Assert.DoesNotContain(approveAuthorize, a => !string.IsNullOrEmpty(a.Roles)); // role stays at class level
        Assert.DoesNotContain(rejectAuthorize, a => !string.IsNullOrEmpty(a.Roles));
    }

    [Fact]
    public async Task RoleClaimsSeeder_SeededAdminClaims_SatisfyAllPolicies()
    {
        var adminRole = new IdentityRole("Admin");
        var roleManager = MockRoleManager();
        roleManager.Setup(m => m.FindByNameAsync("Admin")).ReturnsAsync(adminRole);
        roleManager.Setup(m => m.FindByNameAsync("SocietyHead")).ReturnsAsync(new IdentityRole("SocietyHead"));
        roleManager.Setup(m => m.FindByNameAsync("Student")).ReturnsAsync(new IdentityRole("Student"));
        var existing = new List<Claim>();
        roleManager.Setup(m => m.GetClaimsAsync(adminRole)).ReturnsAsync(() => existing.ToList());
        roleManager.Setup(m => m.AddClaimAsync(adminRole, It.IsAny<Claim>()))
            .Callback<IdentityRole, Claim>((_, c) => existing.Add(c))
            .ReturnsAsync(IdentityResult.Success);

        await RoleClaimsSeeder.SeedAsync(BuildProvider(roleManager.Object));

        var identity = new ClaimsIdentity(existing, "TestAuth");
        var user = new ClaimsPrincipal(identity);

        Assert.True((await AuthorizeAsync(user, await GetPolicyAsync(AuthorizationPolicies.CanApproveEvents))).Succeeded);
        Assert.True((await AuthorizeAsync(user, await GetPolicyAsync(AuthorizationPolicies.CanDeleteEvents))).Succeeded);
        Assert.True((await AuthorizeAsync(user, await GetPolicyAsync(AuthorizationPolicies.CanManageCategories))).Succeeded);
        Assert.True((await AuthorizeAsync(user, await GetPolicyAsync(AuthorizationPolicies.CanManageUsers))).Succeeded);
        Assert.True((await AuthorizeAsync(user, await GetPolicyAsync(AuthorizationPolicies.CanViewRegistrations))).Succeeded);
    }

    private static void AssertClaimRequirement(AuthorizationPolicy policy, string expectedPermission)
    {
        var requirements = policy.Requirements.OfType<ClaimsAuthorizationRequirement>().ToList();
        Assert.Single(requirements);
        Assert.Equal(PermissionClaims.PermissionType, requirements[0].ClaimType);
        Assert.NotNull(requirements[0].AllowedValues);
        Assert.Contains(expectedPermission, requirements[0].AllowedValues!);
    }

    private static ClaimsPrincipal UserWithPermissions(params string[] permissions)
    {
        var claims = permissions.Select(p => new Claim(PermissionClaims.PermissionType, p));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
    }

    private static async Task<AuthorizationPolicy> GetPolicyAsync(string policyName)
    {
        var options = BuildAuthorizationOptions();
        var provider = new DefaultAuthorizationPolicyProvider(Options.Create(options));
        var policy = await provider.GetPolicyAsync(policyName);
        Assert.NotNull(policy);
        return policy!;
    }

    private static AuthorizationOptions BuildAuthorizationOptions()
    {
        // Mirrors Program.cs registration (actual constants/pattern) to validate policy behavior.
        var options = new AuthorizationOptions();
        options.AddPolicy(AuthorizationPolicies.CanApproveEvents, policy =>
            policy.RequireClaim(PermissionClaims.PermissionType, PermissionClaims.CanApproveEvents));
        options.AddPolicy(AuthorizationPolicies.CanDeleteEvents, policy =>
            policy.RequireClaim(PermissionClaims.PermissionType, PermissionClaims.CanDeleteEvents));
        options.AddPolicy(AuthorizationPolicies.CanManageCategories, policy =>

            policy.RequireClaim(PermissionClaims.PermissionType, PermissionClaims.CanManageCategories));
        options.AddPolicy(AuthorizationPolicies.CanManageUsers, policy =>
            policy.RequireClaim(PermissionClaims.PermissionType, PermissionClaims.CanManageUsers));
        options.AddPolicy(AuthorizationPolicies.CanViewRegistrations, policy =>
            policy.RequireClaim(PermissionClaims.PermissionType, PermissionClaims.CanViewRegistrations));
        return options;
    }

    private static async Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, AuthorizationPolicy policy)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthorization();
        var provider = services.BuildServiceProvider();
        var authorizationService = provider.GetRequiredService<IAuthorizationService>();
        return await authorizationService.AuthorizeAsync(user, resource: null, policy);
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
