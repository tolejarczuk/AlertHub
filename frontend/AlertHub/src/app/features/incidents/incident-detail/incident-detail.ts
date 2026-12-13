import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { IncidentDetailDto } from '../../../core/api/generated/model/incidentDetailDto';
import { describeHttpError } from '../../../core/http-error';
import { canAck, canResolve, firstSeenText, footerFor, runbookLabel } from '../../../core/incident-format';
import { IncidentApiService } from '../../../core/incidents/incident-api.service';

@Component({
  selector: 'app-incident-detail',
  imports: [DatePipe, RouterLink],
  templateUrl: './incident-detail.html',
  styleUrl: './incident-detail.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class IncidentDetail {
  private readonly api = inject(IncidentApiService);
  private readonly route = inject(ActivatedRoute);

  protected readonly id = this.route.snapshot.paramMap.get('id') ?? '';
  protected readonly incident = signal<IncidentDetailDto | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly message = signal<string | null>(null);
  protected readonly messageError = signal(false);
  protected readonly ackNote = signal('');
  protected readonly feedbackVerdict = signal('actionable');
  protected readonly feedbackReason = signal('');
  protected readonly resolveReason = signal('');

  protected readonly canAck = canAck;
  protected readonly canResolve = canResolve;
  protected readonly firstSeenText = firstSeenText;
  protected readonly footerFor = footerFor;
  protected readonly runbookLabel = runbookLabel;

  constructor() {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.api.get(this.id).subscribe({
      next: (incident) => {
        this.incident.set(incident);
        this.error.set(null);
        this.loading.set(false);
      },
      error: (error) => {
        this.error.set(describeHttpError(error, 'Could not load the incident.'));
        this.loading.set(false);
      },
    });
  }

  protected acknowledge(): void {
    this.api.acknowledge(this.id, this.ackNote().trim() || undefined).subscribe({
      next: () => {
        this.ackNote.set('');
        this.setMessage('Incident acknowledged.', false);
        this.load();
      },
      error: (error) => this.setMessage(describeHttpError(error, 'Could not acknowledge the incident.'), true),
    });
  }

  protected submitFeedback(): void {
    this.api.feedback(this.id, this.feedbackVerdict(), this.feedbackReason().trim() || undefined).subscribe({
      next: () => {
        this.feedbackReason.set('');
        this.setMessage('Feedback recorded.', false);
        this.load();
      },
      error: (error) => this.setMessage(describeHttpError(error, 'Could not record the feedback.'), true),
    });
  }

  protected resolve(): void {
    this.api.resolve(this.id, this.resolveReason().trim() || undefined).subscribe({
      next: () => {
        this.resolveReason.set('');
        this.setMessage('Incident resolved.', false);
        this.load();
      },
      error: (error) => this.setMessage(describeHttpError(error, 'Could not resolve the incident.'), true),
    });
  }

  protected onAckNote(event: Event): void {
    this.ackNote.set((event.target as HTMLInputElement).value);
  }

  protected onFeedbackVerdict(event: Event): void {
    this.feedbackVerdict.set((event.target as HTMLSelectElement).value);
  }

  protected onFeedbackReason(event: Event): void {
    this.feedbackReason.set((event.target as HTMLInputElement).value);
  }

  protected onResolveReason(event: Event): void {
    this.resolveReason.set((event.target as HTMLInputElement).value);
  }

  private setMessage(text: string, error: boolean): void {
    this.message.set(text);
    this.messageError.set(error);
  }
}
