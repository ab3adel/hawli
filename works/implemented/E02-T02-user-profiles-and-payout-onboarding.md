# E02-T02: User Profiles & Connected Payout Account Onboarding

- **Task ID**: `E02-T02`
- **Epic**: `EPIC-02` — Identity, Profiles, Charity Verification & Affiliation
- **Status**: `implemented`
- **Depends On**: `E02-T01`
- **Target**: `User Service` (`users`, `user_social_links`)
- **PRD / HLD Refs**: PRD `FR-USR-04`, `FR-USR-05`, `FR-USR-07`, HLD §3.2, §6.1, §7

## Summary
Implement public and self-service user/charity profile endpoints (name, bio/mission, contact details, study info for Individuals, social media links) along with external payment gateway connected-account onboarding links and webhook updates for `payout_status`.

## High-Level Acceptance Criteria
- Authenticated users can view and update their profile fields and social media links.
- Public profile views display appropriate details (including Verified Charity badge and follower count for Approved Charities).
- Users can initiate payout onboarding (`POST /api/users/me/payout-onboarding`) and onboarding webhooks update `payout_account_id` and `payout_status` (`NotConnected`, `Pending`, `Verified`).

---

## Implementation Plan

### 1. Affected Projects & Files
- **Modify**: `src/Services/UserService/Hawli.UserService/Domain/UserEntities.cs` — add `UserSocialLink` entity, `SocialPlatforms` constants, and `SocialLinks` navigation property on `User`.
- **Modify**: `src/Services/UserService/Hawli.UserService/Persistence/UserDbContext.cs` — add `DbSet<UserSocialLink>` and `user_social_links` EF Core mapping.
- **Create**: `src/Services/UserService/Hawli.UserService/Profiles/` — `ProfileDtos.cs`, `ProfileService.cs` (public profile, self-profile, profile update, social links replacement).
- **Create**: `src/Services/UserService/Hawli.UserService/Payouts/` — `PayoutOptions.cs`, `IPayoutGatewayClient.cs` (`SimulatedPayoutGatewayClient`), `PayoutOnboardingService.cs`, `HmacSignatureVerifier.cs`.
- **Create**: `src/Services/UserService/Hawli.UserService/Controllers/UsersController.cs` — `GET /api/users/{id}`, `GET /api/users/me`, `PUT /api/users/me`, `PUT /api/users/me/socials`, `POST /api/users/me/payout-onboarding`.
- **Create**: `src/Services/UserService/Hawli.UserService/Controllers/PayoutWebhooksController.cs` — `POST /api/webhooks/payout-onboarding`.
- **Modify**: `src/Services/UserService/Hawli.UserService/Program.cs` & `appsettings.json` — register profile and payout services + configuration.
- **Create**: `tests/Hawli.UserService.Tests/ProfileAndPayoutTests.cs` — xUnit tests for profile CRUD, social links validation, Verified Charity badge, payout onboarding, and HMAC-verified webhook updates.

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `users`, `user_social_links` (Owner: `User Service`), `processed_messages` (for webhook idempotency).
- **Read-Only Tables Queried**: `None`
- **Migrations / Indexes**:
  - `user_social_links`: `INDEX(user_id)` (`ix_user_social_links_user_id`), FK `user_id -> users.id`.

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints**:
  - `GET /api/users/{id}` (Auth: `Public`)
  - `GET /api/users/me` (Auth: `User`)
  - `PUT /api/users/me` (Auth: `User`)
  - `PUT /api/users/me/socials` (Auth: `User`)
  - `POST /api/users/me/payout-onboarding` (Auth: `User`)
  - `POST /api/webhooks/payout-onboarding` (Auth: `Gateway HMAC Signature`)
- **RabbitMQ Commands / Events**: `None`

### 4. Execution Steps
1. Add `UserSocialLink` entity and update `UserDbContext`.
2. Implement `ProfileService` and `UsersController`.
3. Implement `PayoutOptions`, `IPayoutGatewayClient`, `HmacSignatureVerifier`, `PayoutOnboardingService`, and `PayoutWebhooksController`.
4. Wire DI in `Program.cs` and `appsettings.json`.
5. Add unit tests in `Hawli.UserService.Tests` and run `dotnet test Hawli.sln`.

### 5. Verification Plan
- Build check: `dotnet build Hawli.sln --no-restore`
- Automated tests: `dotnet test Hawli.sln --no-build`
- Acceptance criteria check: Verify self/public profile views, Verified Charity badge + follower count, social links validation, payout onboarding link generation, and HMAC-verified webhook `payout_status` transitions.

---

## Implementation Summary

- **Completed On**: `2026-12-06`
- **Key Changes Delivered**:
  - Added `UserSocialLink` entity and `SocialPlatforms` constants, and mapped `user_social_links` in `UserDbContext`.
  - Implemented `ProfileService` and `UsersController` (`GET /api/users/{id}`, `GET /api/users/me`, `PUT /api/users/me`, `PUT /api/users/me/socials`) supporting `study_info` for Individuals, `IsVerifiedCharity` badge + `follower_count` for Approved Charities, and validated social links.
  - Implemented `PayoutOnboardingService`, `SimulatedPayoutGatewayClient`, `HmacSignatureVerifier`, `POST /api/users/me/payout-onboarding`, and `POST /api/webhooks/payout-onboarding` (HMAC-verified + idempotent via `processed_messages`).
  - Added `ProfileAndPayoutTests` to `Hawli.UserService.Tests`.
- **Files Created / Modified**:
  - `src/Services/UserService/Hawli.UserService/Domain/UserEntities.cs`
  - `src/Services/UserService/Hawli.UserService/Persistence/UserDbContext.cs`
  - `src/Services/UserService/Hawli.UserService/Profiles/{ProfileDtos,ProfileService}.cs`
  - `src/Services/UserService/Hawli.UserService/Payouts/{PayoutOptions,IPayoutGatewayClient,HmacSignatureVerifier,PayoutOnboardingService}.cs`
  - `src/Services/UserService/Hawli.UserService/Controllers/{UsersController,PayoutWebhooksController}.cs`
  - `src/Services/UserService/Hawli.UserService/{Program.cs,appsettings.json}`
  - `tests/Hawli.UserService.Tests/ProfileAndPayoutTests.cs`
- **Verification Results**:
  - Build & Tests: `dotnet test Hawli.sln` -> `Hawli.BuildingBlocks.Tests` (8 passed, 0 failed), `Hawli.UserService.Tests` (11 passed, 0 failed)
  - Notes / Follow-Ups: Ready for `E02-T03` (Charity Documents & Affiliation).
