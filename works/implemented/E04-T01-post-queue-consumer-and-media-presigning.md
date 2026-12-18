# E04-T01: Post Queue Consumer & Media Pre-Signed Uploads

- **Task ID**: `E04-T01`
- **Epic**: `EPIC-04` — Campaigns, Media & Community Engagement
- **Status**: `implemented`
- **Depends On**: `E01-T02`, `E02-T03`, `E03-T02`
- **Target**: `Poster Service` (`posts`, `post_media`)
- **PRD / HLD Refs**: PRD `FR-PST-01`–`FR-PST-03`, §6, HLD §3.3, §4.1, §4.4, §6.1

## Summary
Implement `Poster Service` pre-signed URL generation for image/video uploads to Object Storage and the `BackgroundService` worker that consumes `poster.create-post.q` at bounded concurrency, validates creator eligibility, persists the post immediately as `Active`, and emits `post.created`.

## High-Level Acceptance Criteria
- `POST /api/posts/media/upload-url` validates allowed image/video MIME types and size limits and returns a short-lived pre-signed `PUT` URL.
- Queue consumer verifies creator is `Active`, `payout_status == 'Verified'`, and (for `Charity` creators) `charity_status == 'Approved'`, with idempotency on `submission_id`.
- Posts store optional `title`, optional `deadline`, and implicit nullable `category`, go `Active` immediately without admin pre-approval, and publish `post.created` (including `creatorType`) via Outbox.

---

## Implementation Plan

### 1. Affected Projects & Files
- **Modify**: `src/Services/PosterService/Hawli.PosterService/Hawli.PosterService.csproj` — add `Microsoft.AspNetCore.Authentication.JwtBearer` and `Microsoft.EntityFrameworkCore.Design`.
- **Create**: `src/Services/PosterService/Hawli.PosterService/Domain/PosterEntities.cs` — `Post`, `PostMedia`, `CreatorUserReadModel` (read-only projection of `users`), and status/media constants.
- **Create**: `src/Services/PosterService/Hawli.PosterService/Persistence/PosterDbContext.cs` — maps `posts`, `post_media`, read-only `users`, `outbox_messages`, and `processed_messages`.
- **Create**: `src/Services/PosterService/Hawli.PosterService/Media/` — `MediaStorageOptions.cs`, `IMediaStorageClient.cs` (`MinioMediaStorageClient`), `MediaDtos.cs`, and `MediaPresignService.cs` (validates MIME types & size limits).
- **Create**: `src/Services/PosterService/Hawli.PosterService/Controllers/PostsController.cs` — `POST /api/posts/media/upload-url`.
- **Create**: `src/Services/PosterService/Hawli.PosterService/Messaging/CreatePostConsumer.cs` — `CreatePostHandler` (creator eligibility check, `submission_id` idempotency, immediate `Active` persistence, `PostCreatedEvent` staged to Outbox) and `CreatePostConsumer` (`poster.create-post.q`).
- **Modify**: `src/Services/PosterService/Hawli.PosterService/Program.cs` & `appsettings.json` — wire `PosterDbContext`, JWT auth, `AddHawliMessaging`, `AddHawliOutboxPublisher<PosterDbContext>()`, and `CreatePostConsumer`.
- **Create**: `tests/Hawli.PosterService.Tests/` — xUnit tests for media presigning validation, creator eligibility checks, `submission_id` idempotency, and Outbox `PostCreatedEvent` staging.
- **Modify**: `Hawli.sln` — add `Hawli.PosterService.Tests`.

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `posts`, `post_media` (Owner: `Poster Service`), `outbox_messages`, `processed_messages`.
- **Read-Only Tables Queried**: `users` (Owner: `User Service`; queried read-only for `status`, `payout_status`, `user_type`, `charity_status`).
- **Migrations / Indexes**:
  - `posts`: `UNIQUE(submission_id)`, `INDEX(status, category, created_at DESC)`, `INDEX(creator_id)`.
  - `post_media`: `INDEX(post_id)`.

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints**:
  - `POST /api/posts/media/upload-url` (Auth: `User`)
- **RabbitMQ Commands / Events**:
  - Consumes: `poster.create-post.q` (`hawli.commands` -> `post.create`, `CreatePostCommand`) (Idempotent via `processed_messages` + `submission_id`: `Yes`)
  - Publishes: `hawli.events` -> `post.created` (`PostCreatedEvent`) (Outbox: `Yes`)

### 4. Execution Steps
1. Update `Hawli.PosterService.csproj` and create `PosterEntities.cs` and `PosterDbContext.cs`.
2. Implement `MediaPresignService` and `PostsController` (`POST /api/posts/media/upload-url`).
3. Implement `CreatePostHandler` and `CreatePostConsumer` (`poster.create-post.q`).
4. Wire DI, JWT auth, and `OutboxPublisherWorker<PosterDbContext>` in `Program.cs` and `appsettings.json`.
5. Create `tests/Hawli.PosterService.Tests`, add to `Hawli.sln`, restore, build, and run `dotnet test Hawli.sln`.

### 5. Verification Plan
- Build check: `dotnet build Hawli.sln --no-restore`
- Automated tests: `dotnet test Hawli.sln --no-build`
- Acceptance criteria check: Verify MIME/size validation on media upload URLs, creator eligibility (`Active`, `Verified` payout, `Approved` Charity), `submission_id` idempotency, immediate `Active` status, and `PostCreatedEvent` outbox staging.

---

## Implementation Summary

- **Completed On**: `2026-12-06`
- **Key Changes Delivered**:
  - Added `Post`, `PostMedia`, and read-only `CreatorUserReadModel` (`users`) in `Hawli.PosterService`, mapped in `PosterDbContext` alongside `outbox_messages` and `processed_messages`.
  - Implemented `MinioMediaStorageClient`, `MediaPresignService`, and `PostsController` (`POST /api/posts/media/upload-url`) enforcing allowed MIME types (`image/jpeg`, `image/png`, `image/webp` <= 10 MB; `video/mp4` <= 100 MB).
  - Implemented `CreatePostHandler` and `CreatePostConsumer` (`poster.create-post.q`) validating creator eligibility (`Active`, `Verified` payout, and `Approved` for `Charity`), enforcing `submission_id` + `processed_messages` idempotency, persisting posts immediately as `Active` (nullable `title`, `deadline`, `category`), and staging `PostCreatedEvent` (with `creatorType`) to `outbox_messages`.
  - Registered `AddHawliOutboxPublisher<PosterDbContext>()` and added `tests/Hawli.PosterService.Tests`.
- **Files Created / Modified**:
  - `src/Services/PosterService/Hawli.PosterService/{Hawli.PosterService.csproj,Program.cs,appsettings.json}`
  - `src/Services/PosterService/Hawli.PosterService/Domain/PosterEntities.cs`
  - `src/Services/PosterService/Hawli.PosterService/Persistence/PosterDbContext.cs`
  - `src/Services/PosterService/Hawli.PosterService/Media/{MediaStorageClient,MediaPresignService}.cs`
  - `src/Services/PosterService/Hawli.PosterService/Controllers/PostsController.cs`
  - `src/Services/PosterService/Hawli.PosterService/Messaging/CreatePostConsumer.cs`
  - `tests/Hawli.PosterService.Tests/{Hawli.PosterService.Tests.csproj,CreatePostAndMediaTests.cs}`
  - `Hawli.sln`
- **Verification Results**:
  - Build & Tests: `dotnet test Hawli.sln` -> `Hawli.BuildingBlocks.Tests` (8 passed), `Hawli.UserService.Tests` (13 passed), `Hawli.PosterService.Tests` (3 passed), `Hawli.ApiGateway.Tests` (14 passed) — 0 failed
  - Notes / Follow-Ups: Ready for `E04-T02` (Campaign Feeds, Following & Lifecycle) and `E04-T03` (Comments, Shares & Post Event Handlers).
