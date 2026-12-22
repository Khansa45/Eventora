using Eventora_Project.Authorization;
using Eventora_Project.Caching;
using Eventora_Project.Data;
using Eventora_Project.Hubs;
using Eventora_Project.Models;
using Eventora_Project.Repositories;
using Eventora_Project.Repositories.Interfaces;
using Eventora_Project.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var connectionString = DatabaseReadiness.GetRequiredConnectionString(builder.Configuration);

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddSignalR();

builder.Services.AddMemoryCache();
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.Name = ".Eventora.Session";
});

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(connectionString));

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireNonAlphanumeric = true;
    options.Password.RequiredLength = 8;

    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.AllowedForNewUsers = true;
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders();

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(AuthorizationPolicies.CanApproveEvents, policy =>
        policy.RequireClaim(PermissionClaims.PermissionType, PermissionClaims.CanApproveEvents));

    options.AddPolicy(AuthorizationPolicies.CanDeleteEvents, policy =>
        policy.RequireClaim(PermissionClaims.PermissionType, PermissionClaims.CanDeleteEvents));

    options.AddPolicy(AuthorizationPolicies.CanManageCategories, policy =>
        policy.RequireClaim(PermissionClaims.PermissionType, PermissionClaims.CanManageCategories));

    options.AddPolicy(AuthorizationPolicies.CanManageUsers, policy =>
        policy.RequireClaim(PermissionClaims.PermissionType, PermissionClaims.CanManageUsers));

    options.AddPolicy(AuthorizationPolicies.CanViewRegistrations, policy =>
        policy.RequireClaim(PermissionClaims.PermissionType, PermissionClaims.CanViewRegistrations));
});

builder.Services.AddScoped<IEventRepository, EventRepository>();
builder.Services.AddScoped<IRegistrationRepository, RegistrationRepository>();
builder.Services.AddScoped<ICategoryRepository, CategoryRepository>();
builder.Services.AddScoped<IUserManagementRepository, UserManagementRepository>();
builder.Services.AddScoped<CategoryCache>();
builder.Services.AddScoped<IEventStatusNotificationSender, EventStatusNotificationSender>();
builder.Services.AddScoped<IUserRoleManagementService, UserRoleManagementService>();
builder.Services.AddScoped(typeof(IRepository<>), typeof(Repository<>));

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await DatabaseReadiness.EnsureReadyAsync(dbContext);
}

await RoleClaimsSeeder.SeedAsync(app.Services);

if (args.Contains("--provision-dev-accounts", StringComparer.OrdinalIgnoreCase))
{
    await DevelopmentIdentityProvisioner.ProvisionAsync(app.Services, app.Environment);
    return;
}

if (args.Contains(ProductionAdminProvisioner.ProvisionCommand, StringComparer.OrdinalIgnoreCase))
{
    await ProductionAdminProvisioner.ProvisionAsync(app.Services);
    return;
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseMiddleware<Eventora_Project.Middleware.RequestLoggingMiddleware>();

app.UseHttpsRedirection();
app.UseRouting();
app.UseSession();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapHub<NotificationHub>("/hubs/notifications");

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();

