using Eventora_Project.Data;
using Eventora_Project.Models;
using Eventora_Project.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Eventora_Project.Repositories
{
    public class CategoryRepository : ICategoryRepository
    {
        private readonly ApplicationDbContext _context;

        public CategoryRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<List<Category>> GetAllAsync()
        {
            return await _context.Categories.ToListAsync();
        }

        public async Task<List<Category>> GetOrderedByNameAsync()
        {
            return await _context.Categories
                .OrderBy(c => c.Name)
                .ToListAsync();
        }

        public async Task<bool> ExistsAsync(int id)
        {
            return await _context.Categories.AnyAsync(c => c.Id == id);
        }

        public async Task<Category?> GetByIdAsync(int id)
        {
            return await _context.Categories.FirstOrDefaultAsync(c => c.Id == id);
        }

        public async Task<bool> NameExistsAsync(string name, int? excludeId = null)
        {
            var normalizedName = name.Trim().ToLower();
            var categories = _context.Categories.AsQueryable();

            if (excludeId.HasValue)
            {
                categories = categories.Where(c => c.Id != excludeId.Value);
            }

            return await categories.AnyAsync(c => c.Name.ToLower() == normalizedName);
        }

        public async Task<bool> HasEventsAsync(int id)
        {
            return await _context.Events.AnyAsync(e => e.CategoryId == id);
        }

        public async Task AddAsync(Category category)
        {
            _context.Categories.Add(category);
            await _context.SaveChangesAsync();
        }

        public async Task UpdateAsync(Category category)
        {
            _context.Categories.Update(category);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(Category category)
        {
            _context.Categories.Remove(category);
            await _context.SaveChangesAsync();
        }
    }
}
