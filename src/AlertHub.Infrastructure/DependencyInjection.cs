using AlertHub.Core.Abstractions;
using AlertHub.Core.Configuration;
using AlertHub.Core.Incidents;
using AlertHub.Core.Notifications;
using AlertHub.Infrastructure.Configuration;
using AlertHub.Infrastructure.Ingest;
using AlertHub.Infrastructure.Notifications;
using AlertHub.Infrastructure.Persistence;
using AlertHub.Infrastructure.Processing;
using AlertHub.Infrastructure.Time;
using AlertHub.Infrastructure.Zabbix;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AlertHub.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddAlertHubInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        var options = configuration.GetSection(AlertHubOptions.SectionName).Get<AlertHubOptions>()
            ?? new AlertHubOptions();

        services.Configure<AlertHubOptions>(configuration.GetSection(AlertHubOptions.SectionName));
        services.AddSingleton(options);
        services.AddSingleton<IClock, SystemClock>();

        var loaded = YamlConfigurationLoader.Load(options.ConfigPath);
        services.AddSingleton(loaded);
        services.AddSingleton(loaded.Services);
        services.AddSingleton(loaded.Rules);
        services.AddSingleton(loaded.Probes);
        services.AddSingleton(new PriorityEngine(loaded.Rules));
        services.AddSingleton<IncidentProcessor>();

        var connectionString = configuration.GetConnectionString("Postgres")
            ?? throw new ConfigurationException("ConnectionStrings:Postgres is required.");

        services.AddDbContext<AlertHubDbContext>(builder =>
            builder.UseNpgsql(connectionString).UseSnakeCaseNamingConvention()
        );

        services.AddScoped<IncidentRepository>();
        services.AddScoped<SourceEventRepository>();
        services.AddScoped<OutboxRepository>();
        services.AddScoped<NotificationRepository>();
        services.AddScoped<InteractionRepository>();
        services.AddScoped<AuditRepository>();
        services.AddScoped<PolicyVersionRepository>();
        services.AddScoped<ZabbixIngestService>();
        services.AddScoped<ProbeIngestService>();
        services.AddScoped<SourceEventProcessor>();
        services.AddSingleton<HmacValidator>();

        AddNotifications(services, options);
        AddZabbix(services, options);

        return services;
    }

    private static void AddNotifications(IServiceCollection services, AlertHubOptions options)
    {
        switch (options.Notifications.Mode.Trim().ToLowerInvariant())
        {
            case "teams":
                if (string.IsNullOrWhiteSpace(options.Notifications.TeamsWebhookUrl))
                {
                    throw new ConfigurationException(
                        "AlertHub:Notifications:TeamsWebhookUrl is required when Mode=Teams."
                    );
                }

                services.AddHttpClient<TeamsWorkflowNotificationSender>(client =>
                    client.Timeout = TimeSpan.FromSeconds(15)
                );
                services.AddScoped<INotificationSender>(provider =>
                    provider.GetRequiredService<TeamsWorkflowNotificationSender>()
                );
                break;

            case "console":
                services.AddScoped<INotificationSender, LoggingNotificationSender>();
                break;

            case "file":
                services.AddScoped<INotificationSender, FileNotificationSender>();
                break;

            default:
                throw new ConfigurationException(
                    $"Unknown notification mode '{options.Notifications.Mode}'; expected teams, file or console."
                );
        }
    }

    private static void AddZabbix(IServiceCollection services, AlertHubOptions options)
    {
        var zabbix = options.Zabbix;
        if (!zabbix.Enabled)
        {
            return;
        }

        if (
            !Uri.TryCreate(zabbix.Url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        )
        {
            throw new ConfigurationException(
                "AlertHub:Zabbix:Url must be an absolute http(s) URL when Zabbix polling is enabled."
            );
        }

        if (string.IsNullOrWhiteSpace(zabbix.Token))
        {
            throw new ConfigurationException("AlertHub:Zabbix:Token is required when Zabbix polling is enabled.");
        }

        if (zabbix.PollIntervalSeconds < 10)
        {
            throw new ConfigurationException("AlertHub:Zabbix:PollIntervalSeconds must be at least 10 seconds.");
        }

        if (zabbix.MaxEventsPerPoll < 1)
        {
            throw new ConfigurationException("AlertHub:Zabbix:MaxEventsPerPoll must be at least 1.");
        }

        services.AddHttpClient<ZabbixApiClient>(client =>
        {
            client.BaseAddress = new Uri($"{uri.ToString().TrimEnd('/')}/");
            client.Timeout = TimeSpan.FromSeconds(Math.Max(5, zabbix.TimeoutSeconds));
        });
    }
}
