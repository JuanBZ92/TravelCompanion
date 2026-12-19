# Production Runbook

## PostgreSQL query performance

See [query performance](query-performance.md) for the local benchmark, additive partial-index migration, lock timeouts, operation telemetry and rollback procedure. The report records migration verification; confirm the deployed commit and smoke checks for each publication.

## Japan launch changes

See [Japan launch](japan-launch.md) before enabling sales: additive preparation/key migration, certificate backup and rotation, HTTPS email, free pilot boundaries, release gates and Android/iOS acceptance checks. A database backup alone does not recover encrypted purchase evidence without the corresponding external certificate and historical key ring.

This runbook is the initial operational guide for Travel Companion. Keep it short, explicit, and updated whenever deployment behavior changes.

## Environments

Travel Companion is still in development with no production users or previous releases. For the [internal HTTPS beta](render-deploy.md#internal-https-beta), use only the Render workspace **Travel Companion Beta** and branch `codex/beta-https`. Keep the existing service and database isolated. Use synthetic data, with sales, deliveries and paid Places disabled.

Keep the database, secrets, telemetry and mobile API origin separate for each environment. Staging and production procedures below are for a future release. The [optional Azure configuration](INFRASTRUCTURE.md) manages no Render resources.

## Pre-Deploy Checklist

Run from the repository root:

```powershell
dotnet test tests\TravelCompanion.Shared.Tests\TravelCompanion.Shared.Tests.csproj --no-restore /p:UseSharedCompilation=false
dotnet test tests\TravelCompanion.Api.Tests\TravelCompanion.Api.Tests.csproj --no-restore /p:UseSharedCompilation=false
dotnet test tests\TravelCompanion.Mobile.Tests\TravelCompanion.Mobile.Tests.csproj --no-restore /p:UseSharedCompilation=false
dotnet build src\TravelCompanion.Mobile\TravelCompanion.Mobile.csproj -f net10.0-android --no-restore /p:UseSharedCompilation=false
```

Run the real PostgreSQL transaction and concurrency test against an empty, disposable test
database. The test creates and removes its own uniquely named schema:

```powershell
$env:TRAVELCOMPANION_TEST_POSTGRES = '<disposable-postgresql-connection-string>'
dotnet test tests\TravelCompanion.Api.Tests\TravelCompanion.Api.Tests.csproj `
  --filter FullyQualifiedName~PostgresItineraryIdempotencyTests
Remove-Item Env:\TRAVELCOMPANION_TEST_POSTGRES
```

Without that environment variable the PostgreSQL test is reported as skipped; it must run and
pass in staging before a production release.

Before deploying `prod`, also confirm:

- The target branch and commit are intentional.
- No local-only `terraform.tfvars`, `tfstate`, plans, ZIPs, APKs, or secrets are staged.
- The database has a recent backup.
- A restore point is visible for the paid Render PostgreSQL database and the last restore drill succeeded.
- Required secrets exist in Key Vault or environment variables.
- The expected API URL is the one embedded into the mobile build.

## API Deploy

Follow the [Render procedure](render-deploy.md#internal-https-beta). Verify the [GitHub Actions](../.github/workflows/ci.yml) run and `validated-release` manifest for the intended branch and SHA before migration. Deploy manually and check the live revision against that manifest. The Azure App Service script `Publish-Api.ps1` is outside this workflow.

## API Smoke Test

For `InternalBeta`, use the [Free and PIN checks](render-deploy.md#internal-https-beta). Reserve the following general smoke tests for environments where the corresponding endpoints are enabled.

Public checks:

```powershell
.\scripts\SmokeTest-Api.ps1 -BaseUrl https://<api-host>
```

Authenticated checks with login:

```powershell
.\scripts\SmokeTest-Api.ps1 `
  -BaseUrl https://<api-host> `
  -Email <smoke-user-email> `
  -Password <smoke-user-password> `
  -DestinationSlug <destination-slug> `
  -IncludeAssistant
```

Authenticated checks with an existing bearer token:

```powershell
.\scripts\SmokeTest-Api.ps1 `
  -BaseUrl https://<api-host> `
  -Token <bearer-token> `
  -DestinationSlug <destination-slug> `
  -IncludeAssistant
```

`-IncludeAssistant` uses the deterministic `Que puedo pedirte` help path and should not require OpenAI ranking.

## Mobile Build

Use the [dedicated Android profile](TECHNICAL.md#beta-https-en-android) for the isolated beta. The generic publishing commands below target other environments.

Android:

```powershell
.\scripts\Publish-Mobile.ps1 `
  -Platform Android `
  -Configuration Release `
  -AndroidPackageFormat apk `
  -ApiUrl https://<api-host>
```

For Play Store/internal release, use `-AndroidPackageFormat aab`.

iOS must run on a Mac or over SSH to a Mac:

```powershell
.\scripts\Publish-Mobile.ps1 `
  -Platform iOS `
  -Configuration Release `
  -ApiUrl https://<api-host> `
  -MacHost <host> `
  -MacUser <user> `
  -MacRepoPath <repo-path>
```

## Migration Policy

For `InternalBeta`, follow the [beta migration procedure](render-deploy.md#internal-https-beta) with the dedicated PostgreSQL database. The example below is for future production deployments.

The API does not migrate the database during normal production startup. Development enables
`Database:ApplyMigrationsOnStartup`; Render explicitly disables it. Run the reviewed migration
as a separate release step using the same production connection string:

```powershell
$env:DATABASE_URL = '<production-connection-string>'
$env:ASPNETCORE_ENVIRONMENT = 'Production'
dotnet run --project src\TravelCompanion.Api\TravelCompanion.Api.csproj --configuration Release -- --migrate
Remove-Item Env:\DATABASE_URL
Remove-Item Env:\ASPNETCORE_ENVIRONMENT
```

The `--migrate` process applies migrations and seed data, then exits without starting HTTP.
Run it from an approved release environment; do not paste the connection string into logs.

Before changing production schema:

1. Review generated EF Core migration.
2. Confirm migration is backwards-compatible when possible.
3. Confirm backup/restore point exists.
4. Run migration against staging.
5. Run staging smoke tests.
6. Run `--migrate` against production.
7. Deploy API.
8. Check `/health` and `/health/ready`, then run production smoke tests.

Avoid destructive migrations in the same release as dependent app code unless there is a tested rollback plan.

## Rollback

API rollback options:

1. Stop distribution. Suspend only the affected beta service if there is no previous verified release.
2. If available, redeploy the previous verified SHA in the same Render workspace after checking database compatibility.
3. For configuration failures restore the last known working settings. Recheck the live SHA, health, readiness and functional tests before resuming distribution.

Database rollback:

- Prefer forward fixes for non-destructive migrations.
- For destructive or corrupting migrations, restore from backup/PITR into a new database and repoint the app only after validation.

Quarterly restore drill:

1. Restore the latest backup into a separate database.
2. Run `--migrate` against the restored database if it is behind.
3. Start the API against the restored database and require `/health/ready` to return `200`.
4. Run authenticated schedule, documents, assistant and idempotent-save smoke checks.
5. Record the backup timestamp, recovery time and result before deleting the restored database.

Mobile rollback:

- Internal testing: distribute the previous APK/AAB/IPA.
- Store release: use Play Console/App Store phased rollout controls or submit a fixed build.

## Common Failure Checks

- `/health` failing: check service startup, configuration, and logs.
- `/health/ready` failing: check the PostgreSQL connection, credentials, capacity, and migration state.
- Auth smoke failing: check seed/smoke user, session table, password policy, and bearer token header.
- Mobile bootstrap failing: check user entitlements, destination slug, seed data, and DB migrations.
- Assistant failing: check user profile, schedules, recommendations, OpenAI config, and deterministic fallback logs.
- Slow responses: check Application Insights dependency timings and PostgreSQL query plans.
