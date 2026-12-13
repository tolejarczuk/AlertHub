import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { IncidentsService } from '../api/generated/api/incidents.service';
import { AckResponseDto } from '../api/generated/model/ackResponseDto';
import { FeedbackResponseDto } from '../api/generated/model/feedbackResponseDto';
import { IncidentDetailDto } from '../api/generated/model/incidentDetailDto';
import { IncidentSummaryDto } from '../api/generated/model/incidentSummaryDto';
import { ResolveResponseDto } from '../api/generated/model/resolveResponseDto';

export interface IncidentFilters {
  state?: string;
  priority?: string;
  service?: string;
  environment?: string;
  limit?: number;
}

@Injectable({ providedIn: 'root' })
export class IncidentApiService {
  private readonly api = inject(IncidentsService);

  list(filters: IncidentFilters = {}): Observable<IncidentSummaryDto[]> {
    return this.api.apiV1IncidentsGet(
      filters.state,
      filters.priority,
      filters.service,
      filters.environment,
      filters.limit ?? 100
    );
  }

  get(id: string): Observable<IncidentDetailDto> {
    return this.api.apiV1IncidentsIdGet(id);
  }

  acknowledge(id: string, note?: string): Observable<AckResponseDto> {
    return this.api.apiV1IncidentsIdAckPost(id, { note });
  }

  resolve(id: string, reason?: string): Observable<ResolveResponseDto> {
    return this.api.apiV1IncidentsIdResolvePost(id, { reason });
  }

  feedback(id: string, verdict: string, reason?: string): Observable<FeedbackResponseDto> {
    return this.api.apiV1IncidentsIdFeedbackPost(id, { verdict, reason });
  }
}
