# Land Administration Platform

A multi-tenant platform for state ministries of lands and for private estates that allocate plots from large parcels. Citizens, buyers and surveyors use one account across every ministry and estate they deal with.

| Project | What it is |
| --- | --- |
| `src/LandAdmin.Api` | ASP.NET Core 10 API: auth, tenants, roles, audit trail |
| `src/LandAdmin.Domain` | Entities and rules, no framework dependencies |
| `src/LandAdmin.Infrastructure` | EF Core with PostgreSQL + PostGIS, ASP.NET Core Identity, migrations, seeding |
| `src/LandAdmin.Contracts` | Request and response types shared by every client |
| `src/LandAdmin.Client` | Typed HTTP client used by the portal and the mobile app |
| `src/LandAdmin.Portal` | Blazor staff portal for ministry and estate staff (MudBlazor) |
| `src/LandAdmin.Mobile` | .NET MAUI app for Android and iOS |
| `tests/LandAdmin.Api.Tests` | Integration tests against a real PostGIS database (Testcontainers) |

## Run it locally

You need the .NET 10 SDK and Docker. For the mobile app, also the MAUI workload (`dotnet workload install maui`) and the Android SDK, or Visual Studio with the MAUI workload.

```bash
docker compose up -d db                 # PostgreSQL 17 + PostGIS on localhost:5432
dotnet run --project src/LandAdmin.Api  # http://localhost:5129, migrates and seeds in Development
dotnet run --project src/LandAdmin.Portal
```

In Development the API creates three demo tenants (Oyo State Ministry of Lands, a neutral demo state, and Greenfield Estate under Oyo) and a platform admin, `admin@land-admin.local` / `ChangeMe123`, who administers all three. Sign in to the portal with that account. The OpenAPI document is at `/openapi/v1.json`.

The Android emulator reaches the API at `http://10.0.2.2:5129` (see `src/LandAdmin.Mobile/Services/AppConfig.cs`). Run the app from Visual Studio, or `dotnet build src/LandAdmin.Mobile -t:Run -f net10.0-android`.

```bash
dotnet test LandAdmin.Server.slnf       # needs Docker running
```

`LandAdmin.Server.slnf` builds everything except the mobile app, which needs the MAUI workload.

## How multi-tenancy works

- Every tenant-owned table carries a `TenantId`. `LandAdminDbContext` adds a query filter to each one, so a query only sees the current tenant's rows, and with no tenant set it sees none.
- The current tenant comes from the `X-Tenant` header (a slug such as `oyo`). `TenantResolutionMiddleware` checks the tenant exists and loads the caller's roles in it.
- Saving a tenant-owned row into any other tenant throws `CrossTenantWriteException`.
- Roles are held per tenant (`TenantMembership`). Citizen, LandOwner, Surveyor and Lawyer are self-service; staff roles are granted by a tenant Administrator. Platform admins create tenants but have no access to tenant records unless given a role there.
- Every change to tenants and roles is written to the append-only audit trail.

## Configuration

| Setting | Notes |
| --- | --- |
| `ConnectionStrings:LandAdmin` | PostgreSQL with the PostGIS extension available |
| `Jwt:SigningKey` | At least 32 characters. Use a secret store in production. |
| `Database:MigrateOnStartup` | `true` in Development |
| `Database:SeedDemoTenants` | `true` in Development only |
| `Database:PlatformAdminEmail` / `PlatformAdminPassword` | Creates the first platform admin if missing |

SMS is logged rather than sent until an SMS provider (Termii or Africa's Talking) is connected; the phone confirmation code appears in the API log.

## Build plan

1. **Foundation** (this): solution, tenants, roles, auth, portal and app shells, CI
2. Land records and maps (PostGIS parcels, Mapsui offline maps)
3. Estate allocation (layouts, plots, reservations, allocation with double-sale guard, letters with QR)
4. Applications, configurable workflow and payments (C of O, Paystack, Remita, Flutterwave)
5. GPS and RTK survey (phone GPS, Bluetooth GNSS receiver, NTRIP, surveyor sign-off)
6. KYC, digital signing, QR verification, pilot

All tenant names in the seed data are demonstration data.
