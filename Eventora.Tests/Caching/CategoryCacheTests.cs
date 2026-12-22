using Eventora_Project.Caching;
using Eventora_Project.Models;
using Eventora_Project.Repositories.Interfaces;
using Microsoft.Extensions.Caching.Memory;
using Moq;

namespace Eventora.Tests.Caching;

public class CategoryCacheTests
{
    [Fact]
    public async Task GetOrderedAsync_CacheMiss_LoadsFromRepositoryAndStoresResult()
    {
        var repo = new Mock<ICategoryRepository>();
        repo.Setup(r => r.GetOrderedByNameAsync()).ReturnsAsync(new List<Category>
        {
            new() { Id = 2, Name = "Sports" },
            new() { Id = 1, Name = "Academic" }
        });
        using var memoryCache = new MemoryCache(new MemoryCacheOptions());
        var cache = new CategoryCache(repo.Object, memoryCache);

        var result = await cache.GetOrderedAsync();

        Assert.Collection(result,
            c => { Assert.Equal(2, c.Id); Assert.Equal("Sports", c.Name); },
            c => { Assert.Equal(1, c.Id); Assert.Equal("Academic", c.Name); });
        repo.Verify(r => r.GetOrderedByNameAsync(), Times.Once);
        Assert.True(memoryCache.TryGetValue(CategoryCache.CacheKey, out _));
    }

    [Fact]
    public async Task GetOrderedAsync_CacheHit_DoesNotCallRepositoryAgain()
    {
        var repo = new Mock<ICategoryRepository>();
        repo.Setup(r => r.GetOrderedByNameAsync()).ReturnsAsync(new List<Category>
        {
            new() { Id = 1, Name = "Technology" }
        });
        using var memoryCache = new MemoryCache(new MemoryCacheOptions());
        var cache = new CategoryCache(repo.Object, memoryCache);

        var first = await cache.GetOrderedAsync();
        var second = await cache.GetOrderedAsync();

        Assert.Single(first);
        Assert.Single(second);
        Assert.Equal("Technology", second[0].Name);
        repo.Verify(r => r.GetOrderedByNameAsync(), Times.Once);
    }

    [Fact]
    public async Task GetOrderedAsync_ExpiredEntry_ReloadsFromRepository()
    {
        var repo = new Mock<ICategoryRepository>();
        repo.SetupSequence(r => r.GetOrderedByNameAsync())
            .ReturnsAsync(new List<Category> { new() { Id = 1, Name = "Old" } })
            .ReturnsAsync(new List<Category> { new() { Id = 1, Name = "New" } });
        using var memoryCache = new MemoryCache(new MemoryCacheOptions());
        var cache = new CategoryCache(repo.Object, memoryCache);

        var first = await cache.GetOrderedAsync();
        memoryCache.Remove(CategoryCache.CacheKey); // simulates expiration/eviction
        var second = await cache.GetOrderedAsync();

        Assert.Equal("Old", first[0].Name);
        Assert.Equal("New", second[0].Name);
        repo.Verify(r => r.GetOrderedByNameAsync(), Times.Exactly(2));
    }

    [Fact]
    public async Task Invalidate_RemovesCachedData_SoNextCallReloads()
    {
        var repo = new Mock<ICategoryRepository>();
        repo.SetupSequence(r => r.GetOrderedByNameAsync())
            .ReturnsAsync(new List<Category> { new() { Id = 1, Name = "Before" } })
            .ReturnsAsync(new List<Category> { new() { Id = 1, Name = "After" } });
        using var memoryCache = new MemoryCache(new MemoryCacheOptions());
        var cache = new CategoryCache(repo.Object, memoryCache);

        var before = await cache.GetOrderedAsync();
        cache.Invalidate();
        var after = await cache.GetOrderedAsync();

        Assert.Equal("Before", before[0].Name);
        Assert.Equal("After", after[0].Name);
        repo.Verify(r => r.GetOrderedByNameAsync(), Times.Exactly(2));
    }

    [Fact]
    public async Task GetOrderedAsync_ReturnsDefensiveCopies_MutationsDoNotAffectCache()
    {
        var repo = new Mock<ICategoryRepository>();
        repo.Setup(r => r.GetOrderedByNameAsync()).ReturnsAsync(new List<Category>
        {
            new() { Id = 1, Name = "Original" }
        });
        using var memoryCache = new MemoryCache(new MemoryCacheOptions());
        var cache = new CategoryCache(repo.Object, memoryCache);

        var first = await cache.GetOrderedAsync();
        first[0].Name = "Mutated";
        first.Add(new Category { Id = 99, Name = "Injected" });

        var second = await cache.GetOrderedAsync();

        Assert.Equal("Original", second[0].Name);
        Assert.Single(second);
        repo.Verify(r => r.GetOrderedByNameAsync(), Times.Once);
    }
}
