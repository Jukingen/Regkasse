<#
.SYNOPSIS
  Runs a LOCAL Staging-like environment (backend, optional POS and FA web apps). Local only.

.DESCRIPTION
  Uses backend/appsettings.Staging.json (gitignored). Sets ASPNETCORE_ENVIRONMENT=Staging and starts the API
  with --no-launch-profile, because launchSettings.json forces Development.

  SAFETY - why this script builds with its own user-secrets id:
  In Staging the API loads dotnet user-secrets AFTER the normal configuration sources
  (ApplicationHost.CreateWebApplication calls AddUserSecrets last), so user secrets override environment
  variables and command-line arguments. The Development user-secrets store holds the Development
  ConnectionStrings:DefaultConnection, so a plain Staging run would use the Development database and its
  queued data. No environment variable can prevent that.
  This script therefore compiles the API with a separate UserSecretsId (regkasse-local-staging), whose store
  is separate and empty by default, and refuses to start unless that id is what was actually compiled in.
  Consequence: Fiskaly keys etc. from the Development store do NOT apply here. Put what you need into the
  Staging store:  dotnet user-secrets set "Key" "Value" --id regkasse-local-staging

  Switching between this script and a normal Development run rebuilds the API (the id is compiled in).

  Not covered: this does not create a tenant, cash register or TSE. See docs/LOCAL_STAGING_SIMULATION.md.

.PARAMETER Init
  Create backend/appsettings.Staging.json from the example (calls scripts/init-staging-local-config.mjs).
  Refuses to overwrite an existing file; add -Force to replace it (the old file is backed up first).
.PARAMETER CheckOnly
  Run every guard and the build, print what would run, then exit. Never starts the API and never opens a
  database connection.
.PARAMETER Migrate
  Apply EF migrations to the Staging database before starting. Outside Development the API refuses to start
  with pending migrations, so run this on a fresh database and after pulling new migrations.
.PARAMETER StartRedis
  Start a throwaway Redis container (docker, name regkasse-staging-redis, port 6379) if it is not running.
.PARAMETER Pos
  Also start the POS web app (npm run dev:pos) in a new window, pointed at this API.
.PARAMETER Admin
  Also start the FA web app (npm run dev:admin) in a new window, pointed at this API.
.PARAMETER NoBackend
  Do everything except starting the API (for example to start only Redis, migrate, or the web apps).
.PARAMETER ApiPort
  API port. Default 5184 (the same as Development, so do not run both at once).

.EXAMPLE
  .\scripts\run-staging-local.ps1 -CheckOnly
.EXAMPLE
  .\scripts\run-staging-local.ps1 -Init -Migrate -StartRedis
.EXAMPLE
  .\scripts\run-staging-local.ps1 -StartRedis -Admin -Pos
#>
[CmdletBinding()]
param(
  [switch]$Init,
  [switch]$Force,
  [switch]$CheckOnly,
  [switch]$Migrate,
  [switch]$StartRedis,
  [switch]$Pos,
  [switch]$Admin,
  [switch]$NoBackend,
  [int]$ApiPort = 5184
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$backend = Join-Path $root 'backend'
$stagingCfg = Join-Path $backend 'appsettings.Staging.json'
$baseCfg = Join-Path $backend 'appsettings.json'
$project = Join-Path $backend 'KasseAPI_Final.csproj'
$secretsId = 'regkasse-local-staging'

function Write-Step($m) { Write-Host "[staging-local] $m" -ForegroundColor Cyan }
function Fail($m) { Write-Host "[staging-local] ERROR: $m" -ForegroundColor Red; exit 1 }
function Warn($m) { Write-Host "[staging-local] WARNING: $m" -ForegroundColor Yellow }

# --- 1. config file ---------------------------------------------------------------------------------
if ($Init) {
  $initArgs = @((Join-Path $PSScriptRoot 'init-staging-local-config.mjs'))
  if ($Force) { $initArgs += '--force' }
  & node @initArgs
  if ($LASTEXITCODE -ne 0) { Fail "init-staging-local-config failed (exit $LASTEXITCODE)." }
}
if (-not (Test-Path $stagingCfg)) {
  Fail "Missing $stagingCfg. Run: .\scripts\run-staging-local.ps1 -Init   (needs LOCAL_STAGING_DB_PASSWORD, see docs/LOCAL_STAGING_SIMULATION.md)"
}
if (-not (Test-Path $baseCfg)) {
  Write-Step 'backend/appsettings.json missing; copying appsettings.example.json (gitignored).'
  Copy-Item (Join-Path $backend 'appsettings.example.json') $baseCfg
}

$cfg = Get-Content $stagingCfg -Raw | ConvertFrom-Json
$conn = [string]$cfg.ConnectionStrings.DefaultConnection
$jwt = [string]$cfg.JwtSettings.SecretKey
if ([string]::IsNullOrWhiteSpace($conn)) { Fail 'ConnectionStrings:DefaultConnection is empty in appsettings.Staging.json.' }
if ($jwt.Length -lt 32) { Fail 'JwtSettings:SecretKey in appsettings.Staging.json must be at least 32 characters.' }
$dbName = if ($conn -match '(?i)Database=([^;]+)') { $Matches[1] } else { '' }
if ($dbName -notmatch '(?i)staging') {
  Fail "Database '$dbName' does not look like a Staging database (expected the name to contain 'staging'). Refusing to start so Development data is never touched."
}

# --- 2. checks that matter for the BMF TEST run -------------------------------------------------------
$fon = $cfg.FinanzOnline
$checks = @(
  @('FinanzOnline:Mode', $fon.Mode, 'Test'),
  @('FinanzOnline:Registrierkassen:EnableRealTestSubmission', $fon.Registrierkassen.EnableRealTestSubmission, $true),
  @('FinanzOnline:TransmissionQuery:EnableRealTestQuery', $fon.TransmissionQuery.EnableRealTestQuery, $true),
  @('FinanzOnline:RksvSubmission:ClientKind', $fon.RksvSubmission.ClientKind, 'Real')
)
foreach ($c in $checks) {
  if ($c[1] -ne $c[2]) { Fail "$($c[0]) is '$($c[1])' but the BMF TEST run needs '$($c[2])'." }
}
$cred = $fon.Session.DefaultCredential
$placeholders = @($cred.TelematikId, $cred.Username, $cred.Password, $cred.HerstellerId) | Where-Object { $_ -like '__FILL_*' -or [string]::IsNullOrWhiteSpace($_) }
$outboxOn = [bool]$cfg.FinanzOnlineOutbox.Enabled
$retryOn = [bool]$cfg.FinanzOnlineRetryJob.Enabled
if ($placeholders.Count -gt 0 -and ($outboxOn -or $retryOn)) {
  Fail 'FinanzOnline credentials are still placeholders (__FILL_*__) but FinanzOnlineOutbox/FinanzOnlineRetryJob is enabled. With Mode=Test and EnableRealTestSubmission=true the worker would send queued receipts to the real BMF TEST endpoint with placeholder credentials. Fill Session:DefaultCredential first, or set both workers to Enabled=false.'
}
if ($placeholders.Count -gt 0) {
  Warn 'FinanzOnline credentials are still placeholders; the outbox worker and retry job are disabled, so nothing is sent to BMF.'
}
if (-not $outboxOn) {
  Warn 'FinanzOnlineOutbox:Enabled=false: Startbeleg/Jahresbeleg are queued but NOT submitted. Enable it only with real TEST credentials.'
}

# --- 3. user-secrets isolation (the actual database guard) -----------------------------------------------
$devSecretsId = ([xml](Get-Content $project)).Project.PropertyGroup.UserSecretsId | Where-Object { $_ } | Select-Object -First 1
if ($devSecretsId -eq $secretsId) { Fail "The project's own UserSecretsId equals the local Staging id ($secretsId); refusing." }
$store = @(dotnet user-secrets list --id $secretsId 2>$null)
foreach ($line in $store) {
  if ($line -match '^\s*ConnectionStrings:' -and $line -notmatch '(?i)Database=[^;]*staging') {
    Fail "The Staging user-secrets store ($secretsId) holds a ConnectionStrings entry that does not point at a staging database. Remove it: dotnet user-secrets remove <key> --id $secretsId"
  }
}

Write-Step "Building the API with UserSecretsId=$secretsId (Development uses $devSecretsId) ..."
dotnet build $project -p:UserSecretsId=$secretsId --nologo -v q
if ($LASTEXITCODE -ne 0) { Fail "dotnet build failed (exit $LASTEXITCODE)." }

# obj/<configuration>/<tfm>/KasseAPI_Final.AssemblyInfo.cs (exact depth; a recursive search can hit unrelated folders)
$info = Get-ChildItem -Path (Join-Path $backend 'obj\*\*\KasseAPI_Final.AssemblyInfo.cs') -ErrorAction SilentlyContinue |
  Sort-Object LastWriteTime -Descending | Select-Object -First 1
$compiledId = if ($info -and ((Get-Content $info.FullName -Raw) -match 'UserSecretsIdAttribute\("([^"]+)"\)')) { $Matches[1] } else { '' }
if ($compiledId -ne $secretsId) {
  Fail "The compiled UserSecretsId is '$compiledId', expected '$secretsId'. Refusing to start: the Development secrets store (which holds the Development database) could be loaded."
}
Write-Step "Guard passed: compiled UserSecretsId=$compiledId, database=$dbName."

if ($CheckOnly) {
  Write-Step 'CheckOnly: all guards and the build passed. The API was NOT started and no database was contacted.'
  exit 0
}

# --- 4. environment ---------------------------------------------------------------------------------
$env:ASPNETCORE_ENVIRONMENT = 'Staging'
$env:RELEASE_STAGE = 'staging'
$env:ConnectionStrings__DefaultConnection = $conn   # same value as the file; not relied on to beat user secrets
$env:JwtSettings__SecretKey = $jwt
Write-Step "ASPNETCORE_ENVIRONMENT=Staging, database=$dbName"

# --- 5. optional Redis --------------------------------------------------------------------------------
if ($StartRedis) {
  $running = docker ps --filter name=regkasse-staging-redis --format '{{.Names}}' 2>$null
  if ($running) { Write-Step 'Redis container already running.' }
  else {
    $exists = docker ps -a --filter name=regkasse-staging-redis --format '{{.Names}}' 2>$null
    if ($exists) { docker start regkasse-staging-redis | Out-Null } else { docker run -d --name regkasse-staging-redis -p 6379:6379 redis:7-alpine | Out-Null }
    Write-Step 'Redis container started (localhost:6379).'
  }
}

# --- 6. optional migrations ---------------------------------------------------------------------------
if ($Migrate) {
  Write-Step "Applying EF migrations to $dbName ..."
  dotnet ef database update --project $project --startup-project $project --connection $conn
  if ($LASTEXITCODE -ne 0) { Fail "dotnet ef database update failed (exit $LASTEXITCODE)." }
}

# --- 7. optional web apps -----------------------------------------------------------------------------
$apiBase = "http://localhost:$ApiPort"
if ($Admin) {
  Write-Step "Starting FA in a new window (API $apiBase)."
  $cmd = "`$env:NEXT_PUBLIC_API_BASE_URL='$apiBase'; `$env:NEXT_PUBLIC_RELEASE_STAGE='staging'; `$env:NEXT_PUBLIC_RKSV_ENVIRONMENT='TEST'; Set-Location '$root'; npm run dev:admin"
  Start-Process powershell -ArgumentList '-NoExit', '-Command', $cmd | Out-Null
}
if ($Pos) {
  Write-Step "Starting POS web in a new window (API $apiBase/api)."
  $cmd = "`$env:EXPO_PUBLIC_API_BASE_URL='$apiBase/api'; `$env:EXPO_PUBLIC_RELEASE_STAGE='staging'; Set-Location '$root'; npm run dev:pos"
  Start-Process powershell -ArgumentList '-NoExit', '-Command', $cmd | Out-Null
}

if ($NoBackend) { Write-Step 'NoBackend set; done.'; exit 0 }

# --- 8. API (foreground; Ctrl+C stops it) --------------------------------------------------------------
Write-Step "Starting API on $apiBase (Staging, --no-build so the guarded build is what runs). Look for the 'FinanzOnline startup snapshot:' log line."
Set-Location $root
dotnet run --project $project --no-build --no-launch-profile --urls $apiBase
exit $LASTEXITCODE
