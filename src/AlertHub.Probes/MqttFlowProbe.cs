using System.Collections.Concurrent;
using System.Globalization;
using AlertHub.Core.Abstractions;
using AlertHub.Core.Model;
using AlertHub.Core.Probes;
using MQTTnet;
using MQTTnet.Client;

namespace AlertHub.Probes;

public sealed class MqttFlowProbe(IClock clock) : IProbe, IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, Session> _sessions = new(StringComparer.OrdinalIgnoreCase);

    public string Type => "mqtt-flow";

    public async Task<ProbeResult> RunAsync(ProbeDefinition definition, CancellationToken cancellationToken)
    {
        var session = _sessions.GetOrAdd(definition.Id, _ => new Session());
        var now = clock.UtcNow;
        var target = ProbeSettings.Get(definition, "target") ?? "";

        await session.Gate.WaitAsync(cancellationToken);
        try
        {
            var broker = ProbeSettings.Get(definition, "broker")
                ?? throw new InvalidOperationException("broker is not configured");
            var topic = ProbeSettings.Get(definition, "topic")
                ?? throw new InvalidOperationException("topic is not configured");

            if (string.IsNullOrWhiteSpace(target))
            {
                target = new Uri(broker).Host;
            }

            if (
                session.Client is null
                || !session.Client.IsConnected
                || !string.Equals(session.Broker, broker, StringComparison.Ordinal)
                || !string.Equals(session.Topic, topic, StringComparison.Ordinal)
            )
            {
                await ConnectAsync(session, definition, broker, topic, cancellationToken);
            }

            var connectedAt = session.ConnectedAt ?? now;
            var reference = session.LastMessageAt ?? connectedAt;
            var age = now - reference;
            if (age < TimeSpan.Zero)
            {
                age = TimeSpan.Zero;
            }

            Prune(session, now);
            var rate = session.RecentMessages.Count;
            var maxSilence = TimeSpan.FromSeconds(
                Math.Max(1, ProbeSettings.GetThresholdInt(definition, "max_silence_seconds", 180))
            );
            var minRate = Math.Max(0, ProbeSettings.GetThresholdInt(definition, "min_messages_per_minute", 0));

            var metrics = new Dictionary<string, string>
            {
                ["last_message_age_seconds"] = ((int)age.TotalSeconds).ToString(CultureInfo.InvariantCulture),
                ["messages_per_minute"] = rate.ToString(CultureInfo.InvariantCulture),
                ["topic"] = topic,
                ["broker"] = broker,
            };
            var details = new Dictionary<string, string>(metrics);
            if (session.LastMessageAt is not null)
            {
                details["last_message_at"] = session.LastMessageAt.Value.ToString("O", CultureInfo.InvariantCulture);
            }

            if (age > maxSilence)
            {
                return ProbeResultFactory.Fail(
                    definition,
                    target,
                    now,
                    $"No MQTT messages for {FormatAge(age)} (threshold {FormatAge(maxSilence)}).",
                    metrics,
                    details
                );
            }

            if (now - connectedAt > TimeSpan.FromSeconds(60) && rate < minRate)
            {
                return ProbeResultFactory.Fail(
                    definition,
                    target,
                    now,
                    $"MQTT rate {rate}/min is below the {minRate}/min threshold.",
                    metrics,
                    details
                );
            }

            return ProbeResultFactory.Ok(
                definition,
                target,
                now,
                $"MQTT flow healthy: {rate}/min, last message {FormatAge(age)} ago.",
                metrics,
                details
            );
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return ProbeResultFactory.Error(
                definition,
                target,
                now,
                $"MQTT probe cannot run: {exception.Message}",
                new Dictionary<string, string>(),
                new Dictionary<string, string> { ["exception"] = exception.GetType().Name }
            );
        }
        finally
        {
            session.Gate.Release();
        }
    }

    public ValueTask DisposeAsync()
    {
        foreach (var session in _sessions.Values)
        {
            session.Client?.Dispose();
            session.Gate.Dispose();
        }

        return ValueTask.CompletedTask;
    }

    private async Task ConnectAsync(
        Session session,
        ProbeDefinition definition,
        string broker,
        string topic,
        CancellationToken cancellationToken
    )
    {
        if (session.Client is not null)
        {
            try
            {
                session.Client.Dispose();
            }
            catch
            {
                // A broken client is replaced below.
            }

            session.Client = null;
        }

        var uri = new Uri(broker);
        var port = uri.IsDefaultPort
            ? uri.Scheme.Equals("mqtts", StringComparison.OrdinalIgnoreCase)
                ? 8883
                : 1883
            : uri.Port;

        var options = new MqttClientOptionsBuilder()
            .WithTcpServer(uri.Host, port)
            .WithClientId($"alerthub-{definition.Id}-{Guid.NewGuid():N}")
            .WithCleanSession();

        if (uri.Scheme.Equals("mqtts", StringComparison.OrdinalIgnoreCase))
        {
            options.WithTlsOptions(tls => tls.UseTls());
        }

        var username = ProbeSettings.Secret(definition, "username_ref") ?? ProbeSettings.Secret(definition, "username");
        var password = ProbeSettings.Secret(definition, "password_ref") ?? ProbeSettings.Secret(definition, "password");

        if (!string.IsNullOrWhiteSpace(username))
        {
            options.WithCredentials(username, password ?? "");
        }

        var client = new MqttFactory().CreateMqttClient();
        client.ApplicationMessageReceivedAsync += _ =>
        {
            var at = clock.UtcNow;
            session.LastMessageAt = at;
            session.RecentMessages.Enqueue(at);
            return Task.CompletedTask;
        };
        client.DisconnectedAsync += _ =>
        {
            session.ConnectedAt = null;
            return Task.CompletedTask;
        };

        await client.ConnectAsync(options.Build(), cancellationToken);
        await client.SubscribeAsync(
            new MqttClientSubscribeOptionsBuilder().WithTopicFilter(topic).Build(),
            cancellationToken
        );

        session.Client = client;
        session.Broker = broker;
        session.Topic = topic;
        session.ConnectedAt = clock.UtcNow;
        session.LastMessageAt = null;

        while (session.RecentMessages.TryDequeue(out _))
        {
            // A fresh connection starts with an empty one-minute window.
        }
    }

    private static void Prune(Session session, DateTimeOffset now)
    {
        var cutoff = now - TimeSpan.FromMinutes(1);
        while (session.RecentMessages.TryPeek(out var at) && at < cutoff)
        {
            session.RecentMessages.TryDequeue(out _);
        }
    }

    private static string FormatAge(TimeSpan age) =>
        age.TotalSeconds < 60 ? $"{(int)age.TotalSeconds} s"
        : age.TotalMinutes < 60 ? $"{(int)age.TotalMinutes} min"
        : $"{(int)age.TotalHours} h";

    private sealed class Session
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);

        public IMqttClient? Client { get; set; }

        public string? Broker { get; set; }

        public string? Topic { get; set; }

        public DateTimeOffset? ConnectedAt { get; set; }

        public DateTimeOffset? LastMessageAt { get; set; }

        public ConcurrentQueue<DateTimeOffset> RecentMessages { get; } = new();
    }
}
