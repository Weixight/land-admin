# Land Administration Platform

An app for a private estate company. The company keeps a map of its land, divides it into plots or farm parcels, allots it to subscribers, records what was paid for it, and surveys it. **One installation serves one company**, with its own database, so each company that asks for the app gets its own (see [Set it up for a company](#set-it-up-for-a-company)). Government land will be a separate app.

There are two apps on one API: a Flutter mobile app for Android and iOS, and an ASP.NET Core MVC web app. Both are for estate staff and their subscribers, and both call the same ASP.NET Core API backed by SQL Server.

| Folder | What it is |
| --- | --- |
| `mobile/` | Flutter mobile app for Android and iOS |
| `src/LandAdmin.Web` | ASP.NET Core MVC web app: estate maps, allotting land, subscribers, payments, paper plans and surveys; calls the API from the server, tokens kept in an encrypted cookie |
| `src/LandAdmin.Api` | ASP.NET Core 10 API: thin HTTP endpoints over the Application use cases |
| `src/LandAdmin.Client` | Typed HTTP client for the API, used by the web app |
| `src/LandAdmin.Application` | Use cases (sign-up, sign-in, tokens, phone codes, the company, its staff, audit) and the interfaces they need |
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
- **Application** references Domain and Contracts. It declares the ports it needs (`IApplicationDbContext`, `IIdentityService`, `IAccessTokenIssuer`, `ISmsSender`, `ICurrentUser`) and returns `Result` values instead of HTTP responses.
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

In Development the API fills an empty database with a made-up company, Greenfield Estate, its administrator `admin@land-admin.local` / `ChangeMe123`, and made-up land, subscribers and payments. To try the first-time setup instead, set `Database:SeedDemoCompany` to `false` and give the connection string another database name. The OpenAPI document is at `/openapi/v1.json`.

The mobile app finds the API at `http://10.0.2.2:5129/` on the Android emulator and `http://localhost:5129/` elsewhere. Point it at another server with `--dart-define=API_BASE_URL=https://api.example.org/`. The web app reads the API address from `Api:BaseUrl`.

```bash
dotnet test LandAdmin.sln               # needs Docker running
cd mobile && flutter test
```

## Set it up for a company

Each company gets its own database, API, web app and phone app build. Nothing is shared between two companies.

1. Create an empty SQL Server database and a login that owns it.
2. Install `LandAdmin.Api` and give it these settings, as environment variables or from a secret store:

   | Setting | Value |
   | --- | --- |
   | `ConnectionStrings__LandAdmin` | the company's own database |
   | `Jwt__SigningKey` | a new random text of at least 32 characters. Never reuse one from another company: a sign-in from one would be accepted by the other |
   | `Setup__Code` | a code you make up, for step 4 |
   | `Database__MigrateOnStartup` | `true`, so the API creates and updates its own tables |

3. Install `LandAdmin.Web` with `Api__BaseUrl` set to the address of that API. Serve both over HTTPS.
4. Open the web app. It asks for the setup code, the company's name and the first administrator's details. This works once. Until it is done nobody can create an account.
5. Build the phone app for that API: `flutter build apk --dart-define=API_BASE_URL=https://api.example.com/`.

The administrator then gives staff their roles under **Team and roles**, sets the plot sizes, and can change the company's name under **Company details**.

### How it is kept to one company

- The `companies` table can hold one row; the database refuses a second.
- Roles are held in `company_memberships`. Citizen, LandOwner, Surveyor and Lawyer are self-service; staff roles are given by an Administrator.
- Changes to the company, roles and records are written to the append-only audit trail.
- If several companies must share one installation later, `Company` and `CompanyMembership` are where that starts: the records would need a company id and a filter on it.

### Upgrading a database from the multi-company version

The `SingleCompany` migration runs with the others. **Back up the database first: it can't be undone.**

- The company in use keeps all its land, subscribers, payments, files, staff and activity log. The sample government organisations are removed if they are empty.
- If two or more organisations are in use, the upgrade stops with a message and changes nothing. Give each its own database first.
- Update the API, the web app and the phone app together. The addresses under `/api/tenant/` are now under `/api/`, and the `X-Tenant` header is gone.

## Land survey

Staff measure a whole estate, or one plot in it, from the map or the **Survey** tab of the mobile app. A survey left half done stays on the phone and can be carried on. **Find its corners** leads back to each corner with an arrow and a distance; only a receiver with a fixed position says to place the beacon, never phone GPS. Sizes show in plots, acres, hectares and square metres.

- **Equipment.** Phone GPS gives an indicative size. An RTK receiver gives a title-grade one. Any receiver that sends NMEA (GGA and GST, with at least 6 decimals of a minute) works, over classic Bluetooth (Android only), Bluetooth Low Energy or Wi-Fi. The app fetches corrections over NTRIP and passes them to the receiver. Development builds also have a practice receiver.
- **Who.** Survey officers, GIS officers, estate managers and administrators measure. Only a Survey officer signs. The self-service Surveyor role can do neither.
- **Grading.** `TitleGradeRules` in the Domain project holds the limits. The server applies them and works out the area itself; the phone's figures are a preview. **The limits are working values. Have the Surveyor-General or a registered surveyor confirm them before live use.**
- **Clashes.** A survey can't be signed if it overlaps a neighbouring signed boundary, or leaves its parent land, by a strip wider than 10 cm.
- **Coordinates** are WGS 84 and UTM on WGS 84. They are not converted to the Minna datum, because the published conversion is only good to several metres.
- **Plot sizes** belong to the company. An administrator manages the list, and picks the standard size, under **Plot sizes** in the web app. A new company starts with 60 ft by 120 ft (668.9 m²). An allotment keeps the size it was made with.

The surveyor's licence number is recorded as typed; it is not checked against a register.

## Estate maps

`GET /api/land/{id}/map` gives a land's boundary and the pieces inside it, in metres on the plan's own grid.

- **Dividing.** Give the plot and road sizes and the open land is laid out in back-to-back rows with roads, up to 3,000 plots at a time. A preview is drawn before anything is saved. It is a planning layout: a licensed surveyor must approve it before corners are pegged.
- **Cutting.** An exact size, such as 300 acres for a farm, is cut from one side of the open land.
- **Where a boundary comes from.** A signed survey counts first, then an adopted paper plan, then the layout.

## Subscribers, allotment and payments

- **Land.** Add a whole land with the size on its title documents, then set out its pieces one at a time or a whole block at once (`POST /api/land/{id}/layout`). A piece can be in plots, acres, hectares or square metres, so a 500-acre farm is set out the same way as a plot. Roads and open space are set out as `Reserved` and can't be allocated.
- **Allocation.** Reserve one or more pieces for a subscriber, confirm the allotment, or cancel it, which frees the land and keeps the record. A piece is held by one allocation at a time, and two people reserving it at once can't both succeed. Allotting land that isn't fully paid for has to be asked for.
- **Payments.** Money is recorded, never collected online: amount, date, method, reference, payer details, receiving account, and a scan of the teller. A repeated reference or an overpayment is refused unless it is accepted on purpose. Payments are never edited or deleted. An Approver or Administrator voids a wrong one, with the reason.
- **Payment plans.** The price is due at once, or as a first payment and equal monthly ones. What is overdue is worked out from the plan and the payments.
- **Realtors.** See [Realtors and commission](#realtors-and-commission).
- **My land.** Subscribers sign in with their own account. Once they confirm a phone number, they see the land and payments the company has recorded under that number.
- **Who.** Estate managers and administrators sell and record payments. Approvers also see it all. Survey staff see who holds a plot, but not contact details or money.

## Realtors and commission

A realtor brings a buyer and is paid a percentage of the price. They are kept under **Realtors** and need no account in the app.

- **Rate.** The rate agreed for the sale, or else the realtor's own, or else the company's usual one (10% to start with). An Administrator changes the usual one under **Realtors**. A sale keeps the terms it was made with.
- **When it is earned.** Either a share of each payment as the subscriber makes it (the setting to start with), or all of it once the land is fully paid for. It is worked out from the payments each time, so cancelling a payment takes its commission back.
- **Payouts.** Commission paid to a realtor is recorded, never sent, for one sale or several at once. More than is owed is refused unless it is marked as an advance. An Approver or Administrator cancels a wrong one, with the reason.
- **Cancelled sales** earn nothing. What was already paid on them shows as paid beyond what was earned, and is not taken off what is owed on other sales.
- **Who.** Estate managers and administrators add realtors, name them on sales and record payouts (web only). Approvers see it all. Survey staff and subscribers see none of it.

Withholding tax on commission is not worked out. Amounts are before any deduction.

## Overview, reports and reminders

- **Overview** (web) and **Home** (phone) show the money received this month, what is waiting for the person, and the latest payments. **Everything here** (web) and **More** (phone) list every function the person's role opens.
- **Work waiting** (`GET /api/work`): reservations that are fully paid, surveys to sign, late subscribers, and land with only a paper plan. Survey staff get no sales figures.
- **Reports** (`GET /api/sales/report`): money received in each of the last twelve months, how people paid, and how each estate stands. Cancelled payments are left out.
- **Overdue** (`GET /api/sales/overdue`): who is behind on their plan, and by how many days.
- **Reminders** (`/api/allocations/{id}/reminder`): the server writes the message. It sends it by SMS at most once a day for each allocation, and refuses while no SMS provider is connected. Until then staff copy the message into their own phone.
- **Search** (`GET /api/search?q=`): estates, plots, subscribers, realtors and payment references from one box. Survey staff find land only.
- **Receipts** are printed from the web app, one for each recorded payment. Their number comes from the payment's id. A cancelled payment has none.

## Paper survey plans

Staff upload a scan or photo (PDF, JPEG or PNG, up to 15 MB; `POST /api/files`), attach it to a land, and turn it into a boundary in one of three ways:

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
| `Setup:Code` | Asked for when the company is first set up. Required outside Development |
| `Database:SeedDemoCompany` | Fills an empty database with a made-up company. `true` in Development only |
| `Database:SeedDemoLand` | Made-up land and payments for that company. `true` in Development only |
| `Database:DemoAdminEmail` / `DemoAdminPassword` | The made-up company's administrator |

SMS is logged rather than sent until an SMS provider (Termii or Africa's Talking) is connected; the phone confirmation code appears in the API log, and payment reminders can only be copied. An adapter for a real provider should leave `ISmsSender.IsConnected` at its default of `true`.

## Build plan

1. **Foundation** (this): API, company setup, roles, auth, Flutter mobile app and ASP.NET Core web app shells, CI
2. Land records and estate maps: built in the API and the web app
3. Estate allocation (layouts, plots, reservations, allocation with double-sale guard, payment records, paper plans): built in the API and the web app, with printable letters and receipts, reports and reminders; the mobile app has the estate map, allotting, payments, subscribers, realtors, overdue reminders, paper plans and my land. Dividing land into plots, typing in a plan's figures, recording commission payouts, reports, printing, and cancelling a payment or allocation are on the web only. Refunds and moving land to another subscriber are still to come
4. Applications and configurable workflow. Payments are recorded, not collected online
5. GPS and RTK survey (phone GPS, GNSS receiver, NTRIP, surveyor sign-off): built on mobile; the survey plan document is still to come
6. KYC, digital signing, QR verification, pilot

All names in the seed data are made up.
