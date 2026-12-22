using Eventora_Project.Data;
using Eventora_Project.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Eventora.Tests;

public class CategoryRelationshipTests
{
    [Fact]
    public async Task DeleteCategory_WhenEventsDependOnIt_IsRejectedByDatabaseForeignKey()
    {
        var connectionString = CreateConnectionString();
        await using var context = CreateContext(connectionString);

        try
        {
            await context.Database.EnsureCreatedAsync();
            await AddEventForCategoryAsync(context, 1);
            context.ChangeTracker.Clear();

            var category = await context.Categories.SingleAsync(c => c.Id == 1);
            context.Categories.Remove(category);

            var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

            Assert.Contains("FK_Events_Categories_CategoryId", exception.ToString(), StringComparison.OrdinalIgnoreCase);
            Assert.True(await context.Categories.AsNoTracking().AnyAsync(c => c.Id == 1));
            Assert.Equal(1, await context.Events.AsNoTracking().CountAsync());
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
            SqlConnection.ClearAllPools();
        }
    }

    [Fact]
    public async Task DeleteCategory_WhenNoEventsDependOnIt_Succeeds()
    {
        var connectionString = CreateConnectionString();
        await using var context = CreateContext(connectionString);

        try
        {
            await context.Database.EnsureCreatedAsync();

            var category = await context.Categories.SingleAsync(c => c.Id == 1);
            context.Categories.Remove(category);

            await context.SaveChangesAsync();

            Assert.False(await context.Categories.AsNoTracking().AnyAsync(c => c.Id == 1));
            Assert.Equal(0, await context.Events.AsNoTracking().CountAsync());
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
            SqlConnection.ClearAllPools();
        }
    }

    private static string CreateConnectionString()
    {
        var databaseName = $"Eventora_RelationshipTests_{Guid.NewGuid():N}";
        return $"Data Source=(localdb)\\MSSQLLocalDB;Initial Catalog={databaseName};Integrated Security=True;TrustServerCertificate=True";
    }

    private static ApplicationDbContext CreateContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        return new ApplicationDbContext(options);
    }

    private static async Task AddEventForCategoryAsync(ApplicationDbContext context, int categoryId)
    {
        var societyHead = new ApplicationUser
        {
            Id = "head-1",
            FullName = "Society Head",
            UserName = "head@example.com",
            NormalizedUserName = "HEAD@EXAMPLE.COM"
        };

        context.Users.Add(societyHead);
        await context.SaveChangesAsync();

        context.Events.Add(new Event
        {
            Title = "Tech Talk",
            Description = "Technology event",
            EventDate = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc),
            Venue = "Main Hall",
            City = "Lahore",
            AvailableSeats = 10,
            TotalCapacity = 10,
            Status = "Pending",
            CategoryId = categoryId,
            SocietyHeadId = societyHead.Id
        });

        await context.SaveChangesAsync();
    }
}
