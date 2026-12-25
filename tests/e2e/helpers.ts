import { execFileSync } from 'node:child_process';
import type { Page } from '@playwright/test';

/** Runs a command of simulator/control.py inside the cluster. */
export function simulator(...args: string[]): { published: number; connected: number; rejected: string[] } {
  const command = ['-n', process.env.NS ?? 'iot', 'exec', 'deploy/simulator', '--', 'python', 'control.py', ...args];
  return JSON.parse(execFileSync('kubectl', command, { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] }));
}

export async function signIn(page: Page) {
  await page.goto('/login');
  await page.getByLabel('Password').fill(process.env.OPERATOR_PASSWORD ?? '');
  await page.getByRole('button', { name: 'Sign in' }).click();
  await page.getByRole('link', { name: 'Devices', exact: true }).waitFor();
}
