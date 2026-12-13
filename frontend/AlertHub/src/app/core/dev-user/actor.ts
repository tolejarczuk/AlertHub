const ACTOR_STORAGE_KEY = 'alerthub.actor';

export function readActor(): string {
  return localStorage.getItem(ACTOR_STORAGE_KEY)?.trim() || 'dev';
}

export function writeActor(actor: string): void {
  localStorage.setItem(ACTOR_STORAGE_KEY, actor);
}
