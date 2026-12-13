import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { readActor, writeActor } from './core/dev-user/actor';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  templateUrl: './app.html',
  styleUrl: './app.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class App {
  protected readonly actor = signal(readActor());

  protected onActorInput(event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    writeActor(value);
    this.actor.set(value);
  }
}
