# CyLog — Cyber Threat Incident Logbook

ASP.NET Core (.NET 10) + Entity Framework Core + PostgreSQL (Supabase) web application for logging, triaging, and auditing cybersecurity incidents.

## Database Setup (Team Quick Start)

CyLog connects to a shared PostgreSQL database hosted on **Supabase** via EF Core (`Npgsql`). Database credentials are stored locally in **.NET User Secrets** and are never committed to Git.

### One-time setup per developer

Open PowerShell and run the commands below (replace the folder path if you cloned the repo somewhere else, and replace the placeholder URL with the shared Supabase **Session pooler** URL from your team chat—keep the single quotes `'...'` so PowerShell does not alter special characters):

```powershell
cd "path\to\CyLog-Cyber-Threat-Incident-Logbook"
git fetch origin
git checkout feature/database-integration
dotnet user-secrets set "ConnectionStrings:DefaultConnection" 'PASTE_SHARED_SUPABASE_SESSION_POOLER_URL_HERE'
dotnet run
```

On startup, `Program.cs` automatically applies any pending EF Core migrations and seeds sample accounts/incidents in Development when the database is empty.

## Seeded Development Accounts

All seeded accounts use the password `Password123!`:

| Name | Email | Role | Status |
| :--- | :--- | :--- | :--- |
| Alex Admin | `alex.admin@cylog.test` | Administrator | Active |
| Rina Reporter | `rina.reporter@cylog.test` | Reporter | Active |
| Sam Staff | `sam.staff@cylog.test` | IT Staff | Active |
| Tina Technician | `tina.tech@cylog.test` | IT Staff | Active |
| Ian Inactive | `ian.inactive@cylog.test` | IT Staff | Inactive |

## Running Tests

Unit tests use in-memory SQLite and do **not** touch the shared Supabase database:

```powershell
dotnet test
```

## Creating Future EF Core Migrations

If you modify models or `Data/AppDbContext.cs`, generate a new migration using the repo's local `dotnet-ef` tool:

```powershell
dotnet tool restore
dotnet tool run dotnet-ef migrations add <MigrationName> --project CyLog.csproj
```

## Editing an incident

Read `GET /api/incidents/{id}` and keep the response's quoted `ETag` with the displayed incident.
Send that value unchanged in `If-Match` when saving assignment, status, resolution, feedback,
closure review, phishing review, notes or checklist changes. Each successful write returns the
next tag. Use it for the next edit, including the status change after saving a resolution.
The displayed `updated_at` timestamp has lower precision and cannot replace the tag.

A missing or stale tag on an otherwise valid edit returns `409 CONFLICT`. Reload and review
the latest incident before submitting again. Never automatically retry a stale edit.
Only the original submitter can provide feedback, including when that person is staff or an administrator.

## Drafts and health checks

Report drafts stay in the current browser tab and can be restored after signing back in as
the same user. Pasted email is excluded. Submission, explicit sign-out or switching accounts
clears the draft. Existing unowned browser drafts are discarded.

`GET /api/health` is public. It checks access to the incidents table and returns
`200` with `{"status":"healthy"}` or `503` with `{"status":"unavailable"}`.

### Phishing retries and access logs

Outside the Testing environment, CyLog checks for failed report scans every minute.
Each pass handles up to 50 incidents. A failed scan records a `phishing_check`
history entry with value `Not done`. The worker uses the saved description and
masked email, skips closed or already labeled/reviewed incidents, and records
`Completed` under the original reporter when the deferred scan succeeds.
A positive result also creates a linked analysis and an administrator notification.
This worker can write to the configured database even when seeding and migrations
are disabled. Use an isolated database for testing.

Denied requests emit a structured warning named `AccessDenied` (event 403)
with the cookie user ID, HTTP method, route template and resource ID. Keep
warning-level application logs enabled to retain these events.
