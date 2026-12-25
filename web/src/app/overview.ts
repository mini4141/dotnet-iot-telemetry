import { DecimalPipe } from '@angular/common';
import { Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AlertList } from './alert-list';
import { type Device, Platform, shade } from './platform';

@Component({
  selector: 'app-overview',
  imports: [AlertList, DecimalPipe, RouterLink],
  template: `
    <h1 class="visually-hidden">Overview</h1>
    <dl class="figures">
      <div><dt>Machines reporting</dt><dd>{{ reporting() | number }}<small> of {{ platform.devices().length | number }}</small></dd></div>
      <div><dt>Readings stored</dt><dd data-testid="stored">{{ platform.stats()?.rolledUp ?? 0 | number }}</dd></div>
      <div><dt>Waiting to be stored</dt><dd>{{ platform.stats()?.lag ?? 0 | number }}</dd></div>
      <div [class.alarm]="platform.openAlerts().length"><dt>Open alerts</dt><dd>{{ platform.openAlerts().length }}</dd></div>
    </dl>

    <div class="board-layout">
      <section class="board" aria-label="Sites">
        @for (site of sites(); track site.name) {
          <article class="site">
            <header>
              <h2>{{ site.name }}</h2>
              <p>
                @if (site.alarms) {
                  <strong class="alarm-text">{{ site.alarms }} in alarm</strong>
                } @else {
                  All below limit
                }
              </p>
            </header>
            <div class="lamps">
              @for (lamp of site.lamps; track lamp.device.id) {
                <a
                  class="lamp"
                  [routerLink]="['/devices', lamp.device.id]"
                  [attr.data-shade]="lamp.shade"
                  [class.alarm]="lamp.alarm"
                  [class.off]="!lamp.device.enabled"
                  [title]="lamp.label"
                  [attr.aria-label]="lamp.label"
                ></a>
              }
            </div>
          </article>
        } @empty {
          <p class="panel empty">Waiting for the first devices to register.</p>
        }
        <p class="legend" aria-hidden="true">
          Share of the limit
          <span class="lamp" data-shade="0"></span>under 40%
          <span class="lamp" data-shade="1"></span>40
          <span class="lamp" data-shade="2"></span>60
          <span class="lamp" data-shade="3"></span>75
          <span class="lamp" data-shade="4"></span>90
          <span class="lamp alarm"></span>open alert
          <span class="lamp off"></span>disabled
        </p>
      </section>
      <section class="panel">
        <h2>Open alerts</h2>
        <app-alert-list [alerts]="platform.openAlerts()" />
      </section>
    </div>
  `,
})
export class Overview {
  readonly platform = inject(Platform);
  readonly reporting = computed(() => {
    const oldest = Date.now() - 20_000;
    return [...this.platform.latest().values()].filter((v) => Date.parse(v.ts) > oldest).length;
  });
  readonly sites = computed(() => {
    const bySite = Map.groupBy(this.platform.devices(), (d) => d.site);
    return [...bySite].map(([name, devices]) => ({
      name,
      alarms: devices.filter((d) => this.platform.alarmed().has(d.id)).length,
      lamps: devices.map((device) => this.lamp(device)),
    }));
  });

  private lamp(device: Device) {
    const value = this.platform.latest().get(device.id)?.value;
    const alarm = this.platform.alarmed().has(device.id);
    const state = device.enabled ? (value === undefined ? 'no reading yet' : `${value} ${device.unit}`) : 'disabled';
    return {
      device,
      alarm,
      shade: value === undefined ? null : shade(value, device.limit),
      label: `${device.id}, ${state}${alarm ? ', open alert' : ''}`,
    };
  }
}
