using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Duet.Server.Data;

/// <summary>Фабрика для dotnet ef: строка подключения берётся из env/user-secrets, в репо секретов нет.</summary>
public sealed class DuetDbContextFactory : IDesignTimeDbContextFactory<DuetDbContext>
{
    public DuetDbContext CreateDbContext(string[] args)
    {
        var config = new ConfigurationBuilder()
            .AddEnvironmentVariables()
            .AddUserSecrets<DuetDbContextFactory>()
            .Build();
        var connectionString = config["DUET_DB_CONNECTION"]
            ?? config.GetConnectionString("Duet")
            ?? "Host=localhost;Port=5432;Database=duet_dev;Username=postgres";

        var options = new DbContextOptionsBuilder<DuetDbContext>()
            .UseNpgsql(connectionString, o => o.MigrationsAssembly(typeof(DuetDbContext).Assembly.FullName))
            .UseSnakeCaseNamingConvention()
            .Options;

        return new DuetDbContext(options);
    }
}
