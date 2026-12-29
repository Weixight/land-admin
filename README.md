# Land Administration Platform

An app for private estate companies. They keep a map of their land, divide it into plots or farm parcels, allot it to subscribers, record what was paid for it, and survey it. Each company sees only its own records. Government land will be a separate app.

There are two apps on one API: a Flutter mobile app for Android and iOS, and an ASP.NET Core MVC web app. Both are for estate staff and their subscribers, and both call the same ASP.NET Core API backed by SQL Server.

| Folder | What it is |
| --- | --- |
| `mobile/` | Flutter mobile app for Android and iOS |
| `src/LandAdmin.Web` | ASP.NET Core MVC web app: estate maps, allotting land, subscribers, payments, paper plans and surveys; calls the API from the server, tokens kept in an encrypted cookie |
| `src/LandAdmin.Api` | ASP.NET Core 10 API: thin HTTP endpoints over the Application use cases |
| `src/LandAdmin.Client` | Typed HTTP client for the API, used by the web app |
| `src/LandAdmin.Application` | Use cases (sign-up, sign-in, tokens, phone codes, tenants, members, audit) and the interfaces they need |
| `src/LandAdmin.Domain` | Entities and rules, no framework dependencies |
| `src/LandAdmin.Infrastructure` | Implements the Application interfaces: EF Core with SQL Server (spatial types through NetTopologySuite), ASP.NET Core Identity, JWT, SMS, migrations, seeding |
| `src/LandAdmin.Contracts` | Request and response types of the API |
| `tests/LandAdmin.Architecture.Tests` | Checks the layer rules below, so a wrong reference fails the build |
| `tests/LandAdmin.Api.Tests` | API integration tests against a real SQL Server 2022 (Testcontainers) |
| `tests/LandAdmin.Web.Tests` | Web app tests: real pages, real API, real SQL Server |

## Architecture (Onion / Clean Architecture)

Dependencies point inward only. The inner layers know nothing about SQL Server, ASP.NET Core or Identity.

```
            ┌──────────────────────────────────────────────┐
            │  Presentation: LandAdmin.Api   LandAdmin.Web │
            │  ┌────────────────────────────────────────┐  │
            │  │  Infrastructure (SQL Server, Identity, │  │
            │  │  JWT, SMS)                             │  │
            │  │  ┌──────────────────────────────────┐  │  │
            │  │  │  Application (use cases, ports)  │  │  │
            │  │  │  ┌────────────────────────────┐  │  │  │
            │  │  │  │  Domain (entities, rules)  │  │  │  │
            │  │  │  └────────────────────────────┘  │  │  │
            │  │  └──────────────────────────────────┘  │  │
            │  └────────────────────────────────────────┘  │
            └──────────────────────────────────────────────┘
```

- **Domain** references nothing of ours.
- **Application** references Domain and Contracts. It declares the ports it needs (`IApplicationDbContext`, `IIdentityService`, `IAccessTokenIssuer`, `ISmsSender`, `ICurrentUser`, `ITenantContext`) and returns `Result` values instead of HTTP responses.
- **Infrastructure** implements those ports. Its adapters are `internal`; only `AddInfrastructure` is public.
- **Api** maps HTTP to use cases. Only `Program.cs`, the composition root, touches Infrastructure.
- **Web** talks to the API only through `LandAdmin.Client`.

`tests/LandAdmin.Architecture.Tests` enforces each rule.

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

The web pages are server-rendered with their own style sheet (`wwwroot/css/site.css`) and small scripts for the maps (`wwwroot/js`). There is no front-end build and nothing is loaded from another site.

In Development the API creates three demo tenants (Oyo State Ministry of Lands, a neutral demo state, and Greenfield Estate under Oyo) and a platform admin, `admin@land-admin.local` / `ChangeMe123`, who administers all three. Greenfield Estate also gets made-up land, subscribers and payments, unless it already has land. The web app shows private estates only. The OpenAPI document is at `/openapi/v1.json`.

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

## Land survey

Staff measure a whole estate, or one plot in it, from the map or the **Survey** tab of the mobile app. A survey left half done stays on the phone and can be carried on. **Find its corners** leads back to each corner with an arrow and a distance; only a receiver with a fixed position says to place the beacon, never phone GPS. Sizes show in plots, acres, hectares and square metres.

- **Equipment.** Phone GPS gives an indicative size. An RTK receiver gives a title-grade one. Any receiver that sends NMEA (GGA and GST, with at least 6 decimals of a minute) works, over classic Bluetooth (Android only), Bluetooth Low Energy or Wi-Fi. The app fetches corrections over NTRIP and passes them to the receiver. Development builds also have a practice receiver.
- **Who.** Survey officers, GIS officers, estate managers and administrators measure. Only a Survey officer signs. The self-service Surveyor role can do neither.
- **Grading.** `TitleGradeRules` in the Domain project holds the limits. The server applies them and works out the area itself; the phone's figures are a preview. **The limits are working values. Have the Surveyor-General or a registered surveyor confirm them before live use.**
- **Clashes.** A survey can't be signed if it overlaps a neighbouring signed boundary, or leaves its parent land, by a strip wider than 10 cm.
- **Coordinates** are WGS 84 and UTM on WGS 84. They are not converted to the Minna datum, because the published conversion is only good to several metres.
- **Plot sizes** belong to each estate. Its administrator manages the list, and picks the standard size, under **Plot sizes** in the web app. A new tenant starts with 60 ft by 120 ft (668.9 m²). An allotment keeps the size it was made with.

The surveyor's licence number is recorded as typed; it is not checked against a register.

## Estate maps

`GET /api/tenant/land/{id}/map` gives a land's boundary and the pieces inside it, in metres on the plan's own grid.

- **Dividing.** Give the plot and road sizes and the open land is laid out in back-to-back rows with roads, up to 3,000 plots at a time. A preview is drawn before anything is saved. It is a planning layout: a licensed surveyor must approve it before corners are pegged.
- **Cutting.** An exact size, such as 300 acres for a farm, is cut from one side of the open land.
- **Where a boundary comes from.** A signed survey counts first, then an adopted paper plan, then the layout.

## Subscribers, allotment and payments

- **Land.** Add a whole land with the size on its title documents, then set out its pieces one at a time or a whole block at once (`POST /api/tenant/land/{id}/layout`). A piece can be in plots, acres, hectares or square metres, so a 500-acre farm is set out the same way as a plot. Roads and open space are set out as `Reserved` and can't be allocated.
- **Allocation.** Reserve one or more pieces for a subscriber, confirm the allotment, or cancel it, which frees the land and keeps the record. A piece is held by one allocation at a time, and two people reserving it at once can't both succeed. Allotting land that isn't fully paid for has to be asked for.
- **Payments.** Money is recorded, never collected online: amount, date, method, reference, payer details, receiving account, and a scan of the teller. A repeated reference or an overpayment is refused unless it is accepted on purpose. Payments are never edited or deleted. An Approver or Administrator voids a wrong one, with the reason.
- **Payment plans.** The price is due at once, or as a first payment and equal monthly ones. What is overdue is worked out from the plan and the payments.
- **My land.** Subscribers sign in with their own account. Once they confirm a phone number, they see the land and payments of every estate that has that number on their record.
- **Who.** Estate managers and administrators sell and record payments. Approvers also see it all. Survey staff see who holds a plot, but not contact details or money.

## Overview, reports and reminders

- **Overview** (web) and **Home** (phone) show the money received this month, what is waiting for the person, and the latest payments. **Everything here** (web) and **More** (phone) list every function the person's role opens.
- **Work waiting** (`GET /api/tenant/work`): reservations that are fully paid, surveys to sign, late subscribers, and land with only a paper plan. Survey staff get no sales figures.
- **Reports** (`GET /api/tenant/sales/report`): money received in each of the last twelve months, how people paid, and how each estate stands. Cancelled payments are left out.
- **Overdue** (`GET /api/tenant/sales/overdue`): who is behind on their plan, and by how many days.
- **Reminders** (`/api/tenant/allocations/{id}/reminder`): the server writes the message. It sends it by SMS at most once a day for each allocation, and refuses while no SMS provider is connected. Until then staff copy the message into their own phone.
- **Search** (`GET /api/tenant/search?q=`): estates, plots, subscribers and payment references from one box. Survey staff find land only.
- **Receipts** are printed from the web app, one for each recorded payment. Their number comes from the payment's id. A cancelled payment has none.

## Paper survey plans

Staff upload a scan or photo (PDF, JPEG or PNG, up to 15 MB; `POST /api/tenant/files`), attach it to a land, and turn it into a boundary in one of three ways:

- the corner **coordinates** listed on the plan
- the **bearings and distances** along its sides, with the closing error reported and spread over the corners (Bowditch)
- **tracing** the corners on the scan, scaled by control points or by one side of known length

The entry can be corrected as often as needed. Nothing is read off the scan automatically. The API points out what looks misread: a poor closing error and the side that could explain it, an area that differs from the printed one, a skewed scan, or a clash with the land around it. Adopting the plan gives the land its boundary and size until it has a signed survey, which always counts first. A paper plan is never title-grade.

Plans on a Minna grid stay on that grid. They are not placed on a map or compared with GPS surveys. The limits in `PlanRules` are working values that a registered surveyor should confirm.

Files are stored in the database (`stored_files`). SQL Server Express and LocalDB hold at most 10 GB, so use a full edition once there are many scans.

## Configuration

| Setting | Notes |
| --- | --- |
| `ConnectionStrings:LandAdmin` | SQL Server 2019 or later (2022 recommended) |
| `Jwt:SigningKey` | At least 32 characters. Use a secret store in production. |
| `Database:MigrateOnStartup` | `true` in Development |
| `Database:SeedDemoTenants` | `true` in Development only |
| `Database:SeedDemoLand` | Made-up land and payments in the demo estate. `true` in Development only |
| `Database:PlatformAdminEmail` / `PlatformAdminPassword` | Creates the first platform admin if missing |

SMS is logged rather than sent until an SMS provider (Termii or Africa's Talking) is connected; the phone confirmation code appears in the API log, and payment reminders can only be copied. An adapter for a real provider should leave `ISmsSender.IsConnected` at its default of `true`.

## Build plan

1. **Foundation** (this): API, tenants, roles, auth, Flutter mobile app and ASP.NET Core web app shells, CI
2. Land records and estate maps: built in the API and the web app
3. Estate allocation (layouts, plots, reservations, allocation with double-sale guard, payment records, paper plans): built in the API and the web app, with printable letters and receipts, reports and reminders; the mobile app has the estate map, allotting, payments, subscribers, overdue reminders, paper plans and my land. Dividing land into plots, typing in a plan's figures, reports, printing, and cancelling a payment or allocation are on the web only. Refunds and moving land to another subscriber are still to come
4. Applications and configurable workflow. Payments are recorded, not collected online
5. GPS and RTK survey (phone GPS, GNSS receiver, NTRIP, surveyor sign-off): built on mobile; the survey plan document is still to come
6. KYC, digital signing, QR verification, pilot

All tenant names in the seed data are demonstration data.
