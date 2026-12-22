using Eventora_Project.Data;
using Microsoft.Extensions.Configuration;

namespace Eventora.Tests.Authorization;

public class DatabaseReadinessTests
{
    [Fact]
    public void GetRequiredConnectionString_WhenMissing_ThrowsClearError()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>())
            .Build();

        var ex = Assert.Throws<InvalidOperationException>(() => DatabaseReadiness.GetRequiredConnectionString(configuration));

        Assert.Equal(DatabaseReadiness.MissingConnectionStringMessage, ex.Message);
    }

    [Fact]
    public void GetRequiredConnectionString_WhenConfigured_ReturnsValue()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Server=(localdb)\\MSSQLLocalDB;Database=EventoraDB;Trusted_Connection=True;"
            })
            .Build();

        var value = DatabaseReadiness.GetRequiredConnectionString(configuration);

        Assert.Contains("EventoraDB", value);
    }

    [Fact]
    public void ValidateMigrationState_WhenNoMigrationsApplied_ThrowsActionableError()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            DatabaseReadiness.ValidateMigrationState(Array.Empty<string>(), Array.Empty<string>()));

        Assert.Equal(DatabaseReadiness.NoMigrationsAppliedMessage, ex.Message);
    }

    [Fact]
    public void ValidateMigrationState_WhenPendingMigrationsExist_ThrowsActionableError()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            DatabaseReadiness.ValidateMigrationState(
                new[] { "20261117221149_InitialCreate" },
                new[] { "20261220160837_RestrictCategoryEventDeletes" }));

        Assert.Contains("20261220160837_RestrictCategoryEventDeletes", ex.Message);
        Assert.Contains("deploy/migrate.sql", ex.Message);
        Assert.Contains("Automatic migrations are disabled", ex.Message);
    }

    [Fact]
    public void ValidateMigrationState_WhenAppliedAndNoPending_DoesNotThrow()
    {
        DatabaseReadiness.ValidateMigrationState(
            new[] { "20261117221149_InitialCreate", "20261220160837_RestrictCategoryEventDeletes" },
            Array.Empty<string>());
    }
}
