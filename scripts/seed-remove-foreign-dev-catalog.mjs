#!/usr/bin/env node
/**
 * Remove seed-authored non-gastronomy catalog rows on slug dev. Requires --confirm.
 * Startup does not run this.
 *
 *   npm run seed:remove-foreign-dev-catalog -- --confirm
 */
import { runSeedCommand } from './lib/run-seed-command.mjs';

process.exit(runSeedCommand('remove-foreign-dev-catalog'));
