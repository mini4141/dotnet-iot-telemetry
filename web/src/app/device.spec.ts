import { slide } from './device';
import { shade } from './platform';

describe('slide', () => {
  it('keeps two minutes, in order and without repeats', () => {
    const start = 1_000_000;
    const points = [
      { ts: start, value: 1 },
      { ts: start + 60_000, value: 2 },
    ];

    const next = slide(points, [
      { ts: start + 121_000, value: 4 },
      { ts: start + 60_000, value: 2 },
    ]);

    expect(next.map((p) => p.value)).toEqual([2, 4]);
  });
});

describe('shade', () => {
  it('gets darker towards the limit', () => {
    expect([10, 45, 70, 80, 95].map((v) => shade(v, 100))).toEqual([0, 1, 2, 3, 4]);
  });
});
