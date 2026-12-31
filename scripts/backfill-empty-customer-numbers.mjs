#!/usr/bin/env node
/**
 * One-off backfill for customers.customer_number = ''.
 * Default is dry-run (no writes). Pass --apply to persist K-###### values.
 * Startup does not run this. Does not start the HTTP API.
 *
 *   node scripts/backfill-empty-customer-numbers.mjs
 *   node scripts/backfill-empty-customer-numbers.mjs --apply
 */
import { spawnSync } from 'node:child_process';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const apply = process.argv.includes('--apply');
const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const args = [
  'run',
  '--project',
  'backend/KasseAPI_Final.csproj',
  '--no-launch-profile',
  '--',
  '--backfill-customer-numbers',
];
if (apply)
  args.push('--apply');

const result = spawnSync('dotnet', args, {
  cwd: root,
  stdio: 'inherit',
  env: { ...process.env, ASPNETCORE_ENVIRONMENT: process.env.ASPNETCORE_ENVIRONMENT || 'Development' },
});
process.exit(result.status ?? 1);
