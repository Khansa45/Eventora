using System.Security.Claims;
using Microsoft.AspNetCore.Identity;

namespace Eventora_Project.Authorization
{
    public static class RoleClaimsSeeder
    {
        public static readonly string[] RequiredRoles = { "Admin", "SocietyHead", "Student" };

        public static async Task SeedAsync(IServiceProvider services)
        {
            using var scope = services.CreateScope();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

            await EnsureRoleWithPermissionsAsync(roleManager, "Admin", PermissionClaims.All);
            await EnsureRoleExistsAsync(roleManager, "SocietyHead");
            await EnsureRoleExistsAsync(roleManager, "Student");
        }

        private static async Task EnsureRoleWithPermissionsAsync(
            RoleManager<IdentityRole> roleManager,
            string roleName,
            IEnumerable<string> permissions)
        {
            var role = await EnsureRoleExistsAsync(roleManager, roleName);

            var existingClaims = await roleManager.GetClaimsAsync(role);
            foreach (var permission in permissions)
            {
                var alreadyAssigned = existingClaims.Any(claim =>
                    string.Equals(claim.Type, PermissionClaims.PermissionType, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(claim.Value, permission, StringComparison.Ordinal));

                if (alreadyAssigned)
                {
                    continue;
                }

                var addResult = await roleManager.AddClaimAsync(
                    role,
                    new Claim(PermissionClaims.PermissionType, permission));

                if (!addResult.Succeeded)
                {
                    throw new InvalidOperationException(
                        $"Could not assign claim '{permission}' to role '{roleName}': {string.Join("; ", addResult.Errors.Select(e => e.Description))}");
                }
            }
        }

        private static async Task<IdentityRole> EnsureRoleExistsAsync(RoleManager<IdentityRole> roleManager, string roleName)
        {
            var role = await roleManager.FindByNameAsync(roleName);
            if (role != null)
            {
                return role;
            }

            role = new IdentityRole(roleName);
            var createResult = await roleManager.CreateAsync(role);
            if (!createResult.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Could not create role '{roleName}': {string.Join("; ", createResult.Errors.Select(e => e.Description))}");
            }

            return role;
        }
    }
}
