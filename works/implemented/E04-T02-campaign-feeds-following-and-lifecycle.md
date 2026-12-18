# E04-T02: Campaign Feeds, Affiliated Charities Feed & Post Lifecycle

- **Task ID**: `E04-T02`
- **Epic**: `EPIC-04` — Campaigns, Media & Community Engagement
- **Status**: `implemented`
- **Depends On**: `E04-T01`
- **Target**: `Poster Service` (`posts`, `post_media`)
- **PRD / HLD Refs**: PRD `FR-PST-04`–`FR-PST-06`, HLD §3.3, §6.1, §7

## Summary
Build campaign discovery and lifecycle endpoints in `Poster Service`, including paginated global feeds, keyword search, the **Affiliated Charities feed (`GET /api/posts/following`)** for Individual users, post detail views, owner edit/close operations, and optional-deadline completion jobs.

## High-Level Acceptance Criteria
- Public users can browse/search `Active` campaigns (sorted by recency or urgency when `deadline` is present) and fetch campaign details.
- Authenticated `Individual` users can fetch `GET /api/posts/following` returning active posts from charities they follow in `charity_followers`.
- Post creators can update their description or close their campaign early (without lowering `goal_amount` below `raised_amount`), and a scheduled background job marks posts `Completed` only when `deadline IS NOT NULL` and has passed.

---

## Implementation Plan

### 1. Affected Projects & Files
- **Modify**: `src/Services/PosterService/Hawli.PosterService/Domain/PosterEntities.cs` — add `FullName` to `CreatorUserReadModel` and add `CharityFollowerReadModel` (`charity_followers` read-only projection).
- **Modify**: `src/Services/PosterService/Hawli.PosterService/Persistence/PosterDbContext.cs` — map `FullName` on `CreatorUserReadModel` and `CharityFollowerReadModel` (both excluded from migrations).
- **Create**: `src/Services/PosterService/Hawli.PosterService/Campaigns/` — `CampaignDtos.cs` (`PostSummaryDto`, `PostDetailDto`, `PagedPostsResponse`, `UpdatePostRequest`), `CampaignService.cs` (global feed, search, urgency/recency sorting, following feed, post details, owner update/close), and `PostExpirationWorker.cs`.
- **Modify**: `src/Services/PosterService/Hawli.PosterService/Controllers/PostsController.cs` — add `GET /api/posts`, `GET /api/posts/following`, `GET /api/posts/{id}`, `PUT /api/posts/{id}`.
- **Modify**: `src/Services/PosterService/Hawli.PosterService/Program.cs` — register `CampaignService` and `PostExpirationWorker`.
- **Create**: `tests/Hawli.PosterService.Tests/CampaignAndLifecycleTests.cs` — xUnit tests for global feed search/sorting, following feed, owner edit/goal guard/close, and deadline expiration job.

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `posts` (Owner: `Poster Service`).
- **Read-Only Tables Queried**: `users`, `charity_followers` (Owner: `User Service`; excluded from Poster migrations).
- **Migrations / Indexes**: Uses existing `ix_posts_status_category_created_at` and `ix_posts_creator_id`.

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints**:
  - `GET /api/posts` (Auth: `Public`)
  - `GET /api/posts/following` (Auth: `User` - Individual)
  - `GET /api/posts/{id}` (Auth: `Public`)
  - `PUT /api/posts/{id}` (Auth: `User` - Creator)
- **RabbitMQ Commands / Events**: `None`

### 4. Execution Steps
1. Extend `PosterEntities.cs` and `PosterDbContext.cs` with `CreatorUserReadModel.FullName` and `CharityFollowerReadModel`.
2. Implement `CampaignService` and `PostExpirationWorker`.
3. Add feed, detail, and update endpoints to `PostsController` and register services in `Program.cs`.
4. Add unit tests in `CampaignAndLifecycleTests.cs` and run `dotnet test Hawli.sln`.

### 5. Verification Plan
- Build check: `dotnet build Hawli.sln --no-restore`
- Automated tests: `dotnet test Hawli.sln --no-build`
- Acceptance criteria check: Verify feed search/urgency sorting, Individual-only `following` feed, `goal_amount >= raised_amount` guard, early close, and `deadline IS NOT NULL` expiration job.

---

## Implementation Summary

- **Completed On**: `2026-12-06`
- **Key Changes Delivered**:
  - Extended `CreatorUserReadModel` (`FullName`) and added `CharityFollowerReadModel` (`charity_followers` read-only projection) in `PosterDbContext`.
  - Implemented `CampaignService` and `PostsController` endpoints: `GET /api/posts` (paginated, keyword search, `recent` / `urgent` sorting), `GET /api/posts/following` (Individual-only Affiliated Charities feed), `GET /api/posts/{id}`, and `PUT /api/posts/{id}` (creator ownership check, `goal_amount >= raised_amount` guard, early close).
  - Implemented `PostExpirationWorker` (`BackgroundService`) to mark `Active` posts with passed non-null `deadline` as `Completed` while leaving open-ended (`deadline == null`) posts active.
  - Added `CampaignAndLifecycleTests` to `Hawli.PosterService.Tests`.
- **Files Created / Modified**:
  - `src/Services/PosterService/Hawli.PosterService/Domain/PosterEntities.cs`
  - `src/Services/PosterService/Hawli.PosterService/Persistence/PosterDbContext.cs`
  - `src/Services/PosterService/Hawli.PosterService/Campaigns/{CampaignDtos,CampaignService,PostExpirationWorker}.cs`
  - `src/Services/PosterService/Hawli.PosterService/Controllers/PostsController.cs`
  - `src/Services/PosterService/Hawli.PosterService/Program.cs`
  - `tests/Hawli.PosterService.Tests/CampaignAndLifecycleTests.cs`
- **Verification Results**:
  - Build & Tests: `dotnet test Hawli.sln` -> `Hawli.BuildingBlocks.Tests` (8 passed), `Hawli.UserService.Tests` (13 passed), `Hawli.PosterService.Tests` (7 passed), `Hawli.ApiGateway.Tests` (14 passed) — 0 failed
  - Notes / Follow-Ups: Ready for `E04-T03` (Comments, Shares & Post Event Handlers).
