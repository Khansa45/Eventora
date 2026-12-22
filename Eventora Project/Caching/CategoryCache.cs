using Eventora_Project.Models;
using Eventora_Project.Repositories.Interfaces;
using Microsoft.Extensions.Caching.Memory;

namespace Eventora_Project.Caching
{
    public class CategoryCache
    {
        public const string CacheKey = "Eventora:Categories:OrderedByName";

        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);

        private readonly ICategoryRepository _categories;
        private readonly IMemoryCache _cache;

        public CategoryCache(ICategoryRepository categories, IMemoryCache cache)
        {
            _categories = categories;
            _cache = cache;
        }

        public async Task<List<Category>> GetOrderedAsync()
        {
            var categories = await _cache.GetOrCreateAsync(CacheKey, async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = CacheDuration;

                var databaseCategories = await _categories.GetOrderedByNameAsync();

                return databaseCategories
                    .Select(category => new Category
                    {
                        Id = category.Id,
                        Name = category.Name
                    })
                    .ToList();
            });

            var cached = categories ?? new List<Category>();
            return cached
                .Select(category => new Category
                {
                    Id = category.Id,
                    Name = category.Name
                })
                .ToList();
        }

        /// <summary>
        /// Removes the cached category list. Future category create, edit, or delete
        /// actions must call this after a successful database update.
        /// </summary>
        public void Invalidate()
        {
            _cache.Remove(CacheKey);
        }
    }
}
