#!/usr/bin/env node
/**
 * Waits until every CI check on a pull request has finished, and exits 0 only if all of them passed.
 *
 * Why this exists: `gh pr merge --auto` only waits for REQUIRED status checks. `main` has no required
 * checks (no branch protection / ruleset), so auto-merge completes immediately. Dependabot PR #298 was
 * merged that way with POS lockfile sync, POS tests and the schema job all failing. This script makes
 * the workflow itself wait for the checks that actually ran, independent of branch protection.
 *
 * Rules:
 *  - Checks from the excluded workflow (this workflow, default "Dependabot auto-merge") are ignored,
 *    otherwise the job would wait for itself.
 *  - Any `fail` or `cancel` bucket fails the gate immediately.
 *  - Any `pending` check keeps waiting.
 *  - "No checks yet" is not success. The gate waits a grace period for checks to register, then fails
 *    closed.
 *  - After everything looks green, the result must be stable for `--settle-polls` consecutive polls, so
 *    a workflow that registers a little late cannot be missed.
 *  - `skipping` counts as passed (path-filtered or conditional jobs).
 *
 * Usage:
 *   node scripts/ci/wait-for-pr-checks.mjs <pr-url-or-number> [--exclude-workflow "Dependabot auto-merge"]
 *        [--poll-seconds 30] [--initial-wait-seconds 60] [--settle-polls 2]
 *        [--no-checks-grace-minutes 10] [--max-wait-minutes 55]
 * Requires the GitHub CLI (`gh`) and GH_TOKEN / GITHUB_TOKEN in the environment.
 */
import { spawnSync } from 'node:child_process';
import { pathToFileURL } from 'node:url';

const FAIL_BUCKETS = new Set(['fail', 'cancel']);

/**
 * @param {Array<{name?: string, workflow?: string, bucket?: string}>} checks
 * @param {{ excludeWorkflows?: string[] }} [opts]
 * @returns {{ state: 'none'|'fail'|'pending'|'pass', failing: string[], pending: string[], total: number }}
 */
export function evaluateChecks(checks, opts = {}) {
  const exclude = new Set(opts.excludeWorkflows ?? []);
  const relevant = (checks ?? []).filter((c) => !exclude.has(c.workflow ?? ''));
  const label = (c) => `${c.workflow ?? '?'} / ${c.name ?? '?'}`;
  const failing = relevant.filter((c) => FAIL_BUCKETS.has(c.bucket ?? '')).map(label);
  const pending = relevant.filter((c) => (c.bucket ?? 'pending') === 'pending').map(label);
  if (relevant.length === 0) return { state: 'none', failing, pending, total: 0 };
  if (failing.length > 0) return { state: 'fail', failing, pending, total: relevant.length };
  if (pending.length > 0) return { state: 'pending', failing, pending, total: relevant.length };
  return { state: 'pass', failing, pending, total: relevant.length };
}

/**
 * Polling loop with injectable I/O so it can be tested without GitHub or real sleeping.
 * @returns {Promise<{ ok: boolean, reason: string, failing?: string[] }>}
 */
export async function waitForChecks({ fetchChecks, sleep, now = () => Date.now(), log = () => {}, options }) {
  const o = {
    excludeWorkflows: ['Dependabot auto-merge'],
    pollSeconds: 30,
    initialWaitSeconds: 60,
    settlePolls: 2,
    noChecksGraceMinutes: 10,
    maxWaitMinutes: 55,
    ...options,
  };
  const started = now();
  const deadline = started + o.maxWaitMinutes * 60_000;
  const noChecksDeadline = started + o.noChecksGraceMinutes * 60_000;

  if (o.initialWaitSeconds > 0) await sleep(o.initialWaitSeconds * 1000);

  let stablePasses = 0;
  for (;;) {
    const result = evaluateChecks(await fetchChecks(), { excludeWorkflows: o.excludeWorkflows });
    log(`state=${result.state} total=${result.total} pending=${result.pending.length} failing=${result.failing.length}`);

    if (result.state === 'fail') {
      return { ok: false, reason: 'One or more checks failed or were cancelled.', failing: result.failing };
    }
    if (result.state === 'pass') {
      stablePasses += 1;
      if (stablePasses >= o.settlePolls) return { ok: true, reason: `All ${result.total} checks passed.` };
    } else {
      stablePasses = 0;
      if (result.state === 'none' && now() >= noChecksDeadline) {
        return { ok: false, reason: 'No CI checks were reported within the grace period (fail closed).' };
      }
    }
    if (now() >= deadline) {
      return { ok: false, reason: `Checks did not finish within ${o.maxWaitMinutes} minutes.`, failing: result.pending };
    }
    await sleep(o.pollSeconds * 1000);
  }
}

function ghChecks(pr) {
  const r = spawnSync('gh', ['pr', 'checks', pr, '--json', 'name,bucket,workflow,state,link'], {
    encoding: 'utf8',
    shell: process.platform === 'win32',
  });
  const out = (r.stdout ?? '').trim();
  if (!out) return []; // "no checks reported" prints nothing on stdout
  try {
    return JSON.parse(out);
  } catch {
    throw new Error(`Could not parse gh output: ${out.slice(0, 200)} ${r.stderr ?? ''}`);
  }
}

function parseArgs(argv) {
  const args = { _: [] };
  for (let i = 0; i < argv.length; i += 1) {
    const a = argv[i];
    if (a.startsWith('--')) args[a.slice(2)] = argv[++i];
    else args._.push(a);
  }
  return args;
}

async function main() {
  const args = parseArgs(process.argv.slice(2));
  const pr = args._[0];
  if (!pr) {
    console.error('usage: wait-for-pr-checks.mjs <pr-url-or-number> [options]');
    process.exit(2);
  }
  const num = (name, dflt) => (args[name] === undefined ? dflt : Number(args[name]));
  const result = await waitForChecks({
    fetchChecks: async () => ghChecks(pr),
    sleep: (ms) => new Promise((resolve) => setTimeout(resolve, ms)),
    log: (m) => console.log(`wait-for-pr-checks: ${m}`),
    options: {
      excludeWorkflows: [args['exclude-workflow'] ?? 'Dependabot auto-merge'],
      pollSeconds: num('poll-seconds', 30),
      initialWaitSeconds: num('initial-wait-seconds', 60),
      settlePolls: num('settle-polls', 2),
      noChecksGraceMinutes: num('no-checks-grace-minutes', 10),
      maxWaitMinutes: num('max-wait-minutes', 55),
    },
  });
  if (result.ok) {
    console.log(`wait-for-pr-checks: OK. ${result.reason}`);
    return;
  }
  console.error(`wait-for-pr-checks: BLOCKED. ${result.reason}`);
  for (const f of result.failing ?? []) console.error(`  - ${f}`);
  process.exit(1);
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  main().catch((e) => {
    console.error(`wait-for-pr-checks: ERROR ${e.message}`);
    process.exit(1);
  });
}
