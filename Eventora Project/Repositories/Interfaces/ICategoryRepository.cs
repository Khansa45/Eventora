using Eventora_Project.Models;

namespace Eventora_Project.Repositories.Interfaces
{
    public interface ICategoryRepository
    {
        Task<List<Category>> GetAllAsync();

        Task<List<Category>> GetOrderedByNameAsync();

        Task<bool> ExistsAsync(int id);

        Task<Category?> GetByIdAsync(int id);

        Task<bool> NameExistsAsync(string name, int? excludeId = null);

        Task<bool> HasEventsAsync(int id);

        Task AddAsync(Category category);

        Task UpdateAsync(Category category);

        Task DeleteAsync(Category category);
    }
}
