using System.Net.Http.Json;
using System.Text;
using AlertHub.Core.Configuration;
using AlertHub.Core.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AlertHub.Infrastructure.Notifications;

public sealed class TeamsWorkflowNotificationSender(
    HttpClient httpClient,
    IOptions<AlertHubOptions> options,
    ILogger<TeamsWorkflowNotificationSender> logger
) : INotificationSender
{
    public string Channel => "teams";

    public async Task<NotificationSendResult> SendAsync(
        ActionableNotification notification,
        CancellationToken cancellationToken = default
    )
    {
        var webhookUrl = options.Value.Notifications.TeamsWebhookUrl;
        if (string.IsNullOrWhiteSpace(webhookUrl))
        {
            return new NotificationSendResult(false, "Teams webhook URL is not configured.");
        }

        try
        {
            var payload = AdaptiveCardBuilder.Build(notification);
            using var content = new StringContent(payload, Encoding.UTF8, "application/json");
            using var response = await httpClient.PostAsync(webhookUrl, content, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Teams returned {StatusCode} for incident {Incident}",
                    (int)response.StatusCode,
                    notification.IncidentId
                );
                return new NotificationSendResult(false, $"Teams returned {(int)response.StatusCode}.", Truncate(body));
            }

            return new NotificationSendResult(true, ProviderResponse: Truncate(body));
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            logger.LogError(exception, "Teams notification failed for incident {Incident}", notification.IncidentId);
            return new NotificationSendResult(false, exception.Message);
        }
    }

    private static string Truncate(string value) => value.Length <= 2000 ? value : value[..2000];
}
