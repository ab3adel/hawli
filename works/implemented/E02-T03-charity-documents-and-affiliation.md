# E02-T03: Charity Verification Documents & Individual Affiliation (Follow)

- **Task ID**: `E02-T03`
- **Epic**: `EPIC-02` — Identity, Profiles, Charity Verification & Affiliation
- **Status**: `implemented`
- **Depends On**: `E02-T01`
- **Target**: `User Service` (`charity_documents`, `charity_followers`, `users`)
- **PRD / HLD Refs**: PRD `FR-USR-02`, `FR-USR-06`, HLD §3.2, §4.4, §6.1, §7

## Summary
Enable `Charity` accounts to upload legal proof/authorization documents to private object storage via pre-signed URLs, process `admin.charity.approved` / `admin.charity.rejected` events, and allow `Individual` users to follow/unfollow Approved Charities.

## High-Level Acceptance Criteria
- Charity users can request private pre-signed `PUT` URLs, submit document metadata (`charity_documents`), and resubmit if rejected.
- `User Service` updates `users.charity_status` and document status upon receiving `admin.charity.approved` or `admin.charity.rejected`.
- Only `Individual` users can follow/unfollow `Approved` Charities (`POST/DELETE /api/charities/{id}/follow`), updating `charity_followers` and `follower_count`.

---

## Implementation Plan

### 1. Affected Projects & Files
- **Modify**: `src/Services/UserService/Hawli.UserService/Domain/UserEntities.cs` — add `CharityDocument`, `CharityFollower`, and `CharityDocumentTypes` / `CharityDocumentStatuses`.
- **Modify**: `src/Services/UserService/Hawli.UserService/Persistence/UserDbContext.cs` — add `DbSet<CharityDocument>`, `DbSet<CharityFollower>`, and EF Core mappings (`charity_documents`, `charity_followers` composite PK).
- **Create**: `src/Services/UserService/Hawli.UserService/Charities/` — `StorageOptions.cs`, `IPrivateStorageClient.cs`, `CharityDtos.cs`, `CharityService.cs` (upload-url generation, document submission/resubmission, listing approved charities, follow/unfollow).
- **Create**: `src/Services/UserService/Hawli.UserService/Controllers/CharitiesController.cs` — `GET /api/charities`, `GET /api/charities/following`, `GET /api/charities/me/documents`, `POST /api/charities/me/documents/upload-url`, `POST /api/charities/me/documents`, `POST /api/charities/{id}/follow`, `DELETE /api/charities/{id}/follow`.
- **Modify**: `src/Services/UserService/Hawli.UserService/Messaging/UserModerationConsumer.cs` — handle `admin.charity.approved` and `admin.charity.rejected` in `UserModerationHandler`.
- **Modify**: `src/Services/UserService/Hawli.UserService/Program.cs` & `appsettings.json` — register `StorageOptions`, `IPrivateStorageClient`, and `CharityService`.
- **Create**: `tests/Hawli.UserService.Tests/CharityAndAffiliationTests.cs` — xUnit tests for document upload/resubmission, charity approval/rejection events, and Individual-only follow/unfollow.

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `charity_documents`, `charity_followers`, `users` (Owner: `User Service`), `processed_messages`.
- **Read-Only Tables Queried**: `None`
- **Migrations / Indexes**:
  - `charity_documents`: `INDEX(charity_user_id)` (`ix_charity_documents_charity_user_id`).
  - `charity_followers`: `PRIMARY KEY(follower_user_id, charity_user_id)`, `INDEX(charity_user_id)` (`ix_charity_followers_charity_user_id`).

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints**:
  - `GET /api/charities` (Auth: `Public`)
  - `GET /api/charities/following` (Auth: `User` - Individual)
  - `GET /api/charities/me/documents` (Auth: `User` - Charity)
  - `POST /api/charities/me/documents/upload-url` (Auth: `User` - Charity)
  - `POST /api/charities/me/documents` (Auth: `User` - Charity)
  - `POST /api/charities/{id}/follow` (Auth: `User` - Individual)
  - `DELETE /api/charities/{id}/follow` (Auth: `User` - Individual)
- **RabbitMQ Commands / Events**:
  - Publishes: `None`
  - Consumes: `user.moderation.q` (`admin.charity.approved`, `admin.charity.rejected`) (Idempotent via `processed_messages`: `Yes`)

### 4. Execution Steps
1. Add `CharityDocument` and `CharityFollower` entities and configure them in `UserDbContext`.
2. Implement `IPrivateStorageClient`, `CharityService`, and `CharitiesController`.
3. Add `admin.charity.approved` and `admin.charity.rejected` handling to `UserModerationHandler`.
4. Wire DI and configuration in `Program.cs` and `appsettings.json`.
5. Add unit tests in `CharityAndAffiliationTests.cs` and run `dotnet test Hawli.sln`.

### 5. Verification Plan
- Build check: `dotnet build Hawli.sln --no-restore`
- Automated tests: `dotnet test Hawli.sln --no-build`
- Acceptance criteria check: Verify pre-signed PUT URLs & MIME validation, document submission/resubmission, `admin.charity.approved`/`rejected` state updates, and Individual-only follow/unfollow with `follower_count`.

---

## Implementation Summary

- **Completed On**: `2026-12-06`
- **Key Changes Delivered**:
  - Added `CharityDocument` and `CharityFollower` entities and mapped `charity_documents` and `charity_followers` (composite PK `(follower_user_id, charity_user_id)`) in `UserDbContext`.
  - Implemented `MinioPrivateStorageClient`, `CharityService`, and `CharitiesController` (`GET /api/charities`, `GET /api/charities/following`, `GET /api/charities/me/documents`, `POST /api/charities/me/documents/upload-url`, `POST /api/charities/me/documents`, `POST/DELETE /api/charities/{id}/follow`).
  - Extended `UserModerationHandler` to process `admin.charity.approved` and `admin.charity.rejected` idempotently, updating `users.charity_status` and `charity_documents.status` / `rejection_reason`.
  - Added `CharityAndAffiliationTests` to `Hawli.UserService.Tests`.
- **Files Created / Modified**:
  - `src/Services/UserService/Hawli.UserService/Domain/UserEntities.cs`
  - `src/Services/UserService/Hawli.UserService/Persistence/UserDbContext.cs`
  - `src/Services/UserService/Hawli.UserService/Charities/{StorageOptions,IPrivateStorageClient,CharityDtos,CharityService}.cs`
  - `src/Services/UserService/Hawli.UserService/Controllers/CharitiesController.cs`
  - `src/Services/UserService/Hawli.UserService/Messaging/UserModerationConsumer.cs`
  - `src/Services/UserService/Hawli.UserService/{Program.cs,appsettings.json}`
  - `tests/Hawli.UserService.Tests/CharityAndAffiliationTests.cs`
- **Verification Results**:
  - Build & Tests: `dotnet test Hawli.sln` -> `Hawli.BuildingBlocks.Tests` (8 passed, 0 failed), `Hawli.UserService.Tests` (13 passed, 0 failed)
  - Notes / Follow-Ups: EPIC-02 (`User Service`) is complete. Ready for `E03-T01` (API Gateway Routing, Auth & Rate Limiting).
