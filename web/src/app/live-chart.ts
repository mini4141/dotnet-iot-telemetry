import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, input, signal } from '@angular/core';

export interface Point {
  ts: number;
  value: number;
}

const W = 720;
const H = 260;
const PAD = { left: 48, right: 12, top: 18, bottom: 26 };

/** One measured value over time against its limit. */
@Component({
  selector: 'app-live-chart',
  imports: [DatePipe, DecimalPipe],
  template: `
    <figure class="chart">
      <svg
        [attr.viewBox]="'0 0 ' + W + ' ' + H"
        role="img"
        [attr.aria-label]="name() + ' over the last two minutes, limit ' + limit() + ' ' + unit()"
        (pointermove)="hover($event)"
        (pointerleave)="cursor.set(null)"
      >
        @for (tick of scale().ticks; track tick) {
          <line class="grid" [attr.x1]="PAD.left" [attr.x2]="W - PAD.right" [attr.y1]="y(tick)" [attr.y2]="y(tick)" />
          <text class="axis" text-anchor="end" [attr.x]="PAD.left - 8" [attr.y]="y(tick) + 4">{{ tick | number: '1.0-1' }}</text>
        }
        @for (tick of times(); track tick) {
          <text class="axis" text-anchor="middle" [attr.x]="x(tick)" [attr.y]="H - 6">{{ tick | date: 'HH:mm:ss' }}</text>
        }
        <line class="limit" [attr.x1]="PAD.left" [attr.x2]="W - PAD.right" [attr.y1]="y(limit())" [attr.y2]="y(limit())" />
        <text class="limit-label" [attr.x]="PAD.left + 6" [attr.y]="y(limit()) - 6">Limit {{ limit() | number }} {{ unit() }}</text>
        <path class="line" [attr.d]="path()" />
        @if (near(); as p) {
          <line class="cursor" [attr.x1]="x(p.ts)" [attr.x2]="x(p.ts)" [attr.y1]="PAD.top" [attr.y2]="H - PAD.bottom" />
          <circle class="dot" r="5" [attr.cx]="x(p.ts)" [attr.cy]="y(p.value)" />
        }
      </svg>
      <figcaption>
        @if (near(); as p) {
          {{ p.ts | date: 'HH:mm:ss' }}: <strong>{{ p.value | number: '1.1-2' }} {{ unit() }}</strong>
        } @else {
          {{ name() }} in {{ unit() }}
        }
      </figcaption>
    </figure>
  `,
})
export class LiveChart {
  readonly points = input.required<Point[]>();
  readonly limit = input.required<number>();
  readonly unit = input('');
  readonly name = input('');
  readonly cursor = signal<number | null>(null);
  protected readonly W = W;
  protected readonly H = H;
  protected readonly PAD = PAD;

  readonly scale = computed(() => {
    const values = [...this.points().map((p) => p.value), this.limit()];
    const low = Math.min(...values);
    const high = Math.max(...values);
    const room = (high - low || 1) * 0.12;
    const [min, max] = [low - room, high + room];
    const raw = (max - min) / 4;
    const unit = 10 ** Math.floor(Math.log10(raw));
    const step = unit * ([1, 2, 5, 10].find((n) => n * unit >= raw) ?? 10);
    const ticks: number[] = [];
    for (let t = Math.ceil(min / step) * step; t <= max; t += step) ticks.push(+t.toFixed(6));
    return { min, max, ticks };
  });
  private readonly range = computed(() => {
    const points = this.points();
    const end = points.at(-1)?.ts ?? 0;
    return { start: Math.min(points[0]?.ts ?? 0, end - 1000), end };
  });
  readonly times = computed(() => {
    const { start, end } = this.range();
    const ticks: number[] = [];
    for (let t = Math.ceil(start / 30_000) * 30_000; t < end; t += 30_000) {
      if (this.x(t) > PAD.left + 20 && this.x(t) < W - 34) ticks.push(t);
    }
    return ticks;
  });
  readonly path = computed(() =>
    this.points()
      .map((p, i) => `${i ? 'L' : 'M'}${this.x(p.ts).toFixed(1)} ${this.y(p.value).toFixed(1)}`)
      .join(''),
  );
  readonly near = computed(() => {
    const at = this.cursor();
    if (at === null || !this.points().length) return null;
    return this.points().reduce((best, p) => (Math.abs(this.x(p.ts) - at) < Math.abs(this.x(best.ts) - at) ? p : best));
  });

  x(ts: number): number {
    const { start, end } = this.range();
    return PAD.left + ((ts - start) / (end - start)) * (W - PAD.left - PAD.right);
  }

  y(value: number): number {
    const { min, max } = this.scale();
    return H - PAD.bottom - ((value - min) / (max - min)) * (H - PAD.top - PAD.bottom);
  }

  hover(event: PointerEvent): void {
    const box = (event.currentTarget as SVGElement).getBoundingClientRect();
    this.cursor.set(((event.clientX - box.left) / box.width) * W);
  }
}
