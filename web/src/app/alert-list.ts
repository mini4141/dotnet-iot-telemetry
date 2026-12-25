import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { type Alert, Platform } from './platform';

@Component({
  selector: 'app-alert-list',
  imports: [DatePipe, DecimalPipe, RouterLink],
  template: `
    <ul class="alert-list">
      @for (alert of alerts(); track alert.id) {
        <li [class.acked]="alert.ackedAt" [attr.data-device]="alert.deviceId">
          <div>
            <a [routerLink]="['/devices', alert.deviceId]">{{ alert.deviceId }}</a>
            <p>
              {{ alert.metric }} <strong>{{ alert.value | number: '1.1-1' }} {{ alert.unit }}</strong>, limit
              {{ alert.limit | number }}
            </p>
            <p class="quiet">
              Raised {{ alert.raisedAt | date: 'HH:mm:ss' }}
              @if (alert.ackedAt) {
                , acknowledged {{ alert.ackedAt | date: 'HH:mm:ss' }}
              }
            </p>
          </div>
          @if (!alert.ackedAt) {
            <button (click)="platform.acknowledge(alert).subscribe()">Acknowledge</button>
          }
        </li>
      } @empty {
        <li class="empty">{{ emptyText() }}</li>
      }
    </ul>
  `,
})
export class AlertList {
  readonly platform = inject(Platform);
  readonly alerts = input.required<Alert[]>();
  readonly emptyText = input('No open alerts. Every machine is below its limit.');
}
