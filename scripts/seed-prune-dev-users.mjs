#!/usr/bin/env node
/**
 * Deactivate Development memberships outside the demo keep-list. Requires --confirm.
 * Startup does not run this.
 *
 *   npm run seed:prune-dev-users -- --confirm
 */
import { runSeedCommand } from './lib/run-seed-command.mjs';

process.exit(runSeedCommand('prune-dev-users'));
