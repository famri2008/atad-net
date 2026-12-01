# ATAD .NET — Architecture and Security Controls

Demonstration build. It is non-official, uses demo data and has no security accreditation.

## 1. Solution layout (N-Tier)

```
Atad.sln
├─ src/Atad.Domain       Core: entities, enums, pure business rules, DomainException, roles/permissions, abstractions
├─ src/Atad.DataAccess   EF Core DbContext (SQLite | SQL Server), configurations, migrations, repositories,
│                        unit of work, audit interceptor, Identity stores, seed, provider-specific maintenance
├─ src/Atad.Business     Application services, DTOs/inputs + validation, scope (unit hierarchy) checks,
│                        segregation of duties, attachments, backup/restore, audit service
├─ src/Atad.Web          Razor Pages UI, DI composition root, authN/authZ, filters, localization (ar/en, RTL/LTR),
│                        security headers, health checks, rate limiting, Serilog, CLI verbs
└─ tests/Atad.Tests      xUnit: pure rules + full-stack WebApplicationFactory tests (isolated SQLite)
```

Dependency direction is one way: **Web → Business → DataAccess → Domain**. The Domain project references no other project. Business sees DataAccess only through repository and unit-of-work interfaces declared in Domain/Business. EF Core types never reach the UI.

## 2. Mapping: old modules → new layers

The old app was a Node/Express + SQLite single process, with `server/*.ts` modules, a React client and `portable/*.bat`. The table shows what the new solution ports and where each part now lives.

| Old module(s) | Concern | New location |
|---|---|---|
| `db.ts`, `sqlite.ts`, `v12schema.ts`, `v23clean.ts` | Schema, ad-hoc DDL, cleanup | `Atad.DataAccess/AtadDbContext.cs`, `Configurations/EntityConfigurations.cs`, `Migrations/Sqlite`, `Migrations/SqlServer` |
| `v10structure.ts`, `v21scope.ts`, `v20access.ts` | Unit tree, warehouses, locations, top-down visibility, unit grants | Domain `Unit/Warehouse/Location/UnitGrant`; Business `OrganizationService`, `ScopeService`; Web `Pages/Org`, `Pages/Admin/User` (grants) |
| `v10catalog*.ts`, `catalog2.ts`, `v23items.ts`, `ammo.ts`, `ammoref.ts` | Catalogue (NSN = FSC+NIIN), ammunition data (DODIC, hazard division, compatibility group, NEW), shelf-life code, calibration flags | Domain `Item`; Business `CatalogService`; Web `Pages/Catalog` |
| `v10wms.ts`, `v10qty.ts`, `v10issue*.ts`, `v22dic.ts`, `v11numbering.ts` | Balances, receipt/issue/transfer/adjust documents, FEFO, condition codes, DIC, numbering | Domain `StockBalance/Document/DocumentLine`, `Rules/DocumentRules`; Business `DocumentService`; Web `Pages/Stock`, `Pages/Documents/*` |
| `v10replen.ts`, `v10procure.ts` (requisition part), `v11workflow.ts` | Requisition cycle through the formation: submit → approve → fulfil (transfer) → receive | Domain `Requisition/RequisitionLine`; Business `RequisitionService`; Web `Pages/Requisitions/*` |
| `v24shelf.ts` | Shelf-life bands, Type I/II, extension with inspection, certificate and decision | Domain `Rules/ShelfLifeRules`, `LotExtension`; Business `ShelfLifeService`; Web `Pages/ShelfLife/*` |
| `v25calib.ts` | Calibration status bands, records, extensions requiring a certificate, receipt certificates of fitness | Domain `Rules/CalibrationRules`, `Asset/CalibrationRecord/CalibrationExtension/ReceiptCertificate`; Business `CalibrationService`, `DocumentService.AttachCertificateAsync`; Web `Pages/Calibration/*`, `Pages/Documents/Details` |
| `v11accounts.ts`, `v11perms.ts`, `v11acting.ts` | Users, roles, permissions | ASP.NET Core Identity (`AtadUser`), Domain `Security/Roles+Permissions`; Business `UserService`; Web `Pages/Admin/Users`, `Pages/Account/*` |
| `v10control.ts`, audit calls everywhere | Audit trail | Domain `AuditEntry`; DataAccess `AuditSaveChangesInterceptor` (automatic, data-level) + Business `AuditService` (business events); append-only DB triggers |
| `v11home.ts`, `v12metrics.ts` | Dashboard KPIs | Business `DashboardService`; Web `Pages/Index` |
| `portable/BACKUP-DATA.bat`, `RESTORE-DATA.bat`, `START/STOP/DIAGNOSE*.bat` | Operations | Business `BackupService` (online SQLite backup + attachments + SHA-256 manifest + integrity check + retention); Web `Pages/Admin/Backup`; CLI verbs `migrate / backup / restore / create-admin`; `scripts/*.sh|*.bat`; `/health` |
| `deploy/linux`, `deploy/nginx`, `deploy/windows` | Hosting | `deploy/atad.service`, `deploy/nginx-atad.conf`, `deploy/atad.env.sample`, `deploy/appsettings.Production.sample.json` |
| client i18n (ar/en) | Bilingual UI | `Resources/ar.json`, `Resources/en.json`, `JsonStringLocalizer`, `_Layout` sets `lang/dir` and loads the RTL or LTR Bootstrap |

**Not ported in this refactor:** `v13library`, `v14committees`, `v15packs`, `v16mrl`, `v17form`, `v18due`, `v19count` (three-team counts), `v10forecast`, `v10valuation`, `v10repair*`, `v12placard`, `v12whdesign`, `v12locfile`, `v10external`, `v10ency`, `v10exec`, `v11demonumbers`, Excel catalogue import, `v10fuel` (fuel was excluded by earlier decision). The domain model and layering are ready for them, and each one would be added as a new service plus a set of pages.

## 3. Key business rules (enforced in Business/Domain, never only in UI)

- Lot-controlled and serial-controlled items require a lot or serial number on receipt.
- Only conditions A/B/C can be issued. Expired non-ammunition shelf-life stock is blocked from issue. Ammunition follows its own surveillance programme and is not blocked by shelf-life rules.
- FEFO: the oldest valid lot is used automatically. Choosing a newer lot requires a written reason, which is stored on the document.
- Segregation of duties: a user cannot post or approve a document, requisition or extension that they created themselves (admin excepted). Requisition-generated transfers are the exception.
- Shelf-life extension rules:
  - Type II codes only (numeric 1–9 or X).
  - Opened packages cannot be extended.
  - A passing inspection must be recorded before a decision.
  - Approval updates the effective expiry date.
- Calibration rules:
  - Bands: red for overdue, failed or no record; orange when due within N days; green when valid.
  - An extension is limited to a configured maximum number of days.
  - An extension needs a certificate before it can be approved.
- Every query and mutation is limited to the user's warehouses. Visibility runs top-down through the unit tree, plus any explicit grants from an administrator.
- Stock balances carry an optimistic concurrency token. Posting runs inside a transaction.

## 4. Security controls

| Area | Control | Where |
|---|---|---|
| Authentication | ASP.NET Core Identity with PBKDF2-HMAC-SHA512 at 210,000 iterations. Passwords need ≥ 12 characters, upper, lower, digit, symbol and 6 unique characters. Lockout after 5 failures for 15 minutes. Generic login error. Security stamp revalidated every minute (disable or reset takes effect quickly). The bootstrap admin must change the password. | `Program.cs`, `MustChangePasswordFilter`, `Pages/Account/*` |
| Brute force | Login rate limit per IP (`Security:LoginAttemptsPerMinute`, default 10) plus Identity lockout | `Program.cs` |
| Authorization | Fallback policy = authenticated user, so pages are deny-by-default. Permission policies `perm:<code>` are resolved from the role. Unknown roles or permissions are denied (fail closed). Admin pages are authorised per page. Business services re-check permission, scope and SoD (defence in depth). | `PermissionPolicyProvider`, `PermissionHandler`, `Domain/Security`, Business services |
| Input validation | DataAnnotations on inputs plus server-side checks in services (lengths, ranges, allow-listed condition codes and cultures). Localized messages. | Business input records and `Guard` (`Atad.Business/Common`), `AtadPage.Run` |
| Files | Extension allow-list (pdf/png/jpg/jpeg). Magic-byte check that content matches the type. Size limit (`Atad:MaxUploadBytes`, Kestrel 12 MB). Stored under random GUID names outside wwwroot with a SHA-256 hash. Client file names are sanitised and served only as `Content-Disposition: attachment` after a scope check. Backup download names are validated against the backups folder (no traversal). | `AttachmentService`, `BackupService.PathOf`, `/files/{id}` |
| Injection | EF Core LINQ only, with no string-concatenated SQL. The only raw SQL is constant DDL in migrations and parameterless pragmas. Razor auto-encodes all output (the encoder allows Arabic letters but still escapes markup characters). No `Html.Raw` on user data. `System.Text.Json` only, with no polymorphic or unsafe deserialization. | DataAccess, Pages |
| CSRF | Antiforgery on every POST (Razor Pages default) with an HttpOnly, SameSite=Strict cookie | `Program.cs` |
| Transport | `Security:RequireHttps=true` (production): HTTPS redirection, HSTS for 365 days, cookies `Secure=Always`. With `false` (portable demo) the app refuses to bind to any non-loopback address. | `Program.cs` |
| Cookies | `atad.auth` and `atad.xsrf`: HttpOnly, SameSite=Strict, Secure (when HTTPS). 60-minute sliding expiry. Data-protection keys persisted under `data/keys`. | `Program.cs` |
| Headers | `Content-Security-Policy` (`default-src 'self'`, no inline script or style, `frame-ancestors 'none'`), `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`, `Permissions-Policy`, COOP/CORP, `Cache-Control: no-store` for pages. Server header removed. | `SecurityHeadersMiddleware` |
| CORS | No CORS policy is registered, so cross-origin browser calls are refused (same-origin only). `AllowedHosts` is restricted. | `appsettings.json` |
| Reverse proxy | `X-Forwarded-*` is honoured only from the addresses in `Security:TrustedProxies` | `Program.cs` |
| Secrets | No secrets in source. Use User Secrets (Development) or `ATAD_` environment variables. Initial passwords are random when not supplied and written once to `data/initial-credentials.txt` (delete after first sign-in). | `Program.cs`, `DatabaseInitializer` |
| Errors | Global exception handler shows a generic localized page with a trace id. Full details go to the structured logs (Serilog compact JSON, console plus rolling file `data/logs`). Domain errors map to 400/403/404/409. | `/Error`, `/Status`, `DomainExceptionMiddleware` |
| Audit | Logins, failures, lockouts, password changes, authorization denials, every data insert/update/delete (column names only, sensitive columns excluded), business events (post, approve, extend, certificate), backup create/download/restore. The table is append-only, enforced by DB triggers. | `AuditSaveChangesInterceptor`, `AuditService`, `AuditingAuthorizationResultHandler`, migrations |
| Health | `/health` (anonymous) returns only `{"status":...}`. It checks DB connectivity and free disk space. | `Infrastructure/Security.cs` |

## 5. Data, backup and restore

- **SQLite** (default, portable): `data/atad.db` (WAL). An online backup copies the database (SQLite backup API) and the `attachments/` folder into `data/backups/atad-YYYYMMDD-HHMMSS.zip`, together with `manifest.json` (SHA-256 per file). Retention follows `Atad:BackupRetention`. Restore works like this:
  1. Validates the zip (no traversal, size limits, hashes, `PRAGMA integrity_check`).
  2. Takes an automatic pre-restore backup.
  3. Swaps the files.
  4. Runs migrations, so an older backup is brought up to the current schema.
- **SQL Server**: the same code and migrations (`Storage:Provider=SqlServer`). Backups use native SQL Server tooling (`BACKUP DATABASE`, Agent jobs). The in-app backup page reports that file backup is not available for this provider. Attachments still live in `DataDirectory/attachments` and must be included in the file-system backup.
