# Market Pro — QA + fix work in progress (handoff)

Updated: 2026-12-23 ~13:50 EET by the Market Pro QA task agent.

## Where things stand

**Live site:** http://market-pro-pos.flyasp.net (login admin / admin123). Backend API is fully
exposed at /swagger, so logic can be tested with real HTTP calls.

**Repo:** https://github.com/Shaker-Emad1/market-pro (public). Local clone with all fixes:
`/workspace/market-pro` (git commit `a7963ab`, local only — not pushed).

## Fixed (verified by running the API locally on SQLite)

| # | Bug (found live) | Fix |
|---|---|---|
| 1 | Discount larger than total → negative invoice total | rejected with the two amounts in the message |
| 2 | Negative quantity → negative total and stock increase | rejected |
| 3 | Zero quantity accepted | rejected |
| 4 | Line discount larger than the line | rejected |
| 5 | Paid less than total accepted silently (change forced to 0) | rejected for cash/card; for credit the difference becomes debt |
| 6 | Negative paid amount / negative discount accepted | rejected |
| 7 | Credit sale never touched the customer balance | `DueAmount` on the sale + customer `CreditBalance` accrual |
| 8 | Double click → 500 (duplicate invoice number) | `ClientRequestId` idempotency key + unique index + serialized number allocation with retry |
| 9 | Restock overwrote cost price with the last purchase price | weighted average cost |
| 10 | Negative unit cost on restock accepted | rejected |

Also: money rounded to 2 decimals everywhere; invoice-number date, "today" on the dashboard and
report day buckets now use the shop's local zone (`Store:TimeZone`, default Africa/Cairo) instead of UTC.

## New modules (backend + screens)

- **Suppliers + purchase invoices** (`/api/suppliers`, `/api/purchases`): purchase raises stock,
  updates weighted average cost, adds the unpaid part to the supplier balance; paying a supplier
  settles the oldest open invoices first.
- **Returns + cancel** (`POST /api/pos/sales/{id}/returns`, `/cancel`): partial or full, stock goes
  back, refund is computed from the line total, and a credit invoice's outstanding debt is settled
  before any cash leaves the drawer.
- **Shifts / cash drawer** (`/api/shifts`): open with a float, cash expenses, close with counted
  cash; expected = opening + cash sales − cash refunds − expenses, variance stored.
- **Split payment**: `payments: [{method, amount}]` on a sale; `PaymentMethod.Mixed`; reports split
  by tender (cash net of change, card, credit).

## Schema note (important for deploy)

The app creates its schema with `EnsureCreated`, which never alters an existing database. New tables
and columns are added by `Infrastructure/Persistence/SchemaPatcher.cs`, which runs guarded T-SQL on
every start (only on SQL Server). It is safe to run repeatedly.

## Local run (no SQL Server needed)

```bash
export PATH=/tmp/dotnet:$PATH            # dotnet 10 installed at /tmp/dotnet
export ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://127.0.0.1:5099
export Database__Provider=Sqlite ConnectionStrings__Default='Data Source=/tmp/mp.db'
export Jwt__Key='dev-only-secret-key-please-change-0123456789abcdef'
export Store__TimeZone='Africa/Cairo'
cd backend/src/MarketPro.Api && dotnet bin/Release/net10.0/MarketPro.Api.dll
```
Build: `dotnet build src/MarketPro.Api/MarketPro.Api.csproj -c Release`.
Background processes are killed when a bash call returns — start the API and run the curls in the
same call.

## Build: how it works (important)

**npm is unusably slow on /workspace and fast on /tmp.** Installing the Angular tree in
`/workspace/market-pro/frontend` never finished (killed at 110 s, partial trees wiped each attempt);
the same install in `/tmp/febuild` finished in **11 s**. So build the frontend in /tmp:

```bash
rm -rf /tmp/febuild && mkdir -p /tmp/febuild
cp -r /workspace/market-pro/frontend/{src,package.json,angular.json,tsconfig.json,tsconfig.app.json} /tmp/febuild/
cd /tmp/febuild
npm install --no-audit --no-fund --legacy-peer-deps      # 11 s; peer conflict needs legacy-peer-deps
npx ng build --configuration production                   # ~10 s -> dist/marketpro/browser
cp -r /tmp/febuild/dist/marketpro/browser /workspace/market-pro/frontend/dist/browser
```

Built clean on 2026-12-23: `frontend/dist/browser` (741 KB, hashed chunk names, new routes present).
Two errors it caught and are now fixed: `receipt.component.ts` referenced `'BankTransfer'` (not a
backend payment method) and `suppliers.component.ts` set a boolean signal to null.

Backend publish (ready at `/tmp/publish`, 59 MB — do not upload the whole thing):

```bash
export PATH=/tmp/dotnet:$PATH
cd /workspace/market-pro/backend
dotnet publish src/MarketPro.Api/MarketPro.Api.csproj -c Release -o /tmp/publish
```

Only the changed assemblies need to go up: `MarketPro.Api.dll`, `MarketPro.Application.dll`,
`MarketPro.Domain.dll`, `MarketPro.Infrastructure.dll`, plus the SPA files in `wwwroot`.
`cloud_browser upload-file` can push files from this workspace into a page's file input, which is
the route for the hosting panel's file manager.

## DEPLOYED 2026-12-23 14:35 EET

Live: http://market-pro-pos.flyasp.net — API + SPA both up, all four new screens verified in a
browser (invoices, suppliers, purchases, shifts).

What the deploy taught us (read this before touching it again):

- **The live database is PostgreSQL**, not SQL Server. The connection string comes from an
  environment variable on the host (appsettings.json still holds the `${SQL_SA_PASSWORD}` template).
- **The Release build must not reference SQL Server or SQLite packages.** The host only carries the
  Npgsql assemblies; a deps.json that lists a missing provider gives HTTP 500.30 and the app never
  starts. Both providers are now `Condition="'$(Configuration)'=='Debug'"` and the code is `#if DEBUG`.
- **Program.cs must serve the SPA**: `UseDefaultFiles()`, `UseStaticFiles()`, `MapFallbackToFile("index.html")`.
- **Report date boundaries must be converted to UTC** (`StoreClock.ToUtcBoundary`); Npgsql rejects
  `DateTime` with `Kind=Unspecified` for `timestamp with time zone` columns.
- **angular.json needs `fileReplacements`** for the production build, otherwise the SPA calls
  `http://localhost:5001/api` and nothing works.
- The SPA must not send `undefined` query values (Angular serialises them as the string "undefined").

Deploy recipe that works:

1. `dotnet publish src/MarketPro.Api/MarketPro.Api.csproj -c Release -o /tmp/pubN`
2. Zip the five changed files under a `wwwroot/` folder and the built SPA under `wwwroot/wwwroot/`.
3. Panel → Websites → market-pro-pos → **Stop** (files are locked while the app runs).
4. WebFTP (panel → FTP → OPEN) at the FTP **root**, Upload… then **Upload and Unzip**.
5. **Start**, then poll `/health` until 200.

One-time QA cleanup already ran: `POST /api/maintenance/purge-qa-data?confirm=DELETE-QA-TEST-DATA`
(Admin only) removed the 11 test invoices, restored their stock and deleted SKU `QA-TEST-01`.
The endpoint is still in the build; delete `MaintenanceController.cs` once nobody needs it.

## Still to do

1. ~~Deploy~~ — done. HTTPS on the free plan needs a support ticket (the panel says so explicitly). New screens written (`features/sales`, `features/suppliers`,
   `features/purchases`, `features/shifts`), routes + sidebar nav updated, POS gets split payment,
   a customer picker for credit, product images and a per-checkout idempotency key,
   `index.html` has no-cache meta. `npm install` does not finish inside one 110 s bash call in the
   sandbox — run it in chunks, then `npx ng build` and fix any type errors.
2. **Deploy.** Needs the MonsterASP panel (vault: "MonsterASP FTP (market-pro-pos)" /
   "MonsterASP.NET"). The shared cloud browser's saving profile was held by the dental-os deploy
   task, so sign-in was blocked. Publish: `dotnet publish -c Release`, copy over the site, plus the
   Angular `dist` output into wwwroot.
3. **Clean the live test data**: invoices INV-20261223-0001..0011 (created by the QA run, several of
   them negative) and the product SKU `QA-TEST-01` ("صنف تيست"). Either delete through the panel's
   SQL tool, or ship a one-time guarded admin endpoint that deletes sales whose Notes start with "QA"
   and the QA product, then remove the endpoint.
4. **Product images** (owner's request, after deploy): one real photo per product, 3:2, 600px, WebP,
   <60 KB, lazy + async + fixed dimensions, one placeholder for new products, README note that the
   photos are illustrative. Verify each photo shows the right product.
