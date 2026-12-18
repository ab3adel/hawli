# E07-T01: Notification Event Consumers, Charity Follower Fan-Out & API

- **Task ID**: `E07-T01`
- **Epic**: `EPIC-07` — Event-Driven Alerts & Charity Broadcasts
- **Status**: `implemented`
- **Depends On**: `E02-T03`, `E04-T01`, `E05-T02`, `E06-T02`
- **Target**: `Notification Service` (`notifications`, read-only `charity_followers`)
- **PRD / HLD Refs**: PRD `FR-NOT-01`, `FR-NOT-02`, HLD §3.6, §4.1–§4.4, §5.1, §7

## Summary
Implement RabbitMQ domain event consumers, email dispatch, and notification read/mark-read endpoints in `Notification Service`, including batch fan-out to all affiliated `charity_followers` whenever an Approved Charity publishes a new case (`post.created`).

## High-Level Acceptance Criteria
- Consumes `post.created`, `donation.succeeded`, `comment.created`, `admin.charity.approved`, `admin.charity.rejected`, `admin.post.deleted`, `admin.user.banned`, and `report.resolved` idempotently.
- When `post.created` is published by a `Charity`, queries `charity_followers` and creates notifications for all affiliated Individual followers in addition to confirming publication to the Charity.
- Exposes `GET /api/notifications` and `PATCH /api/notifications/{id}/read` (plus email adapter integration).

---

## Implementation Plan

### 1. Affected Projects & Files
- **Modify**: `src/Services/NotificationService/Hawli.NotificationService/Hawli.NotificationService.csproj` — add `Microsoft.AspNetCore.Authentication.JwtBearer` and `Microsoft.EntityFrameworkCore.Design`.
- **Create**: `src/Services/NotificationService/Hawli.NotificationService/Domain/NotificationEntities.cs` — `Notification` entity and read-only projections (`CharityFollowerReadModel`, `NotificationUserReadModel`, `NotificationPostReadModel`).
- **Create**: `src/Services/NotificationService/Hawli.NotificationService/Persistence/NotificationDbContext.cs` — maps `notifications`, `processed_messages`, and read-only projections.
- **Create**: `src/Services/NotificationService/Hawli.NotificationService/Email/EmailSender.cs` — `IEmailSender` and `LoggingEmailSender`.
- **Create**: `src/Services/NotificationService/Hawli.NotificationService/Messaging/NotificationEventsConsumer.cs` — `NotificationEventsHandler` (idempotent handling of all `hawli.events` + `charity_followers` fan-out on Charity `post.created`) and `NotificationEventsConsumer` (`notification.events.q`).
- **Create**: `src/Services/NotificationService/Hawli.NotificationService/Controllers/NotificationsController.cs` — `GET /api/notifications` and `PATCH /api/notifications/{id}/read`.
- **Modify**: `src/Services/NotificationService/Hawli.NotificationService/Program.cs` & `appsettings.json` — wire `NotificationDbContext`, JWT auth, `IEmailSender`, `NotificationEventsHandler`, and `NotificationEventsConsumer`.
- **Create**: `tests/Hawli.NotificationService.Tests/` — xUnit tests for all event handlers, Charity follower fan-out, idempotency, and notification read/mark-read queries.
- **Modify**: `Hawli.sln` — add `Hawli.NotificationService.Tests`.

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `notifications` (Owner: `Notification Service`), `processed_messages`.
- **Read-Only Tables Queried**: `charity_followers`, `users` (Owner: `User Service`), `posts` (Owner: `Poster Service`) — all excluded from migrations.
- **Migrations / Indexes**:
  - `notifications`: `INDEX(user_id, is_read, created_at DESC)` (`ix_notifications_user_read_created`).

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints**:
  - `GET /api/notifications` (Auth: `User`)
  - `PATCH /api/notifications/{id}/read` (Auth: `User`)
- **RabbitMQ Commands / Events**:
  - Consumes: `notification.events.q` (`hawli.events` -> `post.created`, `comment.created`, `donation.succeeded`, `donation.refunded`, `admin.charity.approved`, `admin.charity.rejected`, `admin.post.deleted`, `admin.user.banned`, `admin.user.unbanned`, `report.resolved`) (Idempotent via `processed_messages`: `Yes`).

### 4. Execution Steps
1. Update `Hawli.NotificationService.csproj` and create `NotificationEntities.cs` and `NotificationDbContext.cs`.
2. Implement `IEmailSender`, `NotificationEventsHandler`, and `NotificationEventsConsumer`.
3. Implement `NotificationsController` and wire DI/JWT in `Program.cs` and `appsettings.json`.
4. Create `tests/Hawli.NotificationService.Tests`, add to `Hawli.sln`, restore, build, and run `dotnet test Hawli.sln`.

### 5. Verification Plan
- Build check: `dotnet build Hawli.sln --no-restore`
- Automated tests: `dotnet test Hawli.sln --no-build`
- Acceptance criteria check: Verify idempotent event consumption, Charity `post.created` follower fan-out, email dispatch, and `GET /api/notifications` + `PATCH /api/notifications/{id}/read`.

---

## Implementation Summary

- **Completed On**: `2026-12-06`
- **Key Changes Delivered**:
  - Added `Notification`, `NotificationDbContext`, and read-only projections (`charity_followers`, `users`, `posts`) alongside `processed_messages`.
  - Implemented `LoggingEmailSender` (`IEmailSender`), `NotificationEventsHandler`, and `NotificationEventsConsumer` (`notification.events.q`) handling `post.created` (with batch fan-out to `charity_followers` when `CreatorType == "Charity"`), `comment.created`, `donation.succeeded`, `donation.refunded`, `admin.charity.approved`, `admin.charity.rejected`, `admin.post.deleted`, `admin.user.banned`, `admin.user.unbanned`, and `report.resolved` idempotently.
  - Implemented `NotificationsController` (`GET /api/notifications` with unread count, `PATCH /api/notifications/{id}/read`).
  - Added `tests/Hawli.NotificationService.Tests` (`NotificationEventsTests`).
- **Files Created / Modified**:
  - `src/Services/NotificationService/Hawli.NotificationService/{Hawli.NotificationService.csproj,Program.cs,appsettings.json}`
  - `src/Services/NotificationService/Hawli.NotificationService/Domain/NotificationEntities.cs`
  - `src/Services/NotificationService/Hawli.NotificationService/Persistence/NotificationDbContext.cs`
  - `src/Services/NotificationService/Hawli.NotificationService/Email/EmailSender.cs`
  - `src/Services/NotificationService/Hawli.NotificationService/Messaging/NotificationEventsConsumer.cs`
  - `src/Services/NotificationService/Hawli.NotificationService/Controllers/NotificationsController.cs`
  - `tests/Hawli.NotificationService.Tests/{Hawli.NotificationService.Tests.csproj,NotificationEventsTests.cs}`
  - `Hawli.sln`
- **Verification Results**:
  - Build & Tests: `dotnet test Hawli.sln` -> 57 passed, 0 failed across all 7 test assemblies
  - Notes / Follow-Ups: All backend microservices (EPIC-01 through EPIC-07) are complete. Ready for EPIC-08 (`Angular SPA`: `E08-T01`–`E08-T04`).
