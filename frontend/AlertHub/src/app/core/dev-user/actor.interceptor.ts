import { HttpInterceptorFn } from '@angular/common/http';
import { readActor } from './actor';

export const actorInterceptor: HttpInterceptorFn = (request, next) =>
  next(
    request.clone({
      setHeaders: { 'X-AlertHub-Actor': readActor() },
    })
  );
