# E02-T01: Authentication, Individual & Charity Sign-Up, and Ban Enforcement

- **Task ID**: `E02-T01`
- **Epic**: `EPIC-02` — Identity, Profiles, Charity Verification & Affiliation
- **Status**: `implemented`
- **Depends On**: `E01-T02`
- **Target**: `User Service` (`users`, `user_refresh_tokens`)
- **PRD / HLD Refs**: PRD `FR-USR-01`, `FR-USR-03`, HLD §3.2, §6.1, §7, §9

## Summary
Implement registration, login, JWT issuance (`role`, `user_type`), and refresh token rotation in `User Service`. Support immediate activation for `Individual` sign-ups and `Pending` verification state for `Charity` sign-ups, plus RabbitMQ event handling for `admin.user.banned` and `admin.user.unbanned`.

## High-Level Acceptance Criteria
- Users can register as `Individual` (active immediately) or `Charity` (`charity_status = 'Pending'`), log in, and rotate refresh tokens.
- Issued JWTs carry user ID, `role` (`User` | `Admin`), and `user_type` (`Individual` | `Charity`).
- Consuming `admin.user.banned` marks the user `Banned` and revokes active refresh tokens so banned accounts cannot authenticate or refresh sessions.

---

## Implementation Plan

### 1. Affected Projects & Files
- **Modify**: `src/BuildingBlocks/Hawli.BuildingBlocks/Messaging/RabbitMqConsumerBase.cs` — add routing-key-aware `HandleMessageAsync` overload so multi-event consumers (`user.moderation.q`) can dispatch by routing key.
- **Modify**: `src/Services/UserService/Hawli.UserService/Hawli.UserService.csproj` — add `BCrypt.Net-Next`, `Microsoft.AspNetCore.Authentication.JwtBearer`, and `Microsoft.EntityFrameworkCore.Design`.
- **Create**: `src/Services/UserService/Hawli.UserService/Domain/` — `User` and `UserRefreshToken` entities and domain constants (`UserRoles`, `UserTypes`, `UserStatuses`, `CharityStatuses`, `PayoutStatuses`).
- **Create**: `src/Services/UserService/Hawli.UserService/Persistence/` — `UserDbContext` (mapping `users`, `user_refresh_tokens`, and `processed_messages`).
- **Create**: `src/Services/UserService/Hawli.UserService/Auth/` — `JwtOptions`, `JwtTokenGenerator`, `AuthDtos`, `AuthService` (register, login, refresh token rotation).
- **Create**: `src/Services/UserService/Hawli.UserService/Controllers/AuthController.cs` — `POST /api/auth/register`, `POST /api/auth/login`, `POST /api/auth/refresh`.
- **Create**: `src/Services/UserService/Hawli.UserService/Messaging/UserModerationConsumer.cs` — consumes `user.moderation.q` (`admin.user.banned`, `admin.user.unbanned`) idempotently via `processed_messages`.
- **Modify**: `src/Services/UserService/Hawli.UserService/Program.cs` & `appsettings.json` — wire `UserDbContext`, `AuthService`, JWT auth, correlation ID middleware, and `UserModerationConsumer`.
- **Create**: `tests/Hawli.UserService.Tests/` — xUnit tests for registration, login, JWT claims, refresh rotation, ban enforcement, and idempotent moderation handling.

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `users`, `user_refresh_tokens` (Owner: `User Service`), `processed_messages` (Owner: `User Service` worker).
- **Read-Only Tables Queried**: `None`
- **Migrations / Indexes**:
  - `users`: `UNIQUE(email)`, `INDEX(user_type, charity_status)`
  - `user_refresh_tokens`: `UNIQUE(token_hash)`, `INDEX(user_id)`

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints**:
  - `POST /api/auth/register` (Auth: `Public`)
  - `POST /api/auth/login` (Auth: `Public`)
  - `POST /api/auth/refresh` (Auth: `Public`)
- **RabbitMQ Commands / Events**:
  - Publishes: `None`
  - Consumes: `user.moderation.q` bound to `hawli.events` (`admin.user.banned`, `admin.user.unbanned`) (Idempotent via `processed_messages`: `Yes`)

### 4. Execution Steps
1. Add `routingKey` overload to `RabbitMqConsumerBase<TMessage>` in `Hawli.BuildingBlocks`.
2. Add NuGet packages to `Hawli.UserService.csproj` and create `Domain` entities and `UserDbContext`.
3. Implement `JwtTokenGenerator`, `AuthService`, and `AuthController`.
4. Implement `UserModerationConsumer` (with `UserModerationHandler` for unit testing) and wire DI/middleware in `Program.cs`.
5. Create `tests/Hawli.UserService.Tests`, add to `Hawli.sln`, restore, build, and run all tests.

### 5. Verification Plan
- Build check: `dotnet build Hawli.sln --no-restore`
- Automated tests: `dotnet test Hawli.sln --no-build`
- Acceptance criteria check: Verify `Individual` vs `Charity` registration, JWT claims (`sub`, `role`, `user_type`), refresh token rotation, banned user rejection, and idempotent `admin.user.banned` / `admin.user.unbanned` handling.

---

## Implementation Summary

- **Completed On**: `2026-12-06`
- **Key Changes Delivered**:
  - Added routing-key-aware `HandleMessageAsync` overload in `RabbitMqConsumerBase<TMessage>`.
  - Implemented `User` and `UserRefreshToken` domain entities and `UserDbContext` (`users`, `user_refresh_tokens`, `processed_messages`).
  - Implemented `JwtTokenGenerator` (15-min JWT with `sub`, `email`, `role`, `user_type`, `charity_status` + SHA-256 hashed refresh tokens), `AuthService` (BCrypt hashing, `Individual` active / `Charity` `Pending` registration, login, refresh token rotation, and ban enforcement), and `AuthController` (`POST /api/auth/register`, `POST /api/auth/login`, `POST /api/auth/refresh`).
  - Implemented `UserModerationHandler` and `UserModerationConsumer` (`user.moderation.q`) to handle `admin.user.banned` (marks `Banned` + revokes active refresh tokens) and `admin.user.unbanned` idempotently via `processed_messages`.
  - Added `tests/Hawli.UserService.Tests` covering registration, JWT claims, refresh rotation, ban enforcement, and idempotent moderation events.
- **Files Created / Modified**:
  - `src/BuildingBlocks/Hawli.BuildingBlocks/Messaging/RabbitMqConsumerBase.cs`
  - `src/Services/UserService/Hawli.UserService/Hawli.UserService.csproj`, `Program.cs`, `appsettings.json`
  - `src/Services/UserService/Hawli.UserService/Domain/UserEntities.cs`
  - `src/Services/UserService/Hawli.UserService/Persistence/UserDbContext.cs`
  - `src/Services/UserService/Hawli.UserService/Auth/{JwtOptions,JwtTokenGenerator,AuthDtos,AuthService}.cs`
  - `src/Services/UserService/Hawli.UserService/Controllers/AuthController.cs`
  - `src/Services/UserService/Hawli.UserService/Messaging/UserModerationConsumer.cs`
  - `tests/Hawli.UserService.Tests/{Hawli.UserService.Tests.csproj,AuthServiceTests.cs,UserModerationHandlerTests.cs}`
  - `Hawli.sln`
- **Verification Results**:
  - Build & Tests: `dotnet test Hawli.sln` -> `Hawli.BuildingBlocks.Tests` (8 passed, 0 failed), `Hawli.UserService.Tests` (7 passed, 0 failed)
  - Notes / Follow-Ups: Ready for `E02-T02` (User Profiles & Payout Onboarding) and `E02-T03` (Charity Documents & Affiliation).
