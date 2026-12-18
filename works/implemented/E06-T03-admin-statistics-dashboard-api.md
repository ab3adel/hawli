# E06-T03: Admin Statistics Dashboard API

- **Task ID**: `E06-T03`
- **Epic**: `EPIC-06` — Moderation, Charity Approval & Analytics
- **Status**: `implemented`
- **Depends On**: `E05-T02`, `E06-T02`
- **Target**: `Admin & Reporting Service` (read-only queries over shared PostgreSQL)
- **PRD / HLD Refs**: PRD `FR-ADM-03`, HLD §3.5, §6.2, §7

## Summary
Implement read-optimized statistics and audit-log query endpoints in `Admin & Reporting Service` over the shared PostgreSQL database to power the Admin Dashboard.

## High-Level Acceptance Criteria
- `GET /api/admin/dashboard` returns counts of Individual users, Verified vs. Pending Charities, Banned users, posts by lifecycle status and implicit category (`Uncategorized` included), donation volume/count split by Registered vs. Guest donors, and open vs. resolved reports/issues.
- Time-series summary metrics and paginated `admin_audit_logs` queries perform efficiently using indexed read-only queries.

---

## Implementation Plan

### 1. Affected Projects & Files
- **Modify**: `src/Services/AdminService/Hawli.AdminService/Domain/AdminEntities.cs` — add `Category` to `AdminPostReadModel` and add `AdminDonationReadModel`.
- **Modify**: `src/Services/AdminService/Hawli.AdminService/Persistence/AdminDbContext.cs` — map `AdminPostReadModel.Category` and `AdminDonationReadModel` (`donations`, excluded from migrations).
- **Create**: `src/Services/AdminService/Hawli.AdminService/Dashboard/` — `DashboardDtos.cs` and `DashboardService.cs` (aggregating user counts, post status/category breakdowns, registered vs. guest donation totals, daily time-series, and open/resolved report/issue counts).
- **Create**: `src/Services/AdminService/Hawli.AdminService/Controllers/AdminDashboardController.cs` — `GET /api/admin/dashboard` (`Admin` role).
- **Modify**: `src/Services/AdminService/Hawli.AdminService/Program.cs` — register `DashboardService`.
- **Create**: `tests/Hawli.AdminService.Tests/DashboardServiceTests.cs` — xUnit tests verifying all dashboard metrics, `Uncategorized` grouping, registered vs. guest donation split, and daily time-series aggregation.

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `None` (read-only analytics).
- **Read-Only Tables Queried**: `users`, `posts`, `donations`, `reports`, `issues`, `admin_audit_logs`.
- **Migrations / Indexes**: `N/A`

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints**:
  - `GET /api/admin/dashboard?days=30` (Auth: `Admin`)
- **RabbitMQ Commands / Events**: `None`

### 4. Execution Steps
1. Extend `AdminEntities.cs` and `AdminDbContext.cs` with `Category` and `AdminDonationReadModel`.
2. Implement `DashboardService` and `AdminDashboardController`.
3. Register `DashboardService` in `Program.cs`.
4. Add unit tests in `DashboardServiceTests.cs` and run `dotnet test Hawli.sln`.

### 5. Verification Plan
- Build check: `dotnet build Hawli.sln --no-restore`
- Automated tests: `dotnet test Hawli.sln --no-build`
- Acceptance criteria check: Verify user/charity/ban counts, post status & category counts, registered vs. guest donation split, daily time-series, and open/resolved report/issue counts.

---

## Implementation Summary

- **Completed On**: `2026-12-06`
- **Key Changes Delivered**:
  - Extended `AdminPostReadModel` (`Category`) and added `AdminDonationReadModel` (`donations`) in `AdminDbContext`.
  - Implemented `DashboardService` and `AdminDashboardController` (`GET /api/admin/dashboard?days=30`) returning user/charity/ban counts, post status and category breakdowns (including `Uncategorized`), registered vs. guest donation totals + daily time-series, and open vs. resolved report/issue counts.
  - Added `DashboardServiceTests` to `Hawli.AdminService.Tests`.
- **Files Created / Modified**:
  - `src/Services/AdminService/Hawli.AdminService/Domain/AdminEntities.cs`
  - `src/Services/AdminService/Hawli.AdminService/Persistence/AdminDbContext.cs`
  - `src/Services/AdminService/Hawli.AdminService/Dashboard/{DashboardDtos,DashboardService}.cs`
  - `src/Services/AdminService/Hawli.AdminService/Controllers/AdminDashboardController.cs`
  - `src/Services/AdminService/Hawli.AdminService/Program.cs`
  - `tests/Hawli.AdminService.Tests/DashboardServiceTests.cs`
- **Verification Results**:
  - Build & Tests: `dotnet test Hawli.sln` -> 55 passed, 0 failed across all 6 test assemblies
  - Notes / Follow-Ups: EPIC-06 (`Admin & Reporting Service`) is complete. Ready for `E07-T01` (`Notification Service`).
