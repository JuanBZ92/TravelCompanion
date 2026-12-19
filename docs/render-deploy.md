# Render deploy

## Internal HTTPS beta

Use only the **Travel Companion Beta** workspace and the `codex/beta-https` branch. Keep `main`, the existing service and its database untouched. Use synthetic data with sales, deliveries, paid Places and other billable integrations disabled. The [beta checklist](plans/beta-github-render.md) defines the release gates. [GitHub Actions](../.github/workflows/ci.yml) replaces the earlier Azure pipeline and Terraform checks.

1. Require successful `Build`, `PostgreSQL`, `Android`, `iOS` and `ReleaseCandidate` jobs for the branch tip. Pull requests skip packaging. Download `validated-release` from the branch run. Match `commit`, `branch`, `buildId` and `attempt` in `manifest.json` against the full SHA, `refs/heads/codex/beta-https`, run ID and attempt. Check `api/TravelCompanion.Api.dll` and review `migrations.sql`. Stop if the SHA changes.
2. Verify the workspace, region, Free plan and manual synchronization before applying [the database Blueprint](../render.beta-db.yaml). Confirm the actual dedicated database name. Follow steps 2–3 of the [beta procedure](plans/beta-https-render.md#secuencia-de-publicación-y-retorno) for backup, restore verification and explicit migration using the validated API under `InternalBeta`. Remove temporary network access and migration secrets even on failure.
3. Check the branch tip again. Apply [the API Blueprint](../render.beta.yaml) in the same workspace and verify automatic deployments are off. Confirm the live SHA, HTTPS, HTTP 200 on `/health` and `/health/ready`, and `database=ok` on readiness. Verify restricted operations remain disabled.
4. Build the [Android beta](TECHNICAL.md#beta-https-en-android) against the verified origin. Test Free, PIN access, a write, retry and read after restart without a tunnel. Record the results against the APK and SHA. On failure stop distribution and follow step 6 of the beta procedure. If there is no previous verified release, suspend only the beta and retain the backup.

## Other Render environments

`render.yaml` describes the existing service and temporary database v3. `render.free.yaml` describes a separate disposable pilot. Neither file establishes live deployment settings. See [Japan launch](japan-launch.md) for future launch requirements. The following recovery records predate the isolated beta.

## Database recovery — 8 December 2026

The user requested another Free replacement after expiry. Render listed no
PostgreSQL instances in the original workspace: the October instance was no
longer available. No database was deleted by this recovery, and no data backup
was available in the checkout.

- New resource: `dpg-dcbtsb0m7kps73dek2ig-a`, logical name
  `travelcompanion-db-v3`, PostgreSQL 16, Frankfurt, Free. Expiry reported by Render:
  **7 January 2027**. The logical name was reused to preserve Blueprint references.
- Render assigned the actual database name `travel_companion_v3_0c9h` even though
  the original name was requested. `render.yaml` was aligned with that actual name;
  the Blueprint validated successfully and was not applied.
- A fresh Release build of live commit `93ef1a473a9534751dc5516ab1a2587a780a5834`
  applied all **47 migrations**. SQL verified 47 tables and the latest migration
  `20261004202020_AddDayPlanReplayReceipts`. Only the initial seed was created;
  previous users, trips and catalog recommendations were not restored.
- Only `DATABASE_URL` was changed to the new internal connection. The other
  13 service variables were verified unchanged, and the live commit was checked
  again before changing the connection.
- External access was limited to the release IPv4 `/32` and then closed in
  migration cleanup. The returned allow list was verified empty.
- Deployment `dep-dcbtthcipgvc7389nang` became live on the same commit. Public
  health/readiness and data checks passed. The configured demo PIN authenticated;
  recommendations, mobile bootstrap/discover and preferences returned 200. Schedule
  returned the expected 404 without a trip. The smoke session was logged out.

Current acceptance status is recorded in
[the recovery checklist](plans/render-db-recovery-20261208.md). Local evidence is
under `artifacts/render-db-recovery-20261208` (ignored by Git). The previous URL is
stored encrypted with Windows DPAPI for configuration rollback, not as a data backup.

## Database recovery — 23 October 2026

Render confirmed that `travelcompanion-db-v2` (`dpg-dala0p67bikc73espuc0-a`)
was Free, expired on 16 October 2026 and was suspended for billing. The user
authorized creating a replacement and applying migrations. The expired instance
was preserved; the backup documented for 2 October was unavailable in this checkout.

- Replacement: `travelcompanion-db-v3` (`dpg-dbdkq2vavr4c73ae45t0-a`), PostgreSQL 16,
  Frankfurt, Free, database `travel_companion_v3`. Render reports expiry on
  **22 November 2026**. This remains a disposable environment, not durable storage.
- All **47 migrations** were applied using API commit
  `472536cf3edc860191c24ff16b6210004cb3fb7b`, matching the deployed version.
  SQL verified the latest migration `20261004202020_AddDayPlanReplayReceipts`.
- The new database contains only the initial seed: Japan, free map cities,
  preview account and the configured Builder demo account. Previous users,
  trips and catalog recommendations were **not restored**; recommendations count is zero.
- Only the service's `DATABASE_URL` was changed, using the new internal URL.
  The other 13 environment variables were verified unchanged. Migration remained
  a separate release operation; automatic startup migrations were not enabled.
- Deployment `dep-dbdks0ss728c73cau3pg` became live with the same commit. Health,
  readiness, destinations and packages returned 200; unauthenticated recommendations
  returned 401. The configured demo PIN authenticated successfully, and authenticated
  recommendations, mobile bootstrap/discover and preference profile returned 200.
  Schedule returned the expected 404 for an account without a trip. The smoke
  session was logged out afterwards. The destination slug is `japon`.
- Migration access was temporarily restricted to the release machine's IPv4 `/32`.
  The new database's external allow list was then reset to `[]`.

The existing web service remains `srv-d9s7s6p42hec73brl08g`, with the same public
URL. Its live auto-deploy setting was observed as enabled; this recovery does not
change that setting or apply either Blueprint. `render.yaml` was subsequently
aligned with v3, `travel_companion_v3` and the actual Free plan so a future apply
does not refer to the expired database or unexpectedly request a paid plan.
The updated Blueprint passed Render validation; it was not applied as part of
the repository publication. Production still requires a deliberate move to
durable storage with backups.

Local operation evidence is under `artifacts/render-db-recovery-20261023`
(ignored by Git). Connection credentials are not recorded in this document.
The previous service URL is retained locally encrypted with Windows DPAPI for rollback.

## Notes

- Render free web services can sleep, so the first request after inactivity can be slow.
- The notifications worker is intentionally not included in this free Blueprint. Background workers and cron jobs are not a reliable free path for time-sensitive push notifications.
