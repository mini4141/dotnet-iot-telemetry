import { HttpClient } from '@angular/common/http';
import { computed, DestroyRef, Injectable, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { catchError, EMPTY, exhaustMap, merge, Subject, switchMap, tap, timer } from 'rxjs';

export interface Device {
  id: string;
  site: string;
  type: string;
  enabled: boolean;
  metric: string;
  unit: string;
  limit: number;
}
export interface LiveValue {
  id: string;
  value: number;
  ts: string;
}
export interface Alert {
  id: number;
  deviceId: string;
  site: string;
  metric: string;
  unit: string;
  value: number;
  limit: number;
  raisedAt: string;
  ackedAt: string | null;
}
export interface Stats {
  devices: number;
  openAlerts: number;
  rolledUp: number;
  lag: number;
}
export interface Reading {
  seq: number;
  ts: string;
  value: number;
}
export interface HourlyRollup {
  hour: string;
  min: number;
  max: number;
  avg: number;
  count: number;
}
export interface DeviceCredentials {
  id: string;
  password: string;
}

/** The state that all pages share. It is loaded over REST and kept current by SignalR. */
@Injectable()
export class Platform {
  private readonly http = inject(HttpClient);
  private readonly reloadAlerts = new Subject<void>();

  readonly devices = signal<Device[]>([]);
  readonly latest = signal<ReadonlyMap<string, LiveValue>>(new Map());
  readonly alerts = signal<Alert[]>([]);
  readonly stats = signal<Stats | null>(null);
  readonly connected = signal(false);
  readonly openAlerts = computed(() => this.alerts().filter((a) => !a.ackedAt));
  readonly alarmed = computed(() => new Set(this.openAlerts().map((a) => a.deviceId)));
  /** Batches of values as they arrive, for charts. */
  readonly values$ = new Subject<LiveValue[]>();

  constructor() {
    const destroyed = inject(DestroyRef);
    const hub = new HubConnectionBuilder()
      .withUrl('/hubs/live')
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Error)
      .build();
    hub.on('Values', (values: LiveValue[]) => this.values$.next(values));
    hub.on('Alert', () => this.reloadAlerts.next());
    hub.onreconnecting(() => this.connected.set(false));
    hub.onreconnected(() => this.connected.set(true));
    hub.start().then(
      () => this.connected.set(true),
      () => this.connected.set(false),
    );
    destroyed.onDestroy(() => hub.stop());

    this.values$.pipe(takeUntilDestroyed()).subscribe((values) =>
      this.latest.update((known) => {
        const next = new Map(known);
        for (const value of values) next.set(value.id, value);
        return next;
      }),
    );
    // The timer repairs the list if a push was missed while the connection was down.
    merge(this.reloadAlerts, timer(0, 15_000))
      .pipe(
        switchMap(() => this.http.get<Alert[]>('/api/alerts').pipe(catchError(() => EMPTY))),
        takeUntilDestroyed(),
      )
      .subscribe((alerts) => this.alerts.set(alerts));
    timer(0, 2_000)
      .pipe(
        exhaustMap(() => this.http.get<Stats>('/api/stats').pipe(catchError(() => EMPTY))),
        takeUntilDestroyed(),
      )
      .subscribe((stats) => {
        if (stats.devices !== this.devices().length) this.loadDevices();
        this.stats.set(stats);
      });
  }

  loadDevices(): void {
    this.http.get<Device[]>('/api/devices').subscribe((devices) => this.devices.set(devices));
  }

  setEnabled(device: Device, enabled: boolean) {
    return this.http.patch<void>(`/api/devices/${device.id}`, { enabled }).pipe(
      tap(() => {
        this.devices.update((all) => all.map((d) => (d.id === device.id ? { ...d, enabled } : d)));
      }),
    );
  }

  addDevice(device: { id: string; site: string; type: string }) {
    return this.http.post<DeviceCredentials>('/api/devices', device).pipe(tap(() => this.loadDevices()));
  }

  acknowledge(alert: Alert) {
    return this.http.post<void>(`/api/alerts/${alert.id}/ack`, null).pipe(tap(() => this.reloadAlerts.next()));
  }

  readings(deviceId: string) {
    return this.http.get<Reading[]>('/api/readings', { params: { deviceId, limit: 300 } });
  }

  hourly(deviceId: string) {
    return this.http.get<HourlyRollup[]>('/api/readings/hourly', { params: { deviceId } });
  }
}

/** Shades of a lamp: 0 is far below the limit, 4 is close to it. */
export function shade(value: number, limit: number): number {
  const share = value / limit;
  return share < 0.4 ? 0 : share < 0.6 ? 1 : share < 0.75 ? 2 : share < 0.9 ? 3 : 4;
}
