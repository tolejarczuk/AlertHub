using AlertHub.Core.Probes;
using AlertHub.Infrastructure;
using AlertHub.Probes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddAlertHubInfrastructure(builder.Configuration);
builder.Services.AddSingleton<IProbe, MqttFlowProbe>();
builder.Services.AddHttpClient<ProbeResultSender>(client => client.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddHostedService<ProbeScheduler>();

var host = builder.Build();
await host.RunAsync();
