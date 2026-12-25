import { expect, test } from '@playwright/test';
import { signIn, simulator } from './helpers';

test.beforeEach(({ page }) => signIn(page));

test('a live value changes without a reload', async ({ page }) => {
  await page.goto('/devices/hamburg-pump-003');
  const value = page.getByTestId('value');
  await expect(value).toHaveText(/^\d/);
  const first = await value.textContent();
  await expect(value).not.toHaveText(first ?? '');
});

test('a spike raises an alert within five seconds and is acknowledged', async ({ page }) => {
  const device = 'rotterdam-pump-003';
  const alert = page.locator(`[data-device="${device}"]`);
  await expect(page.getByText('Live', { exact: true })).toBeVisible();
  await expect(alert).toHaveCount(0);

  simulator('rate', '500'); // every device reports once a second
  const before = Date.now();
  simulator('spike', device, '2');
  await expect(alert).toBeVisible({ timeout: 5_000 });
  test.info().annotations.push({ type: 'alert visible after', description: `${Date.now() - before} ms` });
  console.log(`alert visible ${Date.now() - before} ms after the spike was requested`);

  await page.waitForTimeout(4_000); // the machine is back to normal
  await alert.getByRole('button', { name: 'Acknowledge' }).click();
  await expect(alert).toHaveCount(0);
  await page.goto('/alerts');
  await expect(page.locator(`[data-device="${device}"].acked`).first()).toBeVisible();
  simulator('rate', '100');
});

test('the broker rejects a disabled device until it is enabled again', async ({ page }) => {
  const device = 'bilbao-motor-006';
  await page.goto('/devices');
  await page.getByLabel('Search').fill(device);
  const row = page.getByRole('row').filter({ hasText: device });
  await row.getByRole('button', { name: 'Disable' }).click();
  await expect.poll(() => simulator('stats').rejected, { timeout: 30_000 }).toContain(device);
  await row.getByRole('button', { name: 'Enable' }).click();
  await expect.poll(() => simulator('stats').rejected, { timeout: 30_000 }).not.toContain(device);
});

test('500 devices fit a phone', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  for (const path of ['/', '/devices', '/devices/hamburg-pump-003', '/alerts']) {
    await page.goto(path);
    await page.waitForTimeout(1_000);
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    expect(overflow, path).toBe(0);
  }
  await page.goto('/devices');
  await expect(page.locator('table.devices tbody tr')).toHaveCount(500);
});
