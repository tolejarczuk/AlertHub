export function sectionLabel(priority: string): string {
  switch (priority) {
    case 'P1':
      return 'P1 - critical';
    case 'P2':
      return 'P2 - high';
    case 'P3':
      return 'P3 - medium';
    case 'P4':
      return 'P4 - informational';
    default:
      return priority;
  }
}

export function footerFor(priority: string | null | undefined): string {
  switch (priority) {
    case 'P3':
      return 'Console only in the PoC - the daily digest is a follow-up; no page.';
    case 'P4':
      return 'Console only in the PoC - the weekly digest is a follow-up; do not page.';
    default:
      return 'Best effort outside office hours (no on-call rota).';
  }
}

export function canAck(state: string | null | undefined): boolean {
  return state === 'open' || state === 'notified' || state === 'reopened';
}

export function canResolve(state: string | null | undefined): boolean {
  return state !== 'resolved' && state !== 'closed';
}

export function firstSeenText(firstSeen: string | null | undefined): string {
  if (!firstSeen) {
    return 'unknown';
  }

  const first = new Date(firstSeen);
  if (Number.isNaN(first.getTime())) {
    return firstSeen;
  }

  const age = Math.max(0, Date.now() - first.getTime());
  return `${first.toISOString().slice(11, 16)} UTC (${formatAge(age)})`;
}

export function formatAge(milliseconds: number): string {
  const seconds = Math.floor(milliseconds / 1000);
  if (seconds < 60) {
    return 'less than a minute';
  }

  const minutes = Math.floor(seconds / 60);
  if (minutes < 60) {
    return `${minutes} min`;
  }

  const hours = Math.floor(minutes / 60);
  if (hours < 24) {
    return `${hours} h ${minutes % 60} min`;
  }

  return `${Math.floor(hours / 24)} d ${hours % 24} h`;
}

export function runbookLabel(url: string | null | undefined): string {
  if (!url) {
    return 'not configured';
  }

  const trimmed = url.replace(/\/+$/, '');
  const last = trimmed.split('/').pop();
  return last && last.length > 0 ? last : url;
}
