# E04-T03: Comments, Shares & Poster Domain Event Handlers

- **Task ID**: `E04-T03`
- **Epic**: `EPIC-04` — Campaigns, Media & Community Engagement
- **Status**: `implemented`
- **Depends On**: `E04-T01`
- **Target**: `Poster Service` (`comments`, `post_shares`, `posts`)
- **PRD / HLD Refs**: PRD `FR-ENG-01`, `FR-ENG-02`, `FR-DON-02`, HLD §3.3, §4.2, §4.3, §5.1

## Summary
Implement registered-user standalone commenting and campaign sharing in `Poster Service`, plus RabbitMQ event consumers for `donation.succeeded` (updating `raised_amount` and publishing verified donor/guest comments), `donation.refunded`, `admin.post.deleted`, and `admin.user.banned`.

## High-Level Acceptance Criteria
- Registered users can add/delete their own standalone comments (`comment.created` emitted) and record share events (`POST /api/posts/{id}/share`).
- On `donation.succeeded`, `Poster Service` atomically increments `raised_amount` and `donor_count`, and—if a verified supporter comment is present—inserts the named comment (linked to `donation_id`, supporting nullable `author_id` + `guest_name` for guests).
- `donation.refunded`, `admin.post.deleted`, and `admin.user.banned` idempotently adjust totals or unlist/soft-delete affected posts.

---

## Implementation Plan

### 1. Affected Projects & Files
- **Modify**: `src/Services/PosterService/Hawli.PosterService/Domain/PosterEntities.cs` — add `Comment` and `PostShare` entities.
- **Modify**: `src/Services/PosterService/Hawli.PosterService/Persistence/PosterDbContext.cs` — add `DbSet<Comment>`, `DbSet<PostShare>`, and EF Core mappings (`comments`, `post_shares`).
- **Create**: `src/Services/PosterService/Hawli.PosterService/Engagement/` — `EngagementDtos.cs`, `EngagementService.cs` (list comments, add standalone comment + stage `CommentCreatedEvent`, soft-delete comment, record share + increment `share_count`).
- **Create**: `src/Services/PosterService/Hawli.PosterService/Controllers/EngagementController.cs` — `GET /api/posts/{id}/comments`, `POST /api/posts/{id}/comments`, `DELETE /api/comments/{id}`, `POST /api/posts/{id}/share`.
- **Create**: `src/Services/PosterService/Hawli.PosterService/Messaging/PosterDonationsConsumer.cs` — `PosterDonationsHandler` + `PosterDonationsConsumer` (`poster.donations.q`: `donation.succeeded`, `donation.refunded`).
- **Create**: `src/Services/PosterService/Hawli.PosterService/Messaging/PosterModerationConsumer.cs` — `PosterModerationHandler` + `PosterModerationConsumer` (`poster.moderation.q`: `admin.post.deleted`, `admin.user.banned`).
- **Modify**: `src/Services/PosterService/Hawli.PosterService/Program.cs` — register `EngagementService`, `PosterDonationsHandler`, `PosterModerationHandler`, and both consumers.
- **Create**: `tests/Hawli.PosterService.Tests/EngagementAndEventsTests.cs` — xUnit tests for comments, shares, `donation.succeeded` (with guest/registered donor comments), `donation.refunded`, `admin.post.deleted`, and `admin.user.banned`.

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `comments`, `post_shares`, `posts` (Owner: `Poster Service`), `outbox_messages`, `processed_messages`.
- **Read-Only Tables Queried**: `users` (for author display name and `Active` status check).
- **Migrations / Indexes**:
  - `comments`: `INDEX(post_id, created_at)` (`ix_comments_post_id_created_at`).
  - `post_shares`: `INDEX(post_id)` (`ix_post_shares_post_id`).

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints**:
  - `GET /api/posts/{id}/comments` (Auth: `Public`)
  - `POST /api/posts/{id}/comments` (Auth: `User`)
  - `DELETE /api/comments/{id}` (Auth: `User` - Author or `Admin`)
  - `POST /api/posts/{id}/share` (Auth: `User`)
- **RabbitMQ Commands / Events**:
  - Publishes: `hawli.events` -> `comment.created` (`CommentCreatedEvent`) (Outbox: `Yes`)
  - Consumes: `poster.donations.q` (`donation.succeeded`, `donation.refunded`) and `poster.moderation.q` (`admin.post.deleted`, `admin.user.banned`) (Idempotent via `processed_messages`: `Yes`)

### 4. Execution Steps
1. Add `Comment` and `PostShare` to `PosterEntities.cs` and `PosterDbContext.cs`.
2. Implement `EngagementService` and `EngagementController`.
3. Implement `PosterDonationsConsumer` and `PosterModerationConsumer`.
4. Register services in `Program.cs`.
5. Add unit tests in `EngagementAndEventsTests.cs` and run `dotnet test Hawli.sln`.

### 5. Verification Plan
- Build check: `dotnet build Hawli.sln --no-restore`
- Automated tests: `dotnet test Hawli.sln --no-build`
- Acceptance criteria check: Verify comment CRUD + `CommentCreatedEvent` outbox, share count increment, `donation.succeeded` atomic totals + guest/user donor comment insertion, `donation.refunded` adjustment, and `admin.post.deleted`/`admin.user.banned` idempotent handling.

---

## Implementation Summary

- **Completed On**: `2026-12-06`
- **Key Changes Delivered**:
  - Added `Comment` and `PostShare` entities and mapped `comments` and `post_shares` in `PosterDbContext`.
  - Implemented `EngagementService` and `EngagementController` (`GET /api/posts/{id}/comments`, `POST /api/posts/{id}/comments` staging `CommentCreatedEvent` to Outbox, `DELETE /api/comments/{id}`, `POST /api/posts/{id}/share`).
  - Implemented `PosterDonationsHandler` / `PosterDonationsConsumer` (`poster.donations.q`) to handle `donation.succeeded` (atomic `raised_amount` + `donor_count` increment and verified donor/guest comment insertion) and `donation.refunded` idempotently.
  - Implemented `PosterModerationHandler` / `PosterModerationConsumer` (`poster.moderation.q`) to handle `admin.post.deleted` (soft-delete) and `admin.user.banned` (close active posts) idempotently.
  - Added `EngagementAndEventsTests` to `Hawli.PosterService.Tests`.
- **Files Created / Modified**:
  - `src/Services/PosterService/Hawli.PosterService/Domain/PosterEntities.cs`
  - `src/Services/PosterService/Hawli.PosterService/Persistence/PosterDbContext.cs`
  - `src/Services/PosterService/Hawli.PosterService/Engagement/{EngagementDtos,EngagementService}.cs`
  - `src/Services/PosterService/Hawli.PosterService/Controllers/EngagementController.cs`
  - `src/Services/PosterService/Hawli.PosterService/Messaging/{PosterDonationsConsumer,PosterModerationConsumer}.cs`
  - `src/Services/PosterService/Hawli.PosterService/Program.cs`
  - `tests/Hawli.PosterService.Tests/EngagementAndEventsTests.cs`
- **Verification Results**:
  - Build & Tests: `dotnet test Hawli.sln` -> `Hawli.BuildingBlocks.Tests` (8 passed), `Hawli.UserService.Tests` (13 passed), `Hawli.PosterService.Tests` (10 passed), `Hawli.ApiGateway.Tests` (14 passed) — 0 failed
  - Notes / Follow-Ups: EPIC-04 (`Poster Service`) is complete. Ready for `E05-T01` (`Donator Service` Checkout).
