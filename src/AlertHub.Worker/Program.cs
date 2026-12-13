using AlertHub.Core.Abstractions;
using AlertHub.Infrastructure;
using AlertHub.Infrastructure.Configuration;
using AlertHub.Infrastructure.Persistence;
using AlertHub.Worker;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddAlertHubInfrastructure(builder.Configuration);
builder.Services.AddHostedService<OutboxWorker>();
builder.Services.AddHostedService<CloseIncidentsWorker>();
builder.Services.AddHostedService<ProbeStalenessWorker>();
builder.Services.AddHostedService<ZabbixPollerWorker>();

var host = builder.Build();

using (var scope = host.Services.CreateScope())
{
    var configuration = scope.ServiceProvider.GetRequiredService<LoadedConfiguration>();
    var clock = scope.ServiceProvider.GetRequiredService<IClock>();
    var versions = scope.ServiceProvider.GetRequiredService<PolicyVersionRepository>();
    await versions.EnsureActiveAsync(configuration.PolicyVersion, clock.UtcNow);
}

await host.RunAsync();
