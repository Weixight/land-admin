# Land Administration Platform

A multi-tenant platform for state ministries of lands and for private estates that allocate plots from large parcels. Citizens, buyers and surveyors use one account across every ministry and estate they deal with.

There are two apps on one API: a Flutter mobile app for Android and iOS, and an ASP.NET Core MVC web app. Both serve every role, from citizens and buyers to ministry and estate staff, and both call the same ASP.NET Core API backed by SQL Server.

| Folder | What it is |
| --- | --- |
| `mobile/` | Flutter mobile app for Android and iOS |
| `src/LandAdmin.Web` | ASP.NET Core MVC web app (Bootstrap); calls the API from the server, tokens kept in an encrypted cookie |
| `src/LandAdmin.Api` | ASP.NET Core 10 API: auth, tenants, roles, audit trail |
| `src/LandAdmin.Client` | Typed HTTP client for the API, used by the web app |
| `src/LandAdmin.Domain` | Entities and rules, no framework dependencies |
| `src/LandAdmin.Infrastructure` | EF Core with SQL Server (spatial types through NetTopologySuite), ASP.NET Core Identity, migrations, seeding |
| `src/LandAdmin.Contracts` | Request and response types of the API |
| `tests/LandAdmin.Api.Tests` | API integration tests against a real SQL Server 2022 (Testcontainers) |
| `tests/LandAdmin.Web.Tests` | Web app tests: real pages, real API, real SQL Server |

## Run it locally

You need the .NET 10 SDK (Visual Studio 2026, or VS Code with C# Dev Kit), Docker, and Flutter 3.50 or later for the mobile app.

```bash
docker compose up -d db                 # SQL Server 2022 on localhost:1433
dotnet run --project src/LandAdmin.Api  # API on http://localhost:5129, migrates and seeds in Development
dotnet run --project src/LandAdmin.Web  # web app on http://localhost:5113

cd mobile
flutter run                             # a connected phone or emulator
```

In Visual Studio, open `LandAdmin.sln`, right-click the solution, choose **Configure Startup Projects**, and start both `LandAdmin.Api` and `LandAdmin.Web`.

In Development the API creates three demo tenants (Oyo State Ministry of Lands, a neutral demo state, and Greenfield Estate under Oyo) and a platform admin, `admin@land-admin.local` / `ChangeMe123`, who administers all three. The OpenAPI document is at `/openapi/v1.json`.

The mobile app finds the API at `http://10.0.2.2:5129/` on the Android emulator and `http://localhost:5129/` elsewhere. Point it at another server with `--dart-define=API_BASE_URL=https://api.example.org/`. The web app reads the API address from `Api:BaseUrl`.

```bash
dotnet test LandAdmin.sln               # needs Docker running
cd mobile && flutter test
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
| `Jwt:SigningKey` | At least 32 characters. Use a secret store in production. |
| `Database:MigrateOnStartup` | `true` in Development |
| `Database:SeedDemoTenants` | `true` in Development only |
| `Database:PlatformAdminEmail` / `PlatformAdminPassword` | Creates the first platform admin if missing |

SMS is logged rather than sent until an SMS provider (Termii or Africa's Talking) is connected; the phone confirmation code appears in the API log.

## Build plan

1. **Foundation** (this): API, tenants, roles, auth, Flutter mobile app and ASP.NET Core web app shells, CI
2. Land records and maps (SQL Server geography parcels, flutter_map on mobile, Leaflet on the web)
3. Estate allocation (layouts, plots, reservations, allocation with double-sale guard, letters with QR)
4. Applications, configurable workflow and payments (C of O, Paystack, Remita, Flutterwave)
5. GPS and RTK survey (phone GPS, Bluetooth GNSS receiver, NTRIP, surveyor sign-off)
6. KYC, digital signing, QR verification, pilot

All tenant names in the seed data are demonstration data.
