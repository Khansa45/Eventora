using Eventora_Project.Repositories.Results;

namespace Eventora_Project.Services
{
    public interface IUserRoleManagementService
    {
        Task<UserRoleChangeResult> ChangeRoleAsync(string targetUserId, string requestedRole, string currentAdminUserId);
    }
}
