using Eventora_Project.Data;
using Eventora_Project.Models;
using Eventora_Project.Repositories.Results;
using Eventora_Project.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Eventora.Tests;

public class UserRoleManagementServiceTests
{
    [Fact]
    public async Task ChangeRoleAsync_ChangesRoleAndUpdatesSecurityStamp()
    {
        var connectionString = CreateConnectionString();
        try
        {
            await using (var setup = CreateContext(connectionString))
            {
                await setup.Database.EnsureCreatedAsync();
                await SeedAsync(setup);
            }

            await using var context = CreateContext(connectionString);
            var service = CreateService(context);
            var before = await context.Users.AsNoTracking().SingleAsync(u => u.Id == "student-1");

            var result = await service.ChangeRoleAsync("student-1", "SocietyHead", "admin-1");

            Assert.Equal(UserRoleChangeOutcome.Succeeded, result.Outcome);
            var after = await context.Users.AsNoTracking().SingleAsync(u => u.Id == "student-1");
            Assert.NotEqual(before.SecurityStamp, after.SecurityStamp);
            var roles = await GetRolesAsync(connectionString, "student-1");
            Assert.Equal(new[] { "SocietyHead" }, roles);
        }
        finally
        {
            await CleanupAsync(connectionString);
        }
    }

    [Fact]
    public async Task ChangeRoleAsync_BlocksSelfDemotion()
    {
        var connectionString = CreateConnectionString();
        try
        {
            await using (var setup = CreateContext(connectionString))
            {
                await setup.Database.EnsureCreatedAsync();
                await SeedAsync(setup);
            }

            await using var context = CreateContext(connectionString);
            var service = CreateService(context);

            var result = await service.ChangeRoleAsync("admin-1", "Student", "admin-1");

            Assert.Equal(UserRoleChangeOutcome.SelfDemotionBlocked, result.Outcome);
            var roles = await GetRolesAsync(connectionString, "admin-1");
            Assert.Contains("Admin", roles);
        }
        finally
        {
            await CleanupAsync(connectionString);
        }
    }

    [Fact]
    public async Task ChangeRoleAsync_BlocksDemotingLastRemainingAdmin()
    {
        var connectionString = CreateConnectionString();
        try
        {
            await using (var setup = CreateContext(connectionString))
            {
                await setup.Database.EnsureCreatedAsync();
                await SeedAsync(setup, includeSecondAdmin: false);
            }

            await using var context = CreateContext(connectionString);
            var service = CreateService(context);

            // admin-2 acts, but only admin-1 exists as admin in DB? make admin-2 a society head actor not in admin role
            // use a non-self admin actor that is not the target; target is the only admin
            var result = await service.ChangeRoleAsync("admin-1", "Student", "admin-actor");

            Assert.Equal(UserRoleChangeOutcome.LastAdminBlocked, result.Outcome);
            var roles = await GetRolesAsync(connectionString, "admin-1");
            Assert.Contains("Admin", roles);
        }
        finally
        {
            await CleanupAsync(connectionString);
        }
    }

    [Fact]
    public async Task ChangeRoleAsync_RejectsInvalidRole()
    {
        var connectionString = CreateConnectionString();
        try
        {
            await using (var setup = CreateContext(connectionString))
            {
                await setup.Database.EnsureCreatedAsync();
                await SeedAsync(setup);
            }

            await using var context = CreateContext(connectionString);
            var service = CreateService(context);

            var result = await service.ChangeRoleAsync("student-1", "SuperAdmin", "admin-1");

            Assert.Equal(UserRoleChangeOutcome.InvalidRole, result.Outcome);
        }
        finally
        {
            await CleanupAsync(connectionString);
        }
    }

    [Fact]
    public async Task ChangeRoleAsync_ConcurrentDemotions_OnlyOneCanDemoteLastAdminsSafely()
    {
        var connectionString = CreateConnectionString();
        try
        {
            await using (var setup = CreateContext(connectionString))
            {
                await setup.Database.EnsureCreatedAsync();
                await SeedAsync(setup, includeSecondAdmin: true);
            }

            var barrier = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            async Task<UserRoleChangeResult> Run(string targetId, string actorId)
            {
                await barrier.Task;
                await using var context = CreateContext(connectionString);
                var service = CreateService(context);
                return await service.ChangeRoleAsync(targetId, "Student", actorId);
            }

            var t1 = Run("admin-1", "admin-2");
            var t2 = Run("admin-2", "admin-1");
            barrier.SetResult(true);
            var results = await Task.WhenAll(t1, t2);

            Assert.Contains(results, r => r.Outcome == UserRoleChangeOutcome.Succeeded);
            Assert.Contains(results, r => r.Outcome == UserRoleChangeOutcome.LastAdminBlocked || r.Outcome == UserRoleChangeOutcome.ConcurrencyConflict);

            var admin1Roles = await GetRolesAsync(connectionString, "admin-1");
            var admin2Roles = await GetRolesAsync(connectionString, "admin-2");
            var adminCount = (admin1Roles.Contains("Admin") ? 1 : 0) + (admin2Roles.Contains("Admin") ? 1 : 0);
            Assert.Equal(1, adminCount);
        }
        finally
        {
            await CleanupAsync(connectionString);
        }
    }

    private static UserRoleManagementService CreateService(ApplicationDbContext context)
    {
        var store = new UserStore<ApplicationUser, IdentityRole, ApplicationDbContext>(context);
        var options = Options.Create(new IdentityOptions());
        var userManager = new UserManager<ApplicationUser>(
            store,
            options,
            new PasswordHasher<ApplicationUser>(),
            new IUserValidator<ApplicationUser>[] { new UserValidator<ApplicationUser>() },
            new IPasswordValidator<ApplicationUser>[] { new PasswordValidator<ApplicationUser>() },
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            new ServiceCollection().BuildServiceProvider(),
            new LoggerFactory().CreateLogger<UserManager<ApplicationUser>>());
        return new UserRoleManagementService(context, userManager);
    }

    private static async Task<List<string>> GetRolesAsync(string connectionString, string userId)
    {
        await using var context = CreateContext(connectionString);
        return await (from ur in context.UserRoles
                      join r in context.Roles on ur.RoleId equals r.Id
                      where ur.UserId == userId
                      orderby r.Name
                      select r.Name!).ToListAsync();
    }

    private static string CreateConnectionString()
    {
        var databaseName = $"Eventora_UserRoleTests_{Guid.NewGuid():N}";
        return $"Data Source=(localdb)\\MSSQLLocalDB;Initial Catalog={databaseName};Integrated Security=True;TrustServerCertificate=True";
    }

    private static ApplicationDbContext CreateContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        return new ApplicationDbContext(options);
    }

    private static async Task SeedAsync(ApplicationDbContext context, bool includeSecondAdmin = true)
    {
        var adminRole = new IdentityRole { Id = "role-admin", Name = "Admin", NormalizedName = "ADMIN" };
        var headRole = new IdentityRole { Id = "role-head", Name = "SocietyHead", NormalizedName = "SOCIETYHEAD" };
        var studentRole = new IdentityRole { Id = "role-student", Name = "Student", NormalizedName = "STUDENT" };
        context.Roles.AddRange(adminRole, headRole, studentRole);

        var admin1 = new ApplicationUser { Id = "admin-1", FullName = "Admin One", Email = "admin1@example.com", UserName = "admin1@example.com", NormalizedEmail = "ADMIN1@EXAMPLE.COM", NormalizedUserName = "ADMIN1@EXAMPLE.COM", SecurityStamp = Guid.NewGuid().ToString() };
        var admin2 = new ApplicationUser { Id = "admin-2", FullName = "Admin Two", Email = "admin2@example.com", UserName = "admin2@example.com", NormalizedEmail = "ADMIN2@EXAMPLE.COM", NormalizedUserName = "ADMIN2@EXAMPLE.COM", SecurityStamp = Guid.NewGuid().ToString() };
        var student = new ApplicationUser { Id = "student-1", FullName = "Student One", Email = "student1@example.com", UserName = "student1@example.com", NormalizedEmail = "STUDENT1@EXAMPLE.COM", NormalizedUserName = "STUDENT1@EXAMPLE.COM", SecurityStamp = Guid.NewGuid().ToString() };
        var actor = new ApplicationUser { Id = "admin-actor", FullName = "Actor", Email = "actor@example.com", UserName = "actor@example.com", NormalizedEmail = "ACTOR@EXAMPLE.COM", NormalizedUserName = "ACTOR@EXAMPLE.COM", SecurityStamp = Guid.NewGuid().ToString() };
        context.Users.AddRange(admin1, student, actor);
        context.UserRoles.Add(new IdentityUserRole<string> { UserId = admin1.Id, RoleId = adminRole.Id });
        context.UserRoles.Add(new IdentityUserRole<string> { UserId = student.Id, RoleId = studentRole.Id });
        context.UserRoles.Add(new IdentityUserRole<string> { UserId = actor.Id, RoleId = headRole.Id });

        if (includeSecondAdmin)
        {
            context.Users.Add(admin2);
            context.UserRoles.Add(new IdentityUserRole<string> { UserId = admin2.Id, RoleId = adminRole.Id });
        }

        await context.SaveChangesAsync();
    }

    private static async Task CleanupAsync(string connectionString)
    {
        await using var context = CreateContext(connectionString);
        await context.Database.EnsureDeletedAsync();
        SqlConnection.ClearAllPools();
    }
}
