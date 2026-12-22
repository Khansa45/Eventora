using System.Data;
using Eventora_Project.Data;
using Eventora_Project.Models;
using Eventora_Project.Repositories.Results;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Eventora_Project.Services
{
    public class UserRoleManagementService : IUserRoleManagementService
    {
        private static readonly string[] AllowedRoles = { "Admin", "SocietyHead", "Student" };

        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;

        public UserRoleManagementService(ApplicationDbContext context, UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        public async Task<UserRoleChangeResult> ChangeRoleAsync(string targetUserId, string requestedRole, string currentAdminUserId)
        {
            if (string.IsNullOrWhiteSpace(targetUserId))
            {
                return new UserRoleChangeResult(UserRoleChangeOutcome.NotFound, "User not found.");
            }

            if (string.IsNullOrWhiteSpace(requestedRole) || !AllowedRoles.Contains(requestedRole, StringComparer.Ordinal))
            {
                return new UserRoleChangeResult(UserRoleChangeOutcome.InvalidRole, "Select a valid role.");
            }

            if (string.IsNullOrWhiteSpace(currentAdminUserId))
            {
                return new UserRoleChangeResult(UserRoleChangeOutcome.IdentityFailure, "Unable to confirm the current admin user.");
            }

            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
                try
                {
                    // Serialize admin-count decisions by locking admin role membership rows.
                    await _context.Database.ExecuteSqlRawAsync(@"
SELECT ur.[UserId]
FROM [AspNetUserRoles] ur WITH (UPDLOCK, HOLDLOCK)
INNER JOIN [AspNetRoles] r WITH (UPDLOCK, HOLDLOCK) ON r.[Id] = ur.[RoleId]
WHERE r.[NormalizedName] = N'ADMIN';");

                    var targetUser = await _userManager.FindByIdAsync(targetUserId);
                    if (targetUser == null)
                    {
                        await transaction.RollbackAsync();
                        return new UserRoleChangeResult(UserRoleChangeOutcome.NotFound, "User not found.");
                    }

                    var currentRoles = (await _userManager.GetRolesAsync(targetUser)).ToList();
                    var managedCurrentRoles = currentRoles.Where(r => AllowedRoles.Contains(r, StringComparer.Ordinal)).ToList();

                    var isTargetAdmin = currentRoles.Contains("Admin", StringComparer.Ordinal);
                    var requestedIsAdmin = string.Equals(requestedRole, "Admin", StringComparison.Ordinal);

                    if (managedCurrentRoles.Count == 1 &&
                        string.Equals(managedCurrentRoles[0], requestedRole, StringComparison.Ordinal))
                    {
                        await transaction.RollbackAsync();
                        return new UserRoleChangeResult(UserRoleChangeOutcome.AlreadyInRole, $"User already has the '{requestedRole}' role.");
                    }

                    if (isTargetAdmin && !requestedIsAdmin)
                    {
                        if (string.Equals(targetUser.Id, currentAdminUserId, StringComparison.Ordinal))
                        {
                            await transaction.RollbackAsync();
                            return new UserRoleChangeResult(UserRoleChangeOutcome.SelfDemotionBlocked, "You cannot remove your own Admin role.");
                        }

                        var adminCount = await (from ur in _context.UserRoles
                                                join r in _context.Roles on ur.RoleId equals r.Id
                                                where r.NormalizedName == "ADMIN"
                                                select ur.UserId).CountAsync();

                        if (adminCount <= 1)
                        {
                            await transaction.RollbackAsync();
                            return new UserRoleChangeResult(UserRoleChangeOutcome.LastAdminBlocked, "Cannot demote the last remaining Admin.");
                        }
                    }

                    var rolesToRemove = currentRoles.Where(r => AllowedRoles.Contains(r, StringComparer.Ordinal) && !string.Equals(r, requestedRole, StringComparison.Ordinal)).ToList();
                    if (rolesToRemove.Count > 0)
                    {
                        var removeResult = await _userManager.RemoveFromRolesAsync(targetUser, rolesToRemove);
                        if (!removeResult.Succeeded)
                        {
                            await transaction.RollbackAsync();
                            return Failure(removeResult);
                        }
                    }

                    if (!currentRoles.Contains(requestedRole, StringComparer.Ordinal))
                    {
                        var addResult = await _userManager.AddToRoleAsync(targetUser, requestedRole);
                        if (!addResult.Succeeded)
                        {
                            await transaction.RollbackAsync();
                            return Failure(addResult);
                        }
                    }

                    var stampResult = await _userManager.UpdateSecurityStampAsync(targetUser);
                    if (!stampResult.Succeeded)
                    {
                        await transaction.RollbackAsync();
                        return Failure(stampResult);
                    }

                    await transaction.CommitAsync();
                    return new UserRoleChangeResult(UserRoleChangeOutcome.Succeeded, $"Role updated to '{requestedRole}'.");
                }
                catch (DbUpdateConcurrencyException)
                {
                    await transaction.RollbackAsync();
                    return new UserRoleChangeResult(UserRoleChangeOutcome.ConcurrencyConflict, "The user was modified by another request. Please try again.");
                }
                catch (DbUpdateException)
                {
                    await transaction.RollbackAsync();
                    return new UserRoleChangeResult(UserRoleChangeOutcome.ConcurrencyConflict, "The role change conflicted with another update. Please try again.");
                }
            });
        }

        private static UserRoleChangeResult Failure(IdentityResult result)
        {
            var message = string.Join("; ", result.Errors.Select(e => e.Description));
            if (string.IsNullOrWhiteSpace(message))
            {
                message = "The role change could not be completed.";
            }

            return new UserRoleChangeResult(UserRoleChangeOutcome.IdentityFailure, message);
        }
    }
}

