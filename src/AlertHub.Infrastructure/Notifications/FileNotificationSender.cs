using AlertHub.Core.Abstractions;
using AlertHub.Core.Configuration;
using AlertHub.Core.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AlertHub.Infrastructure.Notifications;

public sealed class FileNotificationSender(
    IOptions<AlertHubOptions> options,
    IClock clock,
    ILogger<FileNotificationSender> logger
) : INotificationSender
{
    public string Channel => "console";

    public async Task<NotificationSendResult> SendAsync(
        ActionableNotification notification,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            var directory = options.Value.Notifications.FilePath
                ?? Path.Combine(options.Value.ArtifactsPath, "notifications");
            Directory.CreateDirectory(directory);

            var payload = AdaptiveCardBuilder.Build(notification);
            var fileName =
                $"{clock.UtcNow:yyyyMMddTHHmmssZ}-{notification.IncidentId}-{notification.Kind.ToString().ToLowerInvariant()}.json";
            var path = Path.GetFullPath(Path.Combine(directory, fileName));

            await File.WriteAllTextAsync(path, payload, cancellationToken);

            logger.LogInformation(
                "Notification {Kind} for {Incident} written to {Path}",
                notification.Kind,
                notification.IncidentId,
                path
            );

            return new NotificationSendResult(true, ProviderResponse: path);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not write the notification for {Incident}", notification.IncidentId);
            return new NotificationSendResult(false, exception.Message);
        }
    }
}

public sealed class LoggingNotificationSender(ILogger<LoggingNotificationSender> logger) : INotificationSender
{
    public string Channel => "console";

    public Task<NotificationSendResult> SendAsync(
        ActionableNotification notification,
        CancellationToken cancellationToken = default
    )
    {
        logger.LogInformation(
            "Notification card for {Incident}:{NewLine}{Payload}",
            notification.IncidentId,
            System.Environment.NewLine,
            AdaptiveCardBuilder.Build(notification)
        );

        return Task.FromResult(new NotificationSendResult(true));
    }
}
