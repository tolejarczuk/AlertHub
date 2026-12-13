import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { ServicesService } from '../api/generated/api/services.service';
import { ServiceDto } from '../api/generated/model/serviceDto';

@Injectable({ providedIn: 'root' })
export class CatalogueService {
  private readonly api = inject(ServicesService);

  list(): Observable<ServiceDto[]> {
    return this.api.apiV1ServicesGet();
  }
}
