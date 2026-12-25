import { defineConfig, devices } from '@playwright/test';

export default defineConfig({
  testDir: '.',
  workers: 1,
  timeout: 60_000,
  expect: { timeout: 15_000 },
  reporter: [['list'], ['junit', { outputFile: process.env.REPORT ?? 'test-results/e2e.xml' }]],
  use: { ...devices['Desktop Chrome'], baseURL: process.env.BASE_URL, trace: 'retain-on-failure' },
});
