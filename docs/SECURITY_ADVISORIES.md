# Accepted npm audit risk (Expo SDK 58)

**Status:** accepted risk. **Last reviewed:** 2026-12-31.

High and critical findings are closed on the POS, Admin, and workspace lockfiles. `npm audit --audit-level=high` exits 0 in `frontend/`, `frontend-admin/`, and the repository root. POS and workspace lockfiles resolve transitive `node-forge` to `1.6.0` (Expo `^1.4.0`).

| Surface | High / critical | Remaining |
|---|---|---|
| Workspace root (`package-lock.json`) | 0 | 26 moderate |
| POS standalone (`frontend/package-lock.json`) | 0 | 24 moderate |
| Admin standalone (`frontend-admin/package-lock.json`) | 0 | 5 moderate |

NuGet `dotnet list backend/KasseAPI_Final.sln package --vulnerable --include-transitive` reports no vulnerable packages. `Microsoft.Bcl.Cryptography` and `Microsoft.Extensions.Identity.Core` resolve to 10.0.16.

Do **not** run `npm audit fix --force` for the remaining rows.

## Closed high advisories (2026-12-31)

These highs were published after the 2026-12-29 review. They are closed with patch bumps inside the existing parent ranges. `orval` stays at `8.49.0`.

| Package | Advisory | Was | Now |
|---|---|---|---|
| `ws` | [GHSA-rx28-c24h-x234](https://github.com/advisories/GHSA-rx28-c24h-x234), [GHSA-w7p6-25gg-jppr](https://github.com/advisories/GHSA-w7p6-25gg-jppr) | POS lockfile `7.5.14` / `8.23.0` | `7.5.16` / `8.23.4` |
| `js-yaml` | [GHSA-2xrw-5p2q-h55j](https://github.com/advisories/GHSA-2xrw-5p2q-h55j) | Admin / workspace `4.3.2` (`orval`, `@eslint/eslintrc`) | `4.3.3` |

`orval@8.49.0` still declares exact `js-yaml@4.3.2`. The lockfile and a narrow override pin the patched `4.3.3` copy. `js-yaml@3.15.2` (Istanbul) is outside this 4.x advisory range.

## Why `--force` is not applied

`npm audit fix --force` leaves the declared SDK 58 ranges. The suggested targets include:

| Suggested install | Effect |
|---|---|
| `expo@52.0.49` | Downgrades the POS app from Expo SDK 58 to SDK 52 |
| `@sentry/react-native@8.20.0` | Downgrades the installed 8.32.0 client |
| `babel-plugin-module-resolver@5.0.0` | Downgrades the plugin the POS Babel config uses |
| `jest@29.7.0` | Downgrades the POS test runner from jest 30 |
| `orval@7.11.2` | Downgrades Admin Orval from 8.x to 7.x |

SDK 58 keeps `@sentry/react-native` at `8.32.0`. Expo's bundled native-module list names `~8.28.0`. The `expo.install.exclude` entry in `frontend/package.json` keeps `expo install` from pinning the POS Sentry client back to that version.

## Remaining advisories

The remaining rows collapse to two leaf advisories. `expo`, `@expo/fingerprint`, the Sentry bundler plugins (`@sentry/bundler-plugins`, `@sentry/webpack-plugin`, `@sentry/nextjs`, `@sentry/react-native`), `babel-plugin-module-resolver`, and the jest chain (`jest`, `jest-config`, `babel-plugin-istanbul`, `test-exclude`) are parents of `glob` / `minimatch`.

| Package | Advisory | Installed copy | When it runs |
|---|---|---|---|
| `glob` 9.0.0–14.0.5 | [GHSA-3g3m-2fjr-6pw4](https://github.com/advisories/GHSA-3g3m-2fjr-6pw4) — filesystem walk can continue after an `AbortSignal` timeout. [GHSA-qxr8-q827-836c](https://github.com/advisories/GHSA-qxr8-q827-836c) — `ignore` patterns lack the `braceExpandMax` limit | `glob@13.0.7` at the workspace root and in Admin; POS standalone still has `glob@9.3.5` under the same Node tools | Node build and test tools on a developer machine or in CI |
| `minimatch` 7.0.0–11.0.7 | [GHSA-g3hv-75wg-m249](https://github.com/advisories/GHSA-g3hv-75wg-m249) — denial of service via glob-part amplification. [GHSA-c859-jr93-m5j4](https://github.com/advisories/GHSA-c859-jr93-m5j4) — `minimatch.escape()` output matches more or less than the literal input | Nested copies such as `minimatch@9.0.9` and `minimatch@10.2.6` under those `glob` parents. Top-level `minimatch@11.0.22` is outside the advisory range | Same Node tools. Prettier runs in the editor and in format scripts |

Admin's 5 moderate rows are the Sentry bundler plugin's `glob` / `minimatch` copies. POS standalone reports 24 moderate rows because the Expo / jest tree is installed without the Admin workspace packages. One of those POS moderates is `ua-parser-js` ([GHSA-xmcr-vgrj-vxj8](https://github.com/advisories/GHSA-xmcr-vgrj-vxj8)).

`decode-uri-component` and `query-string` are no longer in the tree (`npm ls` finds neither).

### Why each remaining row stays

The installed cashier app is a React Native binary. It does not run Node, Expo CLI, jest, or these matchers.

- **`glob` / `minimatch`.** Call sites that remain are Node programs: Babel module resolution during bundling, `@expo/fingerprint`, `@sentry/bundler-plugins` during a source-map upload, and jest coverage tooling. A cashier, or a network client of the POS, cannot reach these libraries over HTTP.
- Closing them needs a parent upgrade (`jest`, Expo fingerprint, Sentry bundler plugins). `npm audit fix` without `--force` does not move those parents onto a patched `glob` line, and `--force` proposes the downgrades in the table above.

Sentry's request-time SDK in the admin app is not the package `npm audit` flags. The moderate `@sentry/nextjs` row is the bundler plugin's `glob` dependency.

## What we are not doing

- No `npm audit fix --force`.
- No `overrides` that force `glob@14` or `minimatch@11`. They can break fingerprint, Babel, the Sentry upload plugin, and the jest toolchain.

## Closing the remaining rows

Both leaf advisories sit in dev-time tools, so closing them is a tooling upgrade, not a security hotfix. Re-run `npm audit` after any upgrade of those parents and shrink this note for any advisory that is gone.
