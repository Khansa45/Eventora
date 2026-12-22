using Eventora_Project.Data;
using Eventora_Project.Models;
using Eventora_Project.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Eventora.Tests;

public class UserManagementRepositoryTests
{
    [Fact]
    public async Task GetUsersAsync_ReturnsProjectedUsersWithRolesAndStatus()
    {
        var connectionString = CreateConnectionString();
        await using var context = CreateContext(connectionString);

        try
        {
            await context.Database.EnsureCreatedAsync();
            await SeedAsync(context);
            context.ChangeTracker.Clear();

            var repository = new UserManagementRepository(context);
            var result = await repository.GetUsersAsync(null, "All", "All", 1, 10);

            Assert.Equal(4, result.TotalCount);
            Assert.Equal(1, result.Page);
            Assert.Equal(10, result.PageSize);

            var admin = result.Items.Single(u => u.Email == "admin@example.com");
            Assert.Equal("Admin User", admin.FullName);
            Assert.Null(admin.StudentId);
            Assert.Contains("Admin", admin.Roles);
            Assert.Equal("Active", admin.AccountStatus);
            Assert.True(admin.EmailConfirmed);

            var locked = result.Items.Single(u => u.Email == "locked@example.com");
            Assert.Equal("Locked", locked.AccountStatus);
            Assert.Contains("Student", locked.Roles);

            // Projection should not expose sensitive Identity fields
            var props = typeof(Eventora_Project.Repositories.Results.UserManagementListItem).GetProperties().Select(p => p.Name).OrderBy(n => n).ToArray();
            Assert.DoesNotContain("PasswordHash", props);
            Assert.DoesNotContain("SecurityStamp", props);
            Assert.DoesNotContain("ConcurrencyStamp", props);
            Assert.DoesNotContain("PhoneNumber", props);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
            SqlConnection.ClearAllPools();
        }
    }

    [Fact]
    public async Task GetUsersAsync_SearchFiltersByNameEmailOrStudentId()
    {
        var connectionString = CreateConnectionString();
        await using var context = CreateContext(connectionString);

        try
        {
            await context.Database.EnsureCreatedAsync();
            await SeedAsync(context);

            var repository = new UserManagementRepository(context);

            var byName = await repository.GetUsersAsync("Alice", "All", "All", 1, 10);
            Assert.Single(byName.Items);
            Assert.Equal("alice@example.com", byName.Items[0].Email);

            var byEmail = await repository.GetUsersAsync("HEAD@EXAMPLE.COM", "All", "All", 1, 10);
            Assert.Single(byEmail.Items);
            Assert.Equal("head@example.com", byEmail.Items[0].Email);

            var byStudentId = await repository.GetUsersAsync("STU-002", "All", "All", 1, 10);
            Assert.Single(byStudentId.Items);
            Assert.Equal("locked@example.com", byStudentId.Items[0].Email);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
            SqlConnection.ClearAllPools();
        }
    }

    [Fact]
    public async Task GetUsersAsync_FiltersByRoleAndStatus()
    {
        var connectionString = CreateConnectionString();
        await using var context = CreateContext(connectionString);

        try
        {
            await context.Database.EnsureCreatedAsync();
            await SeedAsync(context);

            var repository = new UserManagementRepository(context);

            var students = await repository.GetUsersAsync(null, "Student", "All", 1, 10);
            Assert.Equal(2, students.TotalCount);
            Assert.All(students.Items, i => Assert.Contains("Student", i.Roles));

            var locked = await repository.GetUsersAsync(null, "All", "Locked", 1, 10);
            Assert.Single(locked.Items);
            Assert.Equal("locked@example.com", locked.Items[0].Email);

            var activeAdmins = await repository.GetUsersAsync(null, "Admin", "Active", 1, 10);
            Assert.Single(activeAdmins.Items);
            Assert.Equal("admin@example.com", activeAdmins.Items[0].Email);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
            SqlConnection.ClearAllPools();
        }
    }

    [Fact]
    public async Task GetUsersAsync_PaginatesAndCapsPageSize()
    {
        var connectionString = CreateConnectionString();
        await using var context = CreateContext(connectionString);

        try
        {
            await context.Database.EnsureCreatedAsync();
            await SeedManyStudentsAsync(context, 60);

            var repository = new UserManagementRepository(context);

            var page1 = await repository.GetUsersAsync(null, "Student", "All", 1, 10);
            Assert.Equal(10, page1.Items.Count);
            Assert.Equal(60, page1.TotalCount);
            Assert.Equal(6, page1.TotalPages);
            Assert.Equal(1, page1.Page);

            var page2 = await repository.GetUsersAsync(null, "Student", "All", 2, 10);
            Assert.Equal(10, page2.Items.Count);
            Assert.NotEqual(page1.Items[0].UserId, page2.Items[0].UserId);

            var capped = await repository.GetUsersAsync(null, "Student", "All", 1, 500);
            Assert.Equal(50, capped.PageSize);
            Assert.Equal(50, capped.Items.Count);
            Assert.Equal(2, capped.TotalPages);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
            SqlConnection.ClearAllPools();
        }
    }

    [Fact]
    public async Task GetUsersAsync_WhenNoMatch_ReturnsEmptyResult()
    {
        var connectionString = CreateConnectionString();
        await using var context = CreateContext(connectionString);

        try
        {
            await context.Database.EnsureCreatedAsync();
            await SeedAsync(context);

            var repository = new UserManagementRepository(context);
            var result = await repository.GetUsersAsync("does-not-exist", "All", "All", 1, 10);

            Assert.Empty(result.Items);
            Assert.Equal(0, result.TotalCount);
            Assert.Equal(0, result.TotalPages);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
            SqlConnection.ClearAllPools();
        }
    }

    private static string CreateConnectionString()
    {
        var databaseName = $"Eventora_UserMgmtTests_{Guid.NewGuid():N}";
        return $"Data Source=(localdb)\\MSSQLLocalDB;Initial Catalog={databaseName};Integrated Security=True;TrustServerCertificate=True";
    }

    private static ApplicationDbContext CreateContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        return new ApplicationDbContext(options);
    }

    private static async Task SeedAsync(ApplicationDbContext context)
    {
        var adminRole = new Microsoft.AspNetCore.Identity.IdentityRole { Id = "role-admin", Name = "Admin", NormalizedName = "ADMIN" };
        var headRole = new Microsoft.AspNetCore.Identity.IdentityRole { Id = "role-head", Name = "SocietyHead", NormalizedName = "SOCIETYHEAD" };
        var studentRole = new Microsoft.AspNetCore.Identity.IdentityRole { Id = "role-student", Name = "Student", NormalizedName = "STUDENT" };
        context.Roles.AddRange(adminRole, headRole, studentRole);

        var admin = new ApplicationUser { Id = "u-admin", FullName = "Admin User", Email = "admin@example.com", NormalizedEmail = "ADMIN@EXAMPLE.COM", UserName = "admin@example.com", NormalizedUserName = "ADMIN@EXAMPLE.COM", EmailConfirmed = true };
        var head = new ApplicationUser { Id = "u-head", FullName = "Head User", Email = "head@example.com", NormalizedEmail = "HEAD@EXAMPLE.COM", UserName = "head@example.com", NormalizedUserName = "HEAD@EXAMPLE.COM", EmailConfirmed = true };
        var student = new ApplicationUser { Id = "u-student", FullName = "Alice Student", Email = "alice@example.com", NormalizedEmail = "ALICE@EXAMPLE.COM", UserName = "alice@example.com", NormalizedUserName = "ALICE@EXAMPLE.COM", StudentIdNumber = "STU-001", EmailConfirmed = false };
        var locked = new ApplicationUser { Id = "u-locked", FullName = "Locked Student", Email = "locked@example.com", NormalizedEmail = "LOCKED@EXAMPLE.COM", UserName = "locked@example.com", NormalizedUserName = "LOCKED@EXAMPLE.COM", StudentIdNumber = "STU-002", EmailConfirmed = true, LockoutEnd = DateTimeOffset.UtcNow.AddYears(10), LockoutEnabled = true };
        context.Users.AddRange(admin, head, student, locked);

        context.UserRoles.AddRange(
            new Microsoft.AspNetCore.Identity.IdentityUserRole<string> { UserId = admin.Id, RoleId = adminRole.Id },
            new Microsoft.AspNetCore.Identity.IdentityUserRole<string> { UserId = head.Id, RoleId = headRole.Id },
            new Microsoft.AspNetCore.Identity.IdentityUserRole<string> { UserId = student.Id, RoleId = studentRole.Id },
            new Microsoft.AspNetCore.Identity.IdentityUserRole<string> { UserId = locked.Id, RoleId = studentRole.Id });

        await context.SaveChangesAsync();
    }

    private static async Task SeedManyStudentsAsync(ApplicationDbContext context, int count)
    {
        var studentRole = new Microsoft.AspNetCore.Identity.IdentityRole { Id = "role-student", Name = "Student", NormalizedName = "STUDENT" };
        context.Roles.Add(studentRole);

        for (var i = 1; i <= count; i++)
        {
            var id = $"u-{i:D3}";
            context.Users.Add(new ApplicationUser
            {
                Id = id,
                FullName = $"Student {i:D3}",
                Email = $"student{i:D3}@example.com",
                NormalizedEmail = $"STUDENT{i:D3}@EXAMPLE.COM",
                UserName = $"student{i:D3}@example.com",
                NormalizedUserName = $"STUDENT{i:D3}@EXAMPLE.COM",
                StudentIdNumber = $"STU-{i:D3}",
                EmailConfirmed = true
            });
            context.UserRoles.Add(new Microsoft.AspNetCore.Identity.IdentityUserRole<string> { UserId = id, RoleId = studentRole.Id });
        }

        await context.SaveChangesAsync();
    }


    [Fact]
    public async Task GetUserDetailsAsync_WhenUserExists_ReturnsDetailsWithCountsAndRecentItems()
    {
        var connectionString = CreateConnectionString();
        await using var context = CreateContext(connectionString);

        try
        {
            await context.Database.EnsureCreatedAsync();
            await SeedAsync(context);

            var head = context.Users.Single(u => u.Id == "u-head");
            var student = context.Users.Single(u => u.Id == "u-student");

            context.Events.AddRange(
                new Event { Title = "Owned 1", Description = "d", EventDate = new DateTime(2026, 1, 1), Venue = "V", City = "C", AvailableSeats = 10, TotalCapacity = 10, Status = "Approved", CategoryId = 1, SocietyHeadId = head.Id },
                new Event { Title = "Owned 2", Description = "d", EventDate = new DateTime(2026, 2, 1), Venue = "V", City = "C", AvailableSeats = 10, TotalCapacity = 10, Status = "Pending", CategoryId = 1, SocietyHeadId = head.Id });
            await context.SaveChangesAsync();

            var e1 = context.Events.Single(e => e.Title == "Owned 1");
            var e2 = context.Events.Single(e => e.Title == "Owned 2");
            context.Registrations.AddRange(
                new Registration { EventId = e1.Id, StudentId = student.Id, RegisteredAt = new DateTime(2026, 3, 1), Status = "Confirmed" },
                new Registration { EventId = e2.Id, StudentId = student.Id, RegisteredAt = new DateTime(2026, 4, 1), Status = "Cancelled" });
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var repository = new UserManagementRepository(context);
            var detail = await repository.GetUserDetailsAsync(head.Id, 5);

            Assert.NotNull(detail);
            Assert.Equal("Head User", detail!.FullName);
            Assert.Equal("head@example.com", detail.Email);
            Assert.Contains("SocietyHead", detail.Roles);
            Assert.Equal("Active", detail.AccountStatus);
            Assert.Equal(2, detail.TotalEventsOwned);
            Assert.Equal(0, detail.TotalRegistrations);
            Assert.Equal(2, detail.RecentEvents.Count);
            Assert.Equal("Owned 2", detail.RecentEvents[0].Title); // newest first

            var studentDetail = await repository.GetUserDetailsAsync(student.Id, 5);
            Assert.NotNull(studentDetail);
            Assert.Equal(0, studentDetail!.TotalEventsOwned);
            Assert.Equal(2, studentDetail.TotalRegistrations);
            Assert.Equal(2, studentDetail.RecentRegistrations.Count);
            Assert.Equal("Owned 2", studentDetail.RecentRegistrations[0].EventTitle);

            var props = typeof(Eventora_Project.Repositories.Results.UserManagementDetail).GetProperties().Select(p => p.Name).ToArray();
            Assert.DoesNotContain("PasswordHash", props);
            Assert.DoesNotContain("SecurityStamp", props);
            Assert.DoesNotContain("ConcurrencyStamp", props);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
            SqlConnection.ClearAllPools();
        }
    }

    [Fact]
    public async Task GetUserDetailsAsync_WhenMissing_ReturnsNull()
    {
        var connectionString = CreateConnectionString();
        await using var context = CreateContext(connectionString);

        try
        {
            await context.Database.EnsureCreatedAsync();
            await SeedAsync(context);

            var repository = new UserManagementRepository(context);
            var detail = await repository.GetUserDetailsAsync("missing-id");

            Assert.Null(detail);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
            SqlConnection.ClearAllPools();
        }
    }
}

