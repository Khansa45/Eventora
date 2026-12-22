using Eventora_Project.Repositories.Results;

namespace Eventora_Project.Repositories.Interfaces
{
    public interface IUserManagementRepository
    {
        Task<UserManagementPageResult> GetUsersAsync(
            string? search,
            string? role,
            string? status,
            int page,
            int pageSize);

        Task<UserManagementDetail?> GetUserDetailsAsync(string userId, int recentCount = 5);
    }
}
