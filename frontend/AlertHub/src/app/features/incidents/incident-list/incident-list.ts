import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IncidentSummaryDto } from '../../../core/api/generated/model/incidentSummaryDto';
import { ServiceDto } from '../../../core/api/generated/model/serviceDto';
import { CatalogueService } from '../../../core/catalogue/catalogue.service';
import { describeHttpError } from '../../../core/http-error';
import { canAck, firstSeenText, footerFor, runbookLabel, sectionLabel } from '../../../core/incident-format';
import { IncidentApiService } from '../../../core/incidents/incident-api.service';

@Component({
  selector: 'app-incident-list',
  imports: [RouterLink],
  templateUrl: './incident-list.html',
  styleUrl: './incident-list.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class IncidentList {
  private readonly api = inject(IncidentApiService);
  private readonly catalogue = inject(CatalogueService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly incidents = signal<IncidentSummaryDto[]>([]);
  protected readonly services = signal<ServiceDto[]>([]);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly message = signal<string | null>(null);
  protected readonly messageError = signal(false);
  protected readonly state = signal('open,notified,acknowledged,reopened');
  protected readonly priority = signal('');
  protected readonly service = signal('');
  protected readonly environment = signal('');

  protected readonly sectionLabel = sectionLabel;
  protected readonly footerFor = footerFor;
  protected readonly firstSeenText = firstSeenText;
  protected readonly runbookLabel = runbookLabel;
  protected readonly canAck = canAck;

  protected readonly groups = computed(() =>
    ['P1', 'P2', 'P3', 'P4']
      .map((priority) => ({
        priority,
        incidents: this.incidents().filter((incident) => incident.priority === priority),
      }))
      .filter((group) => group.incidents.length > 0)
  );

  constructor() {
    this.loadServices();
    this.load();

    const timer = setInterval(() => this.load(false), 15000);
    this.destroyRef.onDestroy(() => clearInterval(timer));
  }

  protected refresh(): void {
    this.load();
  }

  protected onStateChange(event: Event): void {
    this.state.set(this.value(event));
    this.load();
  }

  protected onPriorityChange(event: Event): void {
    this.priority.set(this.value(event));
    this.load();
  }

  protected onServiceChange(event: Event): void {
    this.service.set(this.value(event));
    this.load();
  }

  protected onEnvironmentChange(event: Event): void {
    this.environment.set(this.value(event));
    this.load();
  }

  protected acknowledge(incident: IncidentSummaryDto): void {
    if (!incident.id || !canAck(incident.state)) {
      return;
    }

    this.api.acknowledge(incident.id).subscribe({
      next: () => {
        this.setMessage(`${incident.id} acknowledged.`, false);
        this.load(false);
      },
      error: (error) => this.setMessage(describeHttpError(error, 'Could not acknowledge the incident.'), true),
    });
  }

  private value(event: Event): string {
    return (event.target as HTMLSelectElement).value;
  }

  private load(showSpinner = true): void {
    if (showSpinner) {
      this.loading.set(true);
    }

    this.api
      .list({
        state: this.state() || undefined,
        priority: this.priority() || undefined,
        service: this.service() || undefined,
        environment: this.environment() || undefined,
        limit: 100,
      })
      .subscribe({
        next: (incidents) => {
          this.incidents.set(incidents);
          this.error.set(null);
          this.loading.set(false);
        },
        error: (error) => {
          this.error.set(describeHttpError(error, 'Could not load incidents.'));
          this.loading.set(false);
        },
      });
  }

  private loadServices(): void {
    this.catalogue.list().subscribe({
      next: (services) => this.services.set(services),
      error: () => {
        // The filter is optional; a catalogue failure must not block the list.
      },
    });
  }

  private setMessage(text: string, error: boolean): void {
    this.message.set(text);
    this.messageError.set(error);
  }
}
