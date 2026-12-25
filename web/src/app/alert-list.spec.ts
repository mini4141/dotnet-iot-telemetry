import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { AlertList } from './alert-list';
import { type Alert, Platform } from './platform';

const alert: Alert = {
  id: 7,
  deviceId: 'hamburg-pump-004',
  site: 'hamburg',
  metric: 'Temperature',
  unit: '°C',
  value: 96.2,
  limit: 85,
  raisedAt: '2026-12-25T10:00:00Z',
  ackedAt: null,
};

describe('AlertList', () => {
  function render(alerts: Alert[]) {
    const acknowledge = vi.fn(() => of(undefined));
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: Platform, useValue: { acknowledge, openAlerts: signal(alerts) } }],
    });
    const fixture = TestBed.createComponent(AlertList);
    fixture.componentRef.setInput('alerts', alerts);
    fixture.detectChanges();
    return { element: fixture.nativeElement as HTMLElement, acknowledge };
  }

  it('shows value and limit, and acknowledges', () => {
    const { element, acknowledge } = render([alert]);
    expect(element.textContent).toContain('96.2 °C');
    element.querySelector('button')?.click();
    expect(acknowledge).toHaveBeenCalledWith(alert);
  });

  it('says so when nothing is open', () => {
    expect(render([]).element.textContent).toContain('Every machine is below its limit');
  });
});
