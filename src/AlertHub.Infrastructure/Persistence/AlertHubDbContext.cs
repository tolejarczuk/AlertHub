using AlertHub.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace AlertHub.Infrastructure.Persistence;

public sealed class AlertHubDbContext(DbContextOptions<AlertHubDbContext> options) : DbContext(options)
{
    public DbSet<SourceEventEntity> SourceEvents => Set<SourceEventEntity>();

    public DbSet<IncidentEntity> Incidents => Set<IncidentEntity>();

    public DbSet<OutboxEntity> Outbox => Set<OutboxEntity>();

    public DbSet<NotificationEntity> Notifications => Set<NotificationEntity>();

    public DbSet<AuditLogEntity> AuditLog => Set<AuditLogEntity>();

    public DbSet<PolicyVersionEntity> PolicyVersions => Set<PolicyVersionEntity>();

    public DbSet<AcknowledgementEntity> Acknowledgements => Set<AcknowledgementEntity>();

    public DbSet<FeedbackEntity> Feedback => Set<FeedbackEntity>();

    public DbSet<ProbeEntity> Probes => Set<ProbeEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasSequence<int>("incident_number_seq").StartsAt(1000).IncrementsBy(1);

        modelBuilder.Entity<IncidentEntity>(builder =>
        {
            builder.ToTable("incident");
            builder.HasKey(incident => incident.Id);
            builder.Property(incident => incident.Number).HasDefaultValueSql("nextval('incident_number_seq')");
            builder.HasIndex(incident => incident.Number).IsUnique();
            builder.HasIndex(incident => incident.Fingerprint);
            builder.HasIndex(incident => new { incident.State, incident.Priority });
            builder.HasIndex(incident => new { incident.ServiceKey, incident.FirstSeen });
            builder.Property(incident => incident.SourceEventIds).HasColumnType("uuid[]");
        });

        modelBuilder.Entity<SourceEventEntity>(builder =>
        {
            builder.ToTable("source_event");
            builder.HasKey(sourceEvent => sourceEvent.EventId);
            builder.HasIndex(sourceEvent => new { sourceEvent.Source, sourceEvent.SourceEventId }).IsUnique();
            builder.HasIndex(sourceEvent => sourceEvent.ReceivedAt);
        });

        modelBuilder.Entity<OutboxEntity>(builder =>
        {
            builder.HasKey(message => message.Id);
            builder.HasIndex(message => new { message.Status, message.NextAttemptAt });
        });

        modelBuilder.Entity<NotificationEntity>(builder =>
        {
            builder.ToTable("notification");
            builder.HasKey(notification => notification.Id);
            builder.HasIndex(notification => notification.IdempotencyKey).IsUnique();
            builder.HasIndex(notification => new { notification.IncidentId, notification.CreatedAt });
        });

        modelBuilder.Entity<AuditLogEntity>(builder =>
        {
            builder.ToTable("audit_log");
            builder.HasKey(entry => entry.Id);
            builder.HasIndex(entry => new { entry.ObjectType, entry.ObjectId });
            builder.HasIndex(entry => entry.CreatedAt);
        });

        modelBuilder.Entity<PolicyVersionEntity>(builder =>
        {
            builder.ToTable("policy_version");
            builder.HasKey(version => version.VersionHash);
        });

        modelBuilder.Entity<AcknowledgementEntity>(builder =>
        {
            builder.ToTable("acknowledgement");
            builder.HasKey(entry => entry.Id);
            builder.HasIndex(entry => entry.IncidentId);
        });

        modelBuilder.Entity<FeedbackEntity>(builder =>
        {
            builder.ToTable("feedback");
            builder.HasKey(entry => entry.Id);
            builder.HasIndex(entry => new { entry.Verdict, entry.CreatedAt });
        });

        modelBuilder.Entity<ProbeEntity>(builder =>
        {
            builder.ToTable("probe");
            builder.HasKey(probe => probe.ProbeId);
            builder.HasIndex(probe => probe.LastSuccessAt);
        });
    }
}
