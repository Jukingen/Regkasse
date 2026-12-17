import { spawnSync } from 'node:child_process';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

/**
 * Runs a Development-only backend seed command. Exits before dotnet unless --confirm is present.
 */
export function runSeedCommand(command, argv = process.argv) {
  if (!argv.includes('--confirm')) {
    console.error(`Refusing to run ${command}. Re-run with --confirm.`);
    return 1;
  }

  const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
  const result = spawnSync(
    'dotnet',
    [
      'run',
      '--project',
      'backend/KasseAPI_Final.csproj',
      '--no-launch-profile',
      '--',
      '--seed-command',
      command,
      '--confirm',
    ],
    {
      cwd: root,
      stdio: 'inherit',
      env: { ...process.env, ASPNETCORE_ENVIRONMENT: 'Development' },
    },
  );
  return result.status ?? 1;
}
