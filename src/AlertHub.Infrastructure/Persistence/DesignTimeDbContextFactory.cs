using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AlertHub.Infrastructure.Persistence;

public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AlertHubDbContext>
{
    public AlertHubDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AlertHubDbContext>()
            .UseNpgsql("Host=localhost;Port=5432;Database=alert_hub;Username=alert_hub;Password=alert_hub_dev")
            .UseSnakeCaseNamingConvention()
            .Options;

        return new AlertHubDbContext(options);
    }
}
