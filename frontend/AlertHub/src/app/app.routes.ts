import { Routes } from '@angular/router';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'incidents' },
  {
    path: 'incidents',
    loadComponent: () =>
      import('./features/incidents/incident-list/incident-list').then((module) => module.IncidentList),
  },
  {
    path: 'incidents/:id',
    loadComponent: () =>
      import('./features/incidents/incident-detail/incident-detail').then((module) => module.IncidentDetail),
  },
  {
    path: 'audit',
    loadComponent: () => import('./features/audit/audit-list').then((module) => module.AuditList),
  },
  { path: '**', redirectTo: 'incidents' },
];
