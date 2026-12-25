import { Component, computed, inject } from '@angular/core';
import { AlertList } from './alert-list';
import { Platform } from './platform';

@Component({
  selector: 'app-alerts',
  imports: [AlertList],
  template: `
    <h1>Alerts</h1>
    <div class="columns">
      <section class="panel">
        <h2>Open</h2>
        <app-alert-list [alerts]="platform.openAlerts()" />
      </section>
      <section class="panel">
        <h2>Acknowledged</h2>
        <app-alert-list [alerts]="acknowledged()" emptyText="Nothing acknowledged yet." />
      </section>
    </div>
  `,
})
export class Alerts {
  readonly platform = inject(Platform);
  readonly acknowledged = computed(() => this.platform.alerts().filter((a) => a.ackedAt));
}
