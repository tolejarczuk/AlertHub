import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { AuditService } from '../api/generated/api/audit.service';
import { AuditEntryDto } from '../api/generated/model/auditEntryDto';

@Injectable({ providedIn: 'root' })
export class AuditApiService {
  private readonly api = inject(AuditService);

  list(limit = 100): Observable<AuditEntryDto[]> {
    return this.api.apiV1AuditGet(limit);
  }
}
