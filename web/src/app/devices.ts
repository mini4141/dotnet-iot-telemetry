import { DecimalPipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { debounceTime, startWith } from 'rxjs';
import { type DeviceCredentials, Platform } from './platform';

@Component({
  selector: 'app-devices',
  imports: [DecimalPipe, ReactiveFormsModule, RouterLink],
  template: `
    <h1>Devices</h1>
    <div class="toolbar" [formGroup]="filter">
      <label>Search <input type="search" formControlName="text" placeholder="hamburg-pump" /></label>
      <label>
        Site
        <select formControlName="site">
          <option value="">All sites</option>
          @for (site of sites(); track site) {
            <option>{{ site }}</option>
          }
        </select>
      </label>
      <p class="quiet" aria-live="polite">{{ shown().length }} of {{ platform.devices().length }}</p>
      <button (click)="adding.set(!adding())" [attr.aria-expanded]="adding()">Add device</button>
    </div>

    @if (adding()) {
      <form class="panel add-form" [formGroup]="form" (ngSubmit)="add()">
        <label>Id <input formControlName="id" placeholder="hamburg-pump-900" /></label>
        <label>Site <input formControlName="site" placeholder="hamburg" /></label>
        <label>
          Type
          <select formControlName="type">
            @for (type of types; track type) {
              <option>{{ type }}</option>
            }
          </select>
        </label>
        <button class="primary" [disabled]="form.invalid">Register device</button>
        @if (error()) {
          <p class="form-error" role="alert">{{ error() }}</p>
        }
        @if (created(); as device) {
          <p class="credentials" role="status">
            {{ device.id }} is registered. Its MQTT password is <code>{{ device.password }}</code>
          </p>
        }
      </form>
    }

    <table class="devices">
      <thead>
        <tr><th>Device</th><th>Site</th><th>Measures</th><th class="num">Now</th><th class="num">Limit</th><th>Access</th></tr>
      </thead>
      <tbody>
        @for (device of shown(); track device.id) {
          <tr [class.alarm]="platform.alarmed().has(device.id)" [class.off]="!device.enabled">
            <td><a [routerLink]="['/devices', device.id]">{{ device.id }}</a></td>
            <td data-label="Site">{{ device.site }}</td>
            <td data-label="Measures">{{ device.metric }}</td>
            <td data-label="Now" class="num">
              @if (platform.latest().get(device.id); as live) {
                {{ live.value | number: '1.1-1' }} {{ device.unit }}
              } @else {
                no reading
              }
            </td>
            <td data-label="Limit" class="num">{{ device.limit | number }} {{ device.unit }}</td>
            <td><button class="small" (click)="platform.setEnabled(device, !device.enabled).subscribe()">
              {{ device.enabled ? 'Disable' : 'Enable' }}</button></td>
          </tr>
        } @empty {
          <tr><td colspan="6" class="empty">No device matches. Clear the search or choose another site.</td></tr>
        }
      </tbody>
    </table>
  `,
})
export class Devices {
  readonly platform = inject(Platform);
  readonly types = ['compressor', 'furnace', 'motor', 'pump'];
  readonly adding = signal(false);
  readonly created = signal<DeviceCredentials | null>(null);
  readonly error = signal('');

  readonly filter = new FormGroup({
    text: new FormControl('', { nonNullable: true }),
    site: new FormControl('', { nonNullable: true }),
  });
  private readonly criteria = toSignal(this.filter.valueChanges.pipe(debounceTime(150), startWith(this.filter.value)), {
    requireSync: true,
  });
  readonly sites = computed(() => [...new Set(this.platform.devices().map((d) => d.site))]);
  readonly shown = computed(() => {
    const { text = '', site = '' } = this.criteria();
    return this.platform.devices().filter((d) => (!site || d.site === site) && d.id.includes(text.trim().toLowerCase()));
  });

  readonly form = new FormGroup({
    id: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.pattern(/^[a-z0-9][a-z0-9-]+$/)] }),
    site: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.pattern(/^[a-z0-9][a-z0-9-]+$/)],
    }),
    type: new FormControl('pump', { nonNullable: true }),
  });

  add(): void {
    this.error.set('');
    this.platform.addDevice(this.form.getRawValue()).subscribe({
      next: (device) => this.created.set(device),
      error: (e: HttpErrorResponse) => this.error.set(e.error?.detail ?? 'The device was not registered. Try again.'),
    });
  }
}
