// Takes the proof screenshots: node capture.ts <output folder> <overview|grafana>
import { chromium, type Page } from '@playwright/test';
import { signIn, simulator } from './helpers.ts';

const [out, what] = process.argv.slice(2);
const cloud = process.env.TARGET === 'cloud';
const browser = await chromium.launch();
const open = (width: number, height: number) =>
  browser.newPage({ viewport: { width, height }, deviceScaleFactor: 1.5, baseURL: process.env.BASE_URL, timezoneId: 'UTC' });
const shot = (page: Page, name: string, fullPage = false) => page.screenshot({ path: `${out}/${name}.png`, fullPage });

if (what === 'grafana') {
  const page = await open(1440, 1000);
  await page.goto(`${process.env.GRAFANA_URL}/login`);
  await page.getByTestId('data-testid Username input field').fill('admin');
  await page.getByTestId('data-testid Password input field').fill(process.env.GRAFANA_PASSWORD ?? '');
  await page.getByTestId('data-testid Login button').click();
  await page.waitForURL((url) => !url.pathname.startsWith('/login'));
  await page.goto(`${process.env.GRAFANA_URL}/d/telemetry?from=${process.env.FROM ?? 'now-3m'}&to=now&kiosk&refresh=`);
  await page.waitForTimeout(6_000);
  await shot(page, cloud ? '02-cloud-lag' : '03-grafana-lag');
} else {
  const page = await open(1360, 900);
  await signIn(page);
  simulator('rate', '500');
  simulator('spike', 'gdansk-pump-007', '3');
  await page.goto('/devices/hamburg-pump-003');
  await page.waitForTimeout(25_000);
  simulator('spike', 'hamburg-pump-003', '15');
  await page.waitForTimeout(9_000);
  await shot(page, cloud ? '03-cloud-device' : '02-device-chart');
  await page.goto('/');
  await page.waitForTimeout(4_000);
  await shot(page, cloud ? '01-cloud-overview' : '01-overview');
  if (!cloud) {
    const phone = await open(390, 844);
    await phone.context().addCookies(await page.context().cookies());
    await phone.goto('/');
    await phone.waitForTimeout(4_000);
    await shot(phone, '04-mobile');
    await phone.goto('/devices');
    await phone.waitForTimeout(3_000);
    await shot(phone, '05-mobile-devices');
  }
  await page.waitForTimeout(8_000);
  await page.goto('/alerts');
  for (const button of await page.getByRole('button', { name: 'Acknowledge' }).all()) await button.click({ timeout: 3_000 }).catch(() => {});
  simulator('rate', '100');
}
await browser.close();
