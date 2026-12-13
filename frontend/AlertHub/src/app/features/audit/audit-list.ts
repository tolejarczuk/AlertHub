import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { AuditEntryDto } from '../../core/api/generated/model/auditEntryDto';
import { AuditApiService } from '../../core/audit/audit-api.service';
import { describeHttpError } from '../../core/http-error';

@Component({
  selector: 'app-audit-list',
  imports: [DatePipe],
  templateUrl: './audit-list.html',
  styleUrl: './audit-list.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AuditList {
  private readonly api = inject(AuditApiService);

  protected readonly entries = signal<AuditEntryDto[]>([]);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);

  constructor() {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.api.list(100).subscribe({
      next: (entries) => {
        this.entries.set(entries);
        this.error.set(null);
        this.loading.set(false);
      },
      error: (error) => {
        this.error.set(describeHttpError(error, 'Could not load the audit log.'));
        this.loading.set(false);
      },
    });
  }
}
