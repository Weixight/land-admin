# Land Administration Platform

A multi-tenant platform for state ministries of lands and for private estates that allocate plots from large parcels. Citizens, buyers and surveyors use one account across every ministry and estate they deal with.

One Flutter app runs on Android, iOS and the web for every role, from citizens and buyers to ministry and estate staff. It talks to one ASP.NET Core API backed by SQL Server.

| Folder | What it is |
| --- | --- |
| `app/` | Flutter app for Android, iOS and web |
| `src/LandAdmin.Api` | ASP.NET Core 10 API: auth, tenants, roles, audit trail |
| `src/LandAdmin.Domain` | Entities and rules, no framework dependencies |
| `src/LandAdmin.Infrastructure` | EF Core with SQL Server (spatial types through NetTopologySuite), ASP.NET Core Identity, migrations, seeding |
| `src/LandAdmin.Contracts` | Request and response types of the API |
| `tests/LandAdmin.Api.Tests` | Integration tests against a real SQL Server 2022 (Testcontainers) |

## Run it locally

You need the .NET 10 SDK, Docker and Flutter 3.50 or later.

```bash
docker compose up -d db                 # SQL Server 2022 on localhost:1433
dotnet run --project src/LandAdmin.Api  # http://localhost:5129, migrates and seeds in Development

cd app
flutter run -d chrome                   # web
flutter run                             # a connected phone or emulator
```

In Development the API creates three demo tenants (Oyo State Ministry of Lands, a neutral demo state, and Greenfield Estate under Oyo) and a platform admin, `admin@land-admin.local` / `ChangeMe123`, who administers all three. The OpenAPI document is at `/openapi/v1.json`.

The app finds the API at `http://localhost:5129/`, or `http://10.0.2.2:5129/` on the Android emulator. Point it elsewhere with `--dart-define=API_BASE_URL=https://api.example.org/`. In production, list the web app's address under `Cors:AllowedOrigins` in the API settings.

```bash
dotnet test LandAdmin.sln               # needs Docker running
cd app && flutter test
```

## How multi-tenancy works

- Every tenant-owned table carries a `TenantId`. `LandAdminDbContext` adds a query filter to each one, so a query only sees the current tenant's rows, and with no tenant set it sees none.
- The current tenant comes from the `X-Tenant` header (a slug such as `oyo`). `TenantResolutionMiddleware` checks the tenant exists and loads the caller's roles in it.
- Saving a tenant-owned row into any other tenant throws `CrossTenantWriteException`.
- Roles are held per tenant (`TenantMembership`). Citizen, LandOwner, Surveyor and Lawyer are self-service; staff roles are granted by a tenant Administrator. Platform admins create tenants but have no access to tenant records unless given a role there.
- Every change to tenants and roles is written to the append-only audit trail.

## Configuration

| Setting | Notes |
| --- | --- |
| `ConnectionStrings:LandAdmin` | SQL Server 2019 or later (2022 recommended) |
| `Cors:AllowedOrigins` | Web app addresses allowed to call the API outside Development |
| `Jwt:SigningKey` | At least 32 characters. Use a secret store in production. |
| `Database:MigrateOnStartup` | `true` in Development |
| `Database:SeedDemoTenants` | `true` in Development only |
| `Database:PlatformAdminEmail` / `PlatformAdminPassword` | Creates the first platform admin if missing |

SMS is logged rather than sent until an SMS provider (Termii or Africa's Talking) is connected; the phone confirmation code appears in the API log.

## Build plan

1. **Foundation** (this): API, tenants, roles, auth, Flutter app shell for mobile and web, CI
2. Land records and maps (SQL Server geography parcels, flutter_map with offline tiles)
3. Estate allocation (layouts, plots, reservations, allocation with double-sale guard, letters with QR)
4. Applications, configurable workflow and payments (C of O, Paystack, Remita, Flutterwave)
5. GPS and RTK survey (phone GPS, Bluetooth GNSS receiver, NTRIP, surveyor sign-off)
6. KYC, digital signing, QR verification, pilot

All tenant names in the seed data are demonstration data.
