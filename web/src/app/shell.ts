import { HttpClient } from '@angular/common/http';
import { Component, inject } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { Platform } from './platform';

@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  providers: [Platform],
  template: `
    <header class="bar">
      <a class="brand" routerLink="/">Andon</a>
      <nav aria-label="Main">
        <a routerLink="/" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: true }" ariaCurrentWhenActive="page">Overview</a>
        <a routerLink="/devices" routerLinkActive="active" ariaCurrentWhenActive="page">Devices</a>
        <a routerLink="/alerts" routerLinkActive="active" ariaCurrentWhenActive="page">
          Alerts
          @if (platform.openAlerts().length; as open) {
            <span class="count">{{ open }}</span>
          }
        </a>
      </nav>
      <span class="link-state" [class.off]="!platform.connected()">{{ platform.connected() ? 'Live' : 'Reconnecting' }}</span>
      <button class="plain" (click)="signOut()">Sign out</button>
    </header>
    <main class="page"><router-outlet /></main>
  `,
})
export class Shell {
  readonly platform = inject(Platform);
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  signOut(): void {
    this.http.delete('/api/session').subscribe(() => this.router.navigateByUrl('/login'));
  }
}
