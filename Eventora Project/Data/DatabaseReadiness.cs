using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Eventora_Project.Data
{
    public static class DatabaseReadiness
    {
        public const string DefaultConnectionName = "DefaultConnection";
        public const string MissingConnectionStringMessage =
            "Connection string 'ConnectionStrings:DefaultConnection' is not configured. " +
            "Set it in appsettings.Development.json for local development or configure an Azure App Service connection string/environment variable named 'ConnectionStrings__DefaultConnection'.";
        public const string DatabaseUnavailableMessage =
            "The configured database is not reachable. Verify the connection string and ensure the SQL Server/database is available before starting the application.";
        public const string MigrationHistoryUnavailableMessage =
            "Could not read the EF Core migration history. Ensure the database has been created and the deployment migration script (deploy/migrate.sql) has been applied before starting the application.";
        public const string NoMigrationsAppliedMessage =
            "No EF Core migrations are recorded for the configured database. Apply deploy/migrate.sql before starting the application. Automatic migrations are disabled.";

        public static string GetRequiredConnectionString(IConfiguration configuration)
        {
            var connectionString = configuration.GetConnectionString(DefaultConnectionName);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(MissingConnectionStringMessage);
            }

            return connectionString;
        }

        public static async Task EnsureReadyAsync(ApplicationDbContext dbContext, CancellationToken cancellationToken = default)
        {
            bool canConnect;
            try
            {
                canConnect = await dbContext.Database.CanConnectAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(DatabaseUnavailableMessage, ex);
            }

            if (!canConnect)
            {
                throw new InvalidOperationException(DatabaseUnavailableMessage);
            }

            IReadOnlyCollection<string> appliedMigrations;
            try
            {
                appliedMigrations = (await dbContext.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(MigrationHistoryUnavailableMessage, ex);
            }

            var pendingMigrations = (await dbContext.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
            ValidateMigrationState(appliedMigrations, pendingMigrations);
        }

        public static void ValidateMigrationState(IReadOnlyCollection<string> appliedMigrations, IReadOnlyCollection<string> pendingMigrations)
        {
            if (appliedMigrations.Count == 0)
            {
                throw new InvalidOperationException(NoMigrationsAppliedMessage);
            }

            if (pendingMigrations.Count > 0)
            {
                throw new InvalidOperationException(
                    $"The database is missing EF Core migrations: {string.Join(", ", pendingMigrations)}. Apply deploy/migrate.sql before starting the application. Automatic migrations are disabled.");
            }
        }
    }
}
