using Eventora_Project.Models;
using Microsoft.AspNetCore.Identity;

namespace Eventora_Project.Data
{
    public static class ProductionAdminProvisioner
    {
        public const string ProvisionCommand = "--provision-admin";
        public const string AllowEnvironmentVariable = "EVENTORA_ALLOW_ADMIN_PROVISIONING";
        public const string AdminEmailVariable = "EVENTORA_ADMIN_EMAIL";
        public const string AdminPasswordVariable = "EVENTORA_ADMIN_PASSWORD";
        public const string AdminFullNameVariable = "EVENTORA_ADMIN_FULLNAME";
        public const string AdminRole = "Admin";

        public static async Task ProvisionAsync(IServiceProvider services, Func<string, string?>? getEnvironmentVariable = null)
        {
            getEnvironmentVariable ??= Environment.GetEnvironmentVariable;
            EnsureProvisioningGuard(getEnvironmentVariable(AllowEnvironmentVariable));
            var options = ReadOptions(getEnvironmentVariable);

            using var scope = services.CreateScope();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

            await EnsureRoleAsync(roleManager, AdminRole);
            await EnsureNoExistingAdminAsync(userManager, options.Email);

            var user = new ApplicationUser
            {
                UserName = options.Email,
                Email = options.Email,
                FullName = options.FullName,
                EmailConfirmed = true
            };

            var createResult = await userManager.CreateAsync(user, options.Password);
            if (!createResult.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Could not create admin account '{options.Email}': {FormatErrors(createResult.Errors)}");
            }

            var roleResult = await userManager.AddToRoleAsync(user, AdminRole);
            if (!roleResult.Succeeded)
            {
                var deleteResult = await userManager.DeleteAsync(user);
                if (!deleteResult.Succeeded)
                {
                    throw new InvalidOperationException(
                        $"Could not assign role '{AdminRole}' to newly created admin account '{options.Email}': {FormatErrors(roleResult.Errors)} " +
                        $"Rollback failed: {FormatErrors(deleteResult.Errors)}");
                }

                throw new InvalidOperationException(
                    $"Could not assign role '{AdminRole}' to newly created admin account '{options.Email}': {FormatErrors(roleResult.Errors)}");
            }

            Console.WriteLine($"Created '{AdminRole}' account '{options.Email}'.");
        }

        public static void EnsureProvisioningGuard(string? allowValue = null)
        {
            var allowed = allowValue ?? Environment.GetEnvironmentVariable(AllowEnvironmentVariable);
            if (!string.Equals(allowed, "1", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Admin provisioning refused because '{AllowEnvironmentVariable}' is not set to '1'.");
            }
        }

        public static AdminProvisioningOptions ReadOptions(Func<string, string?>? getEnvironmentVariable = null)
        {
            getEnvironmentVariable ??= Environment.GetEnvironmentVariable;

            var email = Required(getEnvironmentVariable, AdminEmailVariable).Trim();
            var password = Required(getEnvironmentVariable, AdminPasswordVariable);
            var fullName = getEnvironmentVariable(AdminFullNameVariable);

            ValidateEmail(email, AdminEmailVariable);

            if (string.IsNullOrWhiteSpace(fullName))
            {
                fullName = "System Administrator";
            }

            return new AdminProvisioningOptions(email, password, fullName.Trim());
        }

        private static async Task EnsureNoExistingAdminAsync(UserManager<ApplicationUser> userManager, string email)
        {
            var existingUser = await userManager.FindByEmailAsync(email);
            if (existingUser is not null)
            {
                throw new InvalidOperationException(
                    $"Admin provisioning refused because an account for '{email}' already exists. Existing accounts are not modified.");
            }

            var existingAdmins = await userManager.GetUsersInRoleAsync(AdminRole);
            if (existingAdmins.Count > 0)
            {
                throw new InvalidOperationException(
                    "Admin provisioning refused because an Admin account already exists.");
            }
        }

        private static string Required(Func<string, string?> getEnvironmentVariable, string variableName)
        {
            var value = getEnvironmentVariable(variableName);
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new InvalidOperationException($"Missing required environment variable '{variableName}'.");
            }

            return value;
        }

        private static void ValidateEmail(string email, string variableName)
        {
            if (!email.Contains('@') || email.StartsWith('@') || email.EndsWith('@') || email.Contains(' ') || email.Contains('\t'))
            {
                throw new InvalidOperationException($"Environment variable '{variableName}' must be a valid email address.");
            }
        }

        private static async Task EnsureRoleAsync(RoleManager<IdentityRole> roleManager, string role)
        {
            if (await roleManager.RoleExistsAsync(role))
            {
                return;
            }

            var result = await roleManager.CreateAsync(new IdentityRole(role));
            if (!result.Succeeded)
            {
                throw new InvalidOperationException($"Could not create role '{role}': {FormatErrors(result.Errors)}");
            }
        }

        private static string FormatErrors(IEnumerable<IdentityError> errors)
        {
            return string.Join("; ", errors.Select(error => error.Description));
        }

        public sealed record AdminProvisioningOptions(string Email, string Password, string FullName);
    }
}
