// 20 operators use the dashboard API while the devices publish at full rate.
import { check, sleep } from 'k6';
import http from 'k6/http';

export const options = {
  scenarios: { operators: { executor: 'constant-vus', vus: 20, duration: __ENV.DURATION || '30s' } },
  thresholds: { http_req_failed: ['rate<0.01'], http_req_duration: ['p(95)<500'], checks: ['rate>0.99'] },
};

const base = __ENV.BASE_URL;
const DEVICES = ['hamburg-pump-003', 'gdansk-motor-006', 'trieste-furnace-001'];

export function setup() {
  const login = http.post(`${base}/api/session`, JSON.stringify({ user: 'operator', password: __ENV.OPERATOR_PASSWORD }), {
    headers: { 'Content-Type': 'application/json' },
  });
  check(login, { 'signed in': (r) => r.status === 204 });
  return { session: login.cookies.session[0].value };
}

export default function ({ session }) {
  const params = { cookies: { session } };
  const device = DEVICES[__ITER % DEVICES.length];
  const answers = http.batch([
    ['GET', `${base}/api/devices`, null, params],
    ['GET', `${base}/api/alerts`, null, params],
    ['GET', `${base}/api/readings?deviceId=${device}&limit=300`, null, params],
    ['GET', `${base}/api/readings/hourly?deviceId=${device}`, null, params],
  ]);
  check(answers[0], { '500 devices': (r) => r.json().length >= 500 });
  check(answers[2], { 'has readings': (r) => r.json().length > 0 });
  sleep(1); // an open page asks again every one to two seconds
}
