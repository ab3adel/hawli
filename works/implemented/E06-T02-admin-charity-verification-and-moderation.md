# E06-T02: Admin Charity Verification Review & Content/User Moderation

- **Task ID**: `E06-T02`
- **Epic**: `EPIC-06` — Moderation, Charity Approval & Analytics
- **Status**: `implemented`
- **Depends On**: `E02-T03`, `E06-T01`
- **Target**: `Admin & Reporting Service` (`admin_audit_logs`, read access to `users`, `charity_documents`, `posts`)
- **PRD / HLD Refs**: PRD `FR-ADM-04`–`FR-ADM-06`, `FR-ADM-08`, HLD §3.5, §4.3, §4.4, §5.1, §7

## Summary
Implement Admin workflows in `Admin & Reporting Service` to review `Pending` charity verification documents (via short-lived pre-signed `GET` URLs), approve or reject charities, delete violating posts or comments, and ban/unban users—publishing moderation events to RabbitMQ and writing immutable audit logs.

## High-Level Acceptance Criteria
- Admins can inspect pending charity applications with pre-signed document view URLs and trigger `Approve` (`admin.charity.approved`) or `Reject` with reason (`admin.charity.rejected`).
- Admins can execute `DeletePost`, `DeleteComment`, `BanUser`, and `UnbanUser` with mandatory reasons, emitting corresponding `admin.*` events on `hawli.events`.
- Every moderation and verification decision writes an immutable record to `admin_audit_logs`.

---

## Implementation Plan

### 1. Affected Projects & Files
- **Modify**: `src/Services/AdminService/Hawli.AdminService/Domain/AdminEntities.cs` — add read-only models (`AdminUserReadModel`, `AdminCharityDocumentReadModel`, `AdminPostReadModel`, `AdminCommentReadModel`).
- **Modify**: `src/Services/AdminService/Hawli.AdminService/Persistence/AdminDbContext.cs` — map read-only projections for `users`, `charity_documents`, `posts`, and `comments` (excluded from migrations).
- **Create**: `src/Services/AdminService/Hawli.AdminService/Moderation/` — `AdminStorageClient.cs` (pre-signed `GET` URLs for `hawli-charity-docs`), `ModerationDtos.cs`, `ModerationService.cs` (pending charities queue, approve/reject charity, delete post/comment, ban/unban user, audit log query).
- **Create**: `src/Services/AdminService/Hawli.AdminService/Controllers/AdminModerationController.cs` — `GET /api/admin/charities/pending`, `POST /api/admin/charities/{id}/approve`, `POST /api/admin/charities/{id}/reject`, `DELETE /api/admin/posts/{id}`, `DELETE /api/admin/comments/{id}`, `POST /api/admin/users/{id}/ban`, `POST /api/admin/users/{id}/unban`, `GET /api/admin/audit-logs`.
- **Modify**: `src/Services/AdminService/Hawli.AdminService/Program.cs` & `appsettings.json` — register `AdminStorageOptions`, `IAdminDocumentStorageClient`, and `ModerationService`.
- **Create**: `tests/Hawli.AdminService.Tests/ModerationServiceTests.cs` — xUnit tests for pending charity review URLs, approve/reject events, post deletion, user ban/unban, and immutable `admin_audit_logs`.

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `admin_audit_logs` (Owner: `Admin & Reporting Service`), `outbox_messages`.
- **Read-Only Tables Queried**: `users`, `charity_documents` (Owner: `User Service`), `posts`, `comments` (Owner: `Poster Service`) — all excluded from migrations.
- **Migrations / Indexes**: `N/A`

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints** (all Auth: `Admin`):
  - `GET /api/admin/charities/pending`
  - `POST /api/admin/charities/{id}/approve`
  - `POST /api/admin/charities/{id}/reject`
  - `DELETE /api/admin/posts/{id}`
  - `DELETE /api/admin/comments/{id}`
  - `POST /api/admin/users/{id}/ban`
  - `POST /api/admin/users/{id}/unban`
  - `GET /api/admin/audit-logs`
- **RabbitMQ Commands / Events**:
  - Publishes to `hawli.events`: `admin.charity.approved`, `admin.charity.rejected`, `admin.post.deleted`, `admin.user.banned`, `admin.user.unbanned` (Outbox: `Yes`).

### 4. Execution Steps
1. Add read-only models to `AdminEntities.cs` and `AdminDbContext.cs`.
2. Implement `AdminStorageClient`, `ModerationService`, and `AdminModerationController`.
3. Register services in `Program.cs` and `appsettings.json`.
4. Add unit tests in `ModerationServiceTests.cs` and run `dotnet test Hawli.sln`.

### 5. Verification Plan
- Build check: `dotnet build Hawli.sln --no-restore`
- Automated tests: `dotnet test Hawli.sln --no-build`
- Acceptance criteria check: Verify pending charity listing with pre-signed GET URLs, approve/reject/delete/ban/unban outbox events, and immutable `admin_audit_logs`.

---

## Implementation Summary

- **Completed On**: `2026-12-06`
- **Key Changes Delivered**:
  - Added read-only projections (`AdminUserReadModel`, `AdminCharityDocumentReadModel`, `AdminPostReadModel`, `AdminCommentReadModel`) to `AdminDbContext`.
  - Implemented `MinioAdminDocumentStorageClient` (short-lived pre-signed `GET` URLs for `hawli-charity-docs`), `ModerationService`, and `AdminModerationController`:
    - `GET /api/admin/charities/pending`, `POST /api/admin/charities/{id}/approve`, `POST /api/admin/charities/{id}/reject`
    - `DELETE /api/admin/posts/{id}`, `DELETE /api/admin/comments/{id}`, `POST /api/admin/users/{id}/ban`, `POST /api/admin/users/{id}/unban`, `GET /api/admin/audit-logs`
  - Every moderation/verification action writes an immutable `admin_audit_logs` record and stages the corresponding `admin.*` event to `outbox_messages`.
  - Added `ModerationServiceTests` to `Hawli.AdminService.Tests`.
- **Files Created / Modified**:
  - `src/Services/AdminService/Hawli.AdminService/Domain/AdminEntities.cs`
  - `src/Services/AdminService/Hawli.AdminService/Persistence/AdminDbContext.cs`
  - `src/Services/AdminService/Hawli.AdminService/Moderation/{AdminStorageClient,ModerationDtos,ModerationService}.cs`
  - `src/Services/AdminService/Hawli.AdminService/Controllers/AdminModerationController.cs`
  - `src/Services/AdminService/Hawli.AdminService/{Program.cs,appsettings.json}`
  - `tests/Hawli.AdminService.Tests/ModerationServiceTests.cs`
- **Verification Results**:
  - Build & Tests: `dotnet test Hawli.sln` -> 54 passed, 0 failed across all 6 test assemblies
  - Notes / Follow-Ups: Ready for `E06-T03` (Admin Statistics Dashboard API).
