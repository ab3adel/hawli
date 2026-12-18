# E06-T01: User Reports & Platform Issues Management

- **Task ID**: `E06-T01`
- **Epic**: `EPIC-06` — Moderation, Charity Approval & Analytics
- **Status**: `implemented`
- **Depends On**: `E02-T01`, `E04-T01`
- **Target**: `Admin & Reporting Service` (`reports`, `issues`, `admin_audit_logs`)
- **PRD / HLD Refs**: PRD `FR-ADM-01`, `FR-ADM-02`, `FR-ADM-07`, `FR-ADM-08`, HLD §3.5, §6.1, §7

## Summary
Allow registered users to submit structured reports (against posts, comments, or users) and technical/platform issues, and provide Admin endpoints to list, filter, inspect, and resolve or dismiss reports and issues with audit logging.

## High-Level Acceptance Criteria
- Registered users can create reports (`Post`, `Comment`, `User`) and platform issues.
- Admins can filter reports and issues by status (`Open`, `InReview`, `Resolved`, `Dismissed`), record resolution notes, and emit `report.resolved` via Outbox.
- Resolution actions record entries in `admin_audit_logs`.

---

## Implementation Plan

### 1. Affected Projects & Files
- **Modify**: `src/Services/AdminService/Hawli.AdminService/Hawli.AdminService.csproj` — add `Microsoft.AspNetCore.Authentication.JwtBearer` and `Microsoft.EntityFrameworkCore.Design`.
- **Create**: `src/Services/AdminService/Hawli.AdminService/Domain/AdminEntities.cs` — `Report`, `Issue`, `AdminAuditLog`, and status/action/target constants.
- **Create**: `src/Services/AdminService/Hawli.AdminService/Persistence/AdminDbContext.cs` — maps `reports`, `issues`, `admin_audit_logs`, and `outbox_messages`.
- **Create**: `src/Services/AdminService/Hawli.AdminService/ReportsAndIssues/` — `ReportIssueDtos.cs`, `ReportIssueService.cs` (create report/issue, admin list/filter, resolve/dismiss report with audit log + `ReportResolvedEvent` outbox, resolve issue with audit log).
- **Create**: `src/Services/AdminService/Hawli.AdminService/Controllers/ReportsAndIssuesController.cs` — `POST /api/reports`, `POST /api/issues`, `GET /api/admin/reports`, `POST /api/admin/reports/{id}/resolve`, `GET /api/admin/issues`, `POST /api/admin/issues/{id}/resolve`.
- **Modify**: `src/Services/AdminService/Hawli.AdminService/Program.cs` & `appsettings.json` — wire `AdminDbContext`, JWT auth (`Admin` role enforcement), `AddHawliMessaging`, `AddHawliOutboxPublisher<AdminDbContext>()`, and `ReportIssueService`.
- **Create**: `tests/Hawli.AdminService.Tests/` — xUnit tests for report/issue creation, filtering, resolution, `admin_audit_logs`, and `ReportResolvedEvent` outbox staging.
- **Modify**: `Hawli.sln` — add `Hawli.AdminService.Tests`.

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `reports`, `issues`, `admin_audit_logs` (Owner: `Admin & Reporting Service`), `outbox_messages`.
- **Read-Only Tables Queried**: `None`
- **Migrations / Indexes**:
  - `reports`: `INDEX(status, created_at DESC)`, `INDEX(target_type, target_id)`.
  - `issues`: `INDEX(status, created_at DESC)`.

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints**:
  - `POST /api/reports` (Auth: `User`)
  - `POST /api/issues` (Auth: `User`)
  - `GET /api/admin/reports` (Auth: `Admin`)
  - `POST /api/admin/reports/{id}/resolve` (Auth: `Admin`)
  - `GET /api/admin/issues` (Auth: `Admin`)
  - `POST /api/admin/issues/{id}/resolve` (Auth: `Admin`)
- **RabbitMQ Commands / Events**:
  - Publishes: `hawli.events` -> `report.resolved` (`ReportResolvedEvent`) (Outbox: `Yes`)
  - Consumes: `None`

### 4. Execution Steps
1. Update `Hawli.AdminService.csproj` and create `AdminEntities.cs` and `AdminDbContext.cs`.
2. Implement `ReportIssueService` and `ReportsAndIssuesController`.
3. Wire DI, JWT auth, and `OutboxPublisherWorker<AdminDbContext>` in `Program.cs` and `appsettings.json`.
4. Create `tests/Hawli.AdminService.Tests`, add to `Hawli.sln`, restore, build, and run `dotnet test Hawli.sln`.

### 5. Verification Plan
- Build check: `dotnet build Hawli.sln --no-restore`
- Automated tests: `dotnet test Hawli.sln --no-build`
- Acceptance criteria check: Verify report/issue creation, admin filtering, audit log recording, and `ReportResolvedEvent` outbox staging.

---

## Implementation Summary

- **Completed On**: `2026-12-06`
- **Key Changes Delivered**:
  - Added `Report`, `Issue`, `AdminAuditLog` entities and mapped `reports`, `issues`, `admin_audit_logs`, and `outbox_messages` in `AdminDbContext`.
  - Implemented `ReportIssueService` and `ReportsAndIssuesController` (`POST /api/reports`, `POST /api/issues`, `GET /api/admin/reports`, `POST /api/admin/reports/{id}/resolve`, `GET /api/admin/issues`, `POST /api/admin/issues/{id}/resolve`).
  - Recorded immutable `admin_audit_logs` on resolution and staged `ReportResolvedEvent` (`report.resolved`) to `outbox_messages` with `OutboxPublisherWorker<AdminDbContext>`.
  - Added `tests/Hawli.AdminService.Tests` (`ReportsAndIssuesTests`).
- **Files Created / Modified**:
  - `src/Services/AdminService/Hawli.AdminService/{Hawli.AdminService.csproj,Program.cs,appsettings.json}`
  - `src/Services/AdminService/Hawli.AdminService/Domain/AdminEntities.cs`
  - `src/Services/AdminService/Hawli.AdminService/Persistence/AdminDbContext.cs`
  - `src/Services/AdminService/Hawli.AdminService/ReportsAndIssues/{ReportIssueDtos,ReportIssueService}.cs`
  - `src/Services/AdminService/Hawli.AdminService/Controllers/ReportsAndIssuesController.cs`
  - `tests/Hawli.AdminService.Tests/{Hawli.AdminService.Tests.csproj,ReportsAndIssuesTests.cs}`
  - `Hawli.sln`
- **Verification Results**:
  - Build & Tests: `dotnet test Hawli.sln` -> 52 passed, 0 failed across all 6 test assemblies
  - Notes / Follow-Ups: Ready for `E06-T02` (Admin Charity Verification & Moderation).
