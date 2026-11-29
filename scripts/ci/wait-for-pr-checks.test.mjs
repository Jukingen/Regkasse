// Run: node --test scripts/ci/wait-for-pr-checks.test.mjs
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { evaluateChecks, waitForChecks } from './wait-for-pr-checks.mjs';

const SELF = 'Dependabot auto-merge';
const c = (workflow, name, bucket) => ({ workflow, name, bucket });

/** Fake clock + sleeper: sleeping advances time, no real waiting. */
function clock() {
  let t = 0;
  return { now: () => t, sleep: async (ms) => { t += ms; } };
}

/** fetchChecks that returns the next snapshot on each call (the last one repeats). */
function sequence(snapshots) {
  let i = 0;
  return async () => snapshots[Math.min(i++, snapshots.length - 1)];
}

const base = { excludeWorkflows: [SELF], pollSeconds: 30, initialWaitSeconds: 0, settlePolls: 2, noChecksGraceMinutes: 10, maxWaitMinutes: 55 };

test('evaluateChecks ignores the auto-merge workflow itself', () => {
  const r = evaluateChecks([c(SELF, 'Auto-merge patch and minor', 'pending'), c('CI', 'Backend tests', 'pass')], { excludeWorkflows: [SELF] });
  assert.equal(r.state, 'pass');
  assert.equal(r.total, 1);
});

test('evaluateChecks: failure beats pending; cancel counts as failure; skipping passes', () => {
  assert.equal(evaluateChecks([c('CI', 'a', 'fail'), c('CI', 'b', 'pending')]).state, 'fail');
  assert.equal(evaluateChecks([c('CI', 'a', 'cancel')]).state, 'fail');
  assert.equal(evaluateChecks([c('CI', 'a', 'pass'), c('CI', 'b', 'skipping')]).state, 'pass');
  assert.equal(evaluateChecks([]).state, 'none');
});

test('gate passes only after all pending checks finish and the result is stable', async () => {
  const k = clock();
  const r = await waitForChecks({
    ...k,
    fetchChecks: sequence([
      [c('CI', 'Admin tests', 'pending')],
      [c('CI', 'Admin tests', 'pass')],
      [c('CI', 'Admin tests', 'pass')],
    ]),
    options: base,
  });
  assert.equal(r.ok, true);
});

test('a late-registering workflow resets the settle counter (it is not missed)', async () => {
  const k = clock();
  const r = await waitForChecks({
    ...k,
    fetchChecks: sequence([
      [c('CI', 'a', 'pass')],
      [c('CI', 'a', 'pass'), c('Frontend POS CI', 'POS lockfile sync', 'fail')],
    ]),
    options: { ...base, settlePolls: 2 },
  });
  assert.equal(r.ok, false);
  assert.deepEqual(r.failing, ['Frontend POS CI / POS lockfile sync']);
});

test('the #298 case: failing POS checks block the merge', async () => {
  const r = await waitForChecks({
    ...clock(),
    fetchChecks: sequence([[c('CI', 'POS tests', 'fail'), c('CI', 'Schema validation + contract + smoke', 'fail'), c('CI', 'Backend tests', 'pass')]]),
    options: base,
  });
  assert.equal(r.ok, false);
  assert.equal(r.failing.length, 2);
});

test('no checks at all fails closed after the grace period', async () => {
  const r = await waitForChecks({ ...clock(), fetchChecks: sequence([[]]), options: { ...base, noChecksGraceMinutes: 2 } });
  assert.equal(r.ok, false);
  assert.match(r.reason, /No CI checks/);
});

test('checks that never finish fail closed at the deadline', async () => {
  const r = await waitForChecks({ ...clock(), fetchChecks: sequence([[c('CI', 'a', 'pending')]]), options: { ...base, maxWaitMinutes: 5 } });
  assert.equal(r.ok, false);
  assert.match(r.reason, /did not finish/);
});
