import { provideHttpClient, withInterceptors } from '@angular/common/http';
import type { ApplicationConfig } from '@angular/core';
import { provideRouter, withComponentInputBinding } from '@angular/router';
import { sessionExpired, signedIn } from './session';

export const appConfig: ApplicationConfig = {
  providers: [
    provideHttpClient(withInterceptors([sessionExpired])),
    provideRouter(
      [
        { path: 'login', title: 'Sign in | Andon', loadComponent: () => import('./login').then((m) => m.Login) },
        {
          path: '',
          canActivate: [signedIn],
          loadComponent: () => import('./shell').then((m) => m.Shell),
          children: [
            {
              path: '',
              pathMatch: 'full',
              title: 'Overview | Andon',
              loadComponent: () => import('./overview').then((m) => m.Overview),
            },
            { path: 'devices', title: 'Devices | Andon', loadComponent: () => import('./devices').then((m) => m.Devices) },
            { path: 'devices/:id', title: 'Device | Andon', loadComponent: () => import('./device').then((m) => m.DevicePage) },
            { path: 'alerts', title: 'Alerts | Andon', loadComponent: () => import('./alerts').then((m) => m.Alerts) },
          ],
        },
        { path: '**', redirectTo: '' },
      ],
      withComponentInputBinding(),
    ),
  ],
};
