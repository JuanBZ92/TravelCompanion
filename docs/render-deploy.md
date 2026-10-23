# Render deploy

Current launch instructions: [Japan launch](japan-launch.md). `render.yaml` now describes the current temporary Free database v3; `render.free.yaml` remains a separate disposable pilot. These files do not prove the live resource plan or deployment settings. Both disable automatic deploys in their definitions. Publish only the exact commit that passed all CI stages; the older commit-triggered instructions below are historical.

This repo can deploy the ASP.NET Core API to Render as a Docker web service with a managed Render Postgres database.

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

## First deploy

1. Commit and push `Dockerfile`, `.dockerignore`, `render.yaml`, and the API `DATABASE_URL` support in `src/TravelCompanion.Api/Program.cs` to `main`.
2. Authenticate and validate from a terminal:
   ```powershell
   render login
   render workspace current
   render blueprints validate -o text
   ```
3. Open the Blueprint flow:
   `https://dashboard.render.com/blueprint/new?repo=https://github.com/JuanBZ92/TravelCompanion`
4. Select the release branch if Render asks. Automatic deploys are disabled; select the commit that passed all CI stages.
5. Fill the secret values requested by the Blueprint:
   - `AdminAuth__Username`
   - `AdminAuth__Password`
6. Apply the Blueprint and wait for `travelcompanion-api` to become live.
7. Test `https://<your-render-service>.onrender.com/health`.

## Optional OpenAI

The Blueprint starts with `OpenAI__Enabled=false` so the deterministic assistant works without a paid API key.
To enable model-backed replies later, add:

- `OpenAI__Enabled=true`
- `OpenAI__ApiKey=<your key>`

## Mobile app

After Render gives you the API URL, update the mobile API base URL/configuration and publish the mobile app again.

## Notes

- Render free web services can sleep, so the first request after inactivity can be slow.
- The notifications worker is intentionally not included in this free Blueprint. Background workers and cron jobs are not a reliable free path for time-sensitive push notifications.
