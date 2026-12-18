# E05-T01: Donation Checkout (Registered & Guest Modes) and Donor Queries

- **Task ID**: `E05-T01`
- **Epic**: `EPIC-05` — Registered & Guest Donations with Direct Payouts
- **Status**: `implemented`
- **Depends On**: `E02-T02`, `E04-T01`
- **Target**: `Donator Service` (`donations`)
- **PRD / HLD Refs**: PRD `FR-DON-01`–`FR-DON-04`, `FR-DON-06`, HLD §3.4, §4.2, §6.1, §7

## Summary
Implement synchronous checkout session creation (`POST /api/donations/checkout`) in `Donator Service` supporting both Registered Users and unauthenticated Guests, direct automatic payouts to the creator's connected payout account, all three donor visibility/comment modes, public donor wall queries, and personal donation history.

## High-Level Acceptance Criteria
- Checkout validates post is `Active` and creator payout account is `Verified`, creating a direct-payout checkout session/intent with the external payment provider.
- Supports Guest and Registered donor modes: (1) Secret/Anonymous (`is_anonymous = true`), (2) Name in Donations Only (`guest_name` or user name, no comment), and (3) Leave Comment with Name (`supporter_comment` stored pending payment verification).
- `GET /api/posts/{id}/donations` returns succeeded donations while strictly masking `donor_user_id`, `guest_email`, and secret donor names (`"Anonymous Supporter"`); `GET /api/donations/me` returns full history for authenticated users.

---

## Implementation Plan

### 1. Affected Projects & Files
- **Modify**: `src/Services/DonatorService/Hawli.DonatorService/Hawli.DonatorService.csproj` — add `Microsoft.AspNetCore.Authentication.JwtBearer` and `Microsoft.EntityFrameworkCore.Design`.
- **Create**: `src/Services/DonatorService/Hawli.DonatorService/Domain/DonatorEntities.cs` — `Donation`, `DonatorPostReadModel`, `DonatorUserReadModel`, and constants (`DonationStatuses`, `DonationVisibilities`).
- **Create**: `src/Services/DonatorService/Hawli.DonatorService/Persistence/DonatorDbContext.cs` — maps `donations`, read-only `posts` and `users`, `outbox_messages`, and `processed_messages`.
- **Create**: `src/Services/DonatorService/Hawli.DonatorService/Checkout/` — `PaymentGatewayOptions.cs`, `IPaymentCheckoutClient.cs` (`SimulatedPaymentCheckoutClient`), `DonationDtos.cs`, and `DonationService.cs` (checkout validation/creation, public donor wall, personal history).
- **Create**: `src/Services/DonatorService/Hawli.DonatorService/Controllers/DonationsController.cs` — `POST /api/donations/checkout`, `GET /api/posts/{id}/donations`, `GET /api/donations/me`.
- **Modify**: `src/Services/DonatorService/Hawli.DonatorService/Program.cs` & `appsettings.json` — wire `DonatorDbContext`, JWT auth, `AddHawliMessaging`, and `DonationService`.
- **Create**: `tests/Hawli.DonatorService.Tests/` — xUnit tests for guest & registered checkout, payout/post validation, all three visibility modes, PII masking on public donor wall, and personal donation history.
- **Modify**: `Hawli.sln` — add `Hawli.DonatorService.Tests`.

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `donations` (Owner: `Donator Service`).
- **Read-Only Tables Queried**: `posts` (Owner: `Poster Service`), `users` (Owner: `User Service`) — both excluded from migrations.
- **Migrations / Indexes**:
  - `donations`: `UNIQUE(gateway_payment_id)`, `INDEX(post_id, status)`, `INDEX(donor_user_id)`.

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints**:
  - `POST /api/donations/checkout` (Auth: `Public` - Guest or User)
  - `GET /api/posts/{id}/donations` (Auth: `Public`)
  - `GET /api/donations/me` (Auth: `User`)
- **RabbitMQ Commands / Events**: `None` (webhook consumer & `donation.succeeded` / `refunded` outbox added in `E05-T02`).

### 4. Execution Steps
1. Update `Hawli.DonatorService.csproj` and create `DonatorEntities.cs` and `DonatorDbContext.cs`.
2. Implement `IPaymentCheckoutClient`, `DonationService`, and `DonationsController`.
3. Wire DI, JWT auth, and configuration in `Program.cs` and `appsettings.json`.
4. Create `tests/Hawli.DonatorService.Tests`, add to `Hawli.sln`, restore, build, and run `dotnet test Hawli.sln`.

### 5. Verification Plan
- Build check: `dotnet build Hawli.sln --no-restore`
- Automated tests: `dotnet test Hawli.sln --no-build`
- Acceptance criteria check: Verify `Active` post & `Verified` payout checks, all 3 visibility modes for guest/registered donors, strict PII masking on `GET /api/posts/{id}/donations`, and `GET /api/donations/me`.

---

## Implementation Summary

- **Completed On**: `2026-12-06`
- **Key Changes Delivered**:
  - Added `Donation` and read-only `DonatorPostReadModel` / `DonatorUserReadModel` in `Hawli.DonatorService`, mapped in `DonatorDbContext` alongside `outbox_messages` and `processed_messages`.
  - Implemented `SimulatedPaymentCheckoutClient` (direct-payout session/intent creation), `DonationService`, and `DonationsController`:
    - `POST /api/donations/checkout` (Guest & Registered, validates `Active` post & `Verified` creator payout, supports `Secret`, `NameOnly`, and `NameAndComment` modes).
    - `GET /api/posts/{id}/donations` (public donor wall strictly masking `donor_user_id`, `guest_email`, and secret donor names as `"Anonymous Supporter"`).
    - `GET /api/donations/me` (authenticated personal donation history).
  - Added `tests/Hawli.DonatorService.Tests` (`DonationCheckoutTests`).
- **Files Created / Modified**:
  - `src/Services/DonatorService/Hawli.DonatorService/{Hawli.DonatorService.csproj,Program.cs,appsettings.json}`
  - `src/Services/DonatorService/Hawli.DonatorService/Domain/DonatorEntities.cs`
  - `src/Services/DonatorService/Hawli.DonatorService/Persistence/DonatorDbContext.cs`
  - `src/Services/DonatorService/Hawli.DonatorService/Checkout/{PaymentCheckoutClient,DonationDtos,DonationService}.cs`
  - `src/Services/DonatorService/Hawli.DonatorService/Controllers/DonationsController.cs`
  - `tests/Hawli.DonatorService.Tests/{Hawli.DonatorService.Tests.csproj,DonationCheckoutTests.cs}`
  - `Hawli.sln`
- **Verification Results**:
  - Build & Tests: `dotnet test Hawli.sln` -> `Hawli.BuildingBlocks.Tests` (8), `Hawli.UserService.Tests` (13), `Hawli.PosterService.Tests` (10), `Hawli.DonatorService.Tests` (3), `Hawli.ApiGateway.Tests` (14) — 48 passed, 0 failed
  - Notes / Follow-Ups: Ready for `E05-T02` (Payment Webhook Consumer & Outbox).
