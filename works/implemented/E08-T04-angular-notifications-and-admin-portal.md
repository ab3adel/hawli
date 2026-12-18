# E08-T04: Angular Notification Center & Admin Dashboard Portal

- **Task ID**: `E08-T04`
- **Epic**: `EPIC-08` — Angular Web Application (User, Guest & Admin Views)
- **Status**: `implemented`
- **Depends On**: `E06-T03`, `E07-T01`, `E08-T01`
- **Target**: `Angular SPA` (`notifications`, lazy-loaded `admin`)
- **PRD / HLD Refs**: PRD §4.5, §4.6, Journey 3 & 4, HLD §8

## Summary
Build the in-app Notification Center (unread badge, dropdown list, mark-as-read) for registered users and the lazy-loaded Admin Portal featuring statistics cards/charts, Charity verification document review (Approve/Reject), Reports & Issues queues, Post/Comment deletion, User Ban/Unban, and Audit Logs.

## High-Level Acceptance Criteria
- Registered users see unread notifications (including new cases from followed charities, donations, comments, and charity verification results) and can mark them read.
- Admins can view platform statistics, open pre-signed Charity proof documents and Approve or Reject charities (with reason), resolve reports/issues, delete violating posts/comments, and ban/unban users.

---

## Implementation Plan

### 1. Affected Projects & Files
- **Create**: `frontend/src/app/core/services/{notification.service.ts,admin.service.ts}` — API clients for notifications (`GET`, `PATCH /read`) and Admin endpoints (dashboard, pending charities, approve/reject, reports, issues, delete post/comment, ban/unban, audit logs).
- **Create**: `frontend/src/app/features/notifications/notifications.component.ts` — Notification Center with unread filter, unread counter, and mark-as-read actions.
- **Create**: `frontend/src/app/features/admin/admin-portal.component.ts` — lazy-loaded Admin Portal with Statistics Overview, Charity Verification Review queue (document links + Approve/Reject), Reports & Issues queues, Moderation actions, and Audit Log viewer.
- **Modify**: `frontend/src/app/app.routes.ts` — wire `/notifications` and lazy-loaded `/admin` (`adminGuard`).
- **Create**: `frontend/src/app/core/services/admin-and-notification.service.spec.ts` — Vitest unit tests for `NotificationService` and `AdminService`.

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `N/A` (Frontend SPA).
- **Read-Only Tables Queried**: `N/A`
- **Migrations / Indexes**: `N/A`

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints Consumed**: `GET /api/notifications`, `PATCH /api/notifications/{id}/read`, `GET /api/admin/dashboard`, `GET /api/admin/charities/pending`, `POST /api/admin/charities/{id}/{approve,reject}`, `GET /api/admin/reports`, `POST /api/admin/reports/{id}/resolve`, `GET /api/admin/issues`, `POST /api/admin/issues/{id}/resolve`, `DELETE /api/admin/{posts,comments}/{id}`, `POST /api/admin/users/{id}/{ban,unban}`, `GET /api/admin/audit-logs`.
- **RabbitMQ Commands / Events**: `N/A`

### 4. Execution Steps
1. Create `NotificationService` and `AdminService`.
2. Build `NotificationsComponent` and lazy-loaded `AdminPortalComponent`.
3. Update `app.routes.ts`.
4. Add unit tests and run `npm --prefix frontend run build`, `ng test --watch=false`, and `dotnet test Hawli.sln`.

### 5. Verification Plan
- Build check: `npm --prefix frontend run build` and `dotnet test Hawli.sln`
- Automated tests: `ng test --watch=false`
- Acceptance criteria check: Verify notification listing/mark-read, lazy-loaded Admin Portal stats, charity document review + approve/reject, report/issue resolution, moderation actions, and audit logs.

---

## Implementation Summary

- **Completed On**: `2026-12-06`
- **Key Changes Delivered**:
  - Added `NotificationService` (`GET /api/notifications`, `PATCH /api/notifications/{id}/read`, signal `unreadCount`) and `AdminService` (dashboard, pending charities, approve/reject, reports, issues, delete post/comment, ban/unban user, audit logs).
  - Built `NotificationsComponent` with unread filter, unread counter, and mark-as-read actions.
  - Built lazy-loaded `AdminPortalComponent` (`loadComponent` in `app.routes.ts`) featuring Overview KPIs & category bars, Charity Verification Review queue with pre-signed document links + Approve/Reject, Reports & Issues moderation queues, and Audit Logs.
  - Added `admin-and-notification.service.spec.ts`.
- **Files Created / Modified**:
  - `frontend/src/app/core/services/{notification.service.ts,admin.service.ts,admin-and-notification.service.spec.ts}`
  - `frontend/src/app/features/notifications/notifications.component.ts`
  - `frontend/src/app/features/admin/admin-portal.component.ts`
  - `frontend/src/app/app.routes.ts`
- **Verification Results**:
  - Angular Build: `npm --prefix frontend run build` -> `Application bundle generation complete` (`admin-portal-component` lazy chunk generated, exit code 0)
  - Angular Tests: `.\node_modules\.bin\ng.cmd test --watch=false` -> `Test Files 5 passed (5), Tests 11 passed (11)`
  - .NET Build & Tests: `dotnet test Hawli.sln` -> 57 passed, 0 failed across all 7 test assemblies
  - Notes / Follow-Ups: All 20 tasks across EPIC-01 through EPIC-08 are now implemented.
