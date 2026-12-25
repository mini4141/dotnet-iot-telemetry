import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, input } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { filter, map, scan, startWith, switchMap, timer } from 'rxjs';
import { AlertList } from './alert-list';
import { LiveChart, type Point } from './live-chart';
import { Platform } from './platform';

const WINDOW_MS = 120_000;

/** Adds points to a chart window: sorted by time, without repeats, and nothing older than two minutes. */
export function slide(points: Point[], added: Point[]): Point[] {
  const byTime = new Map([...points, ...added].map((p) => [p.ts, p]));
  const sorted = [...byTime.values()].sort((a, b) => a.ts - b.ts);
  const newest = sorted.at(-1)?.ts ?? 0;
  return sorted.filter((p) => p.ts > newest - WINDOW_MS);
}

@Component({
  selector: 'app-device',
  imports: [AlertList, DatePipe, DecimalPipe, LiveChart, RouterLink],
  template: `
    @if (device(); as device) {
      <header class="device-head">
        <div>
          <a class="quiet" routerLink="/devices">All devices</a>
          <h1>{{ device.id }}</h1>
          <p class="quiet">{{ device.site }}, {{ device.type }}, {{ device.enabled ? 'enabled' : 'disabled' }}</p>
        </div>
        <p class="reading" [class.alarm]="alerts().length">
          <span data-testid="value">{{ value() === undefined ? '...' : (value() | number: '1.1-1') }}</span> {{ device.unit }}
          <small>{{ device.metric }}, limit {{ device.limit | number }} {{ device.unit }}</small>
        </p>
        <button (click)="platform.setEnabled(device, !device.enabled).subscribe()">{{ device.enabled ? 'Disable' : 'Enable' }}</button>
      </header>
      <div class="board-layout">
        <section class="panel">
          <h2>Last two minutes</h2>
          <app-live-chart [points]="points()" [limit]="device.limit" [unit]="device.unit" [name]="device.metric" />
          <h2>By hour</h2>
          <table>
            <thead><tr><th>Hour</th><th class="num">Lowest</th><th class="num">Average</th><th class="num">Highest</th><th class="num">Readings</th></tr></thead>
            <tbody>
              @for (row of hourly(); track row.hour) {
                <tr>
                  <td>{{ row.hour | date: 'd MMM HH:mm' }}</td>
                  <td class="num">{{ row.min | number: '1.1-1' }}</td>
                  <td class="num">{{ row.avg | number: '1.1-1' }}</td>
                  <td class="num">{{ row.max | number: '1.1-1' }}</td>
                  <td class="num">{{ row.count | number }}</td>
                </tr>
              }
            </tbody>
          </table>
        </section>
        <section class="panel">
          <h2>Open alert</h2>
          <app-alert-list [alerts]="alerts()" emptyText="This machine is below its limit." />
        </section>
      </div>
    } @else if (platform.devices().length) {
      <p class="panel empty">There is no device {{ id() }}. <a routerLink="/devices">See all devices</a></p>
    }
  `,
})
export class DevicePage {
  readonly platform = inject(Platform);
  readonly id = input.required<string>();
  readonly device = computed(() => this.platform.devices().find((d) => d.id === this.id()));
  readonly value = computed(() => this.platform.latest().get(this.id())?.value);
  readonly alerts = computed(() => this.platform.openAlerts().filter((a) => a.deviceId === this.id()));

  /** Stored readings first, then live values on top. */
  readonly points = toSignal(
    toObservable(this.id).pipe(
      switchMap((id) =>
        this.platform.readings(id).pipe(
          map((stored) => stored.map((r) => ({ ts: Date.parse(r.ts), value: r.value }))),
          switchMap((stored) =>
            this.platform.values$.pipe(
              map((values) => values.filter((v) => v.id === id).map((v) => ({ ts: Date.parse(v.ts), value: v.value }))),
              filter((added) => added.length > 0),
              scan(slide, slide([], stored)),
              startWith(slide([], stored)),
            ),
          ),
        ),
      ),
    ),
    { initialValue: [] },
  );
  readonly hourly = toSignal(
    toObservable(this.id).pipe(switchMap((id) => timer(0, 10_000).pipe(switchMap(() => this.platform.hourly(id))))),
    { initialValue: [] },
  );
}
