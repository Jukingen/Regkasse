#!/usr/bin/env node
/**
 * Reset documented demo passwords. Requires --confirm.
 * Targets: admin@admin.com, demo@demo.com, manager1, cashier1, chef1, cashier-gastro, cashier-doctor.
 *
 *   npm run seed:reset-demo-passwords -- --confirm
 */
import { runSeedCommand } from './lib/run-seed-command.mjs';

process.exit(runSeedCommand('reset-demo-passwords'));
