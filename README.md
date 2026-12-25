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
