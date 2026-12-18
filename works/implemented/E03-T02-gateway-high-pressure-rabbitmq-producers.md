# E03-T02: API Gateway High-Pressure RabbitMQ Producers (Posts & Payment Webhooks)

- **Task ID**: `E03-T02`
- **Epic**: `EPIC-03` — Edge Routing & High-Pressure Queue Ingestion
- **Status**: `implemented`
- **Depends On**: `E03-T01`
- **Target**: `API Gateway (.NET YARP)`
- **PRD / HLD Refs**: PRD `FR-PST-03`, §6, HLD §1, §3.1, §4.1, §4.2, §5.1, §9

## Summary
Implement the two high-pressure asynchronous ingestion endpoints directly in the API Gateway: enqueueing `POST /api/posts` into `poster.create-post.q` (`202 Accepted`) and verifying HMAC signatures on `POST /api/webhooks/payments` before enqueueing into `donator.webhooks.q` (`200 OK`).

## High-Level Acceptance Criteria
- `POST /api/posts` validates authenticated user claims and request payload (required story & goal; optional title, deadline, media keys; no category field), publishes `CreatePostCommand` with publisher confirms, and returns `202 Accepted` with `submissionId`.
- `POST /api/webhooks/payments` verifies the payment gateway HMAC signature on the raw body (rejecting invalid signatures with `400/401`), publishes `ProcessPaymentWebhookCommand` to `donator.webhooks.q` with publisher confirms, and returns `200 OK`.

---

## Implementation Plan

### 1. Affected Projects & Files
- **Create**: `src/Services/ApiGateway/Hawli.ApiGateway/Ingestion/IngestionDtos.cs` — `SubmitPostRequest` (story, goalAmount, currency, optional title/deadline/mediaItems; no category), `SubmitPostResponse`.
- **Create**: `src/Services/ApiGateway/Hawli.ApiGateway/Ingestion/PaymentWebhookVerifier.cs` — `PaymentWebhookOptions` and `IPaymentWebhookSignatureVerifier` (HMAC-SHA256 constant-time verification).
- **Create**: `src/Services/ApiGateway/Hawli.ApiGateway/Controllers/PostIngestionController.cs` — `POST /api/posts` (`UserOrAdmin`), validates claims/payload, publishes `CreatePostCommand` to `hawli.commands` / `post.create`, returns `202 Accepted`.
- **Create**: `src/Services/ApiGateway/Hawli.ApiGateway/Controllers/PaymentWebhookIngestionController.cs` — `POST /api/webhooks/payments` (`AllowAnonymous`), verifies HMAC signature on raw body, publishes `ProcessPaymentWebhookCommand` to `hawli.commands` / `payment.webhook`, returns `200 OK`.
- **Modify**: `src/Services/ApiGateway/Hawli.ApiGateway/Program.cs` & `appsettings.json` — register controllers, `PaymentWebhookOptions`, and `IPaymentWebhookSignatureVerifier`, and map controllers before `MapReverseProxy()`.
- **Create**: `tests/Hawli.ApiGateway.Tests/GatewayProducersTests.cs` — integration tests verifying `POST /api/posts` (`202`, `401`, `403`, `400`) and `POST /api/webhooks/payments` (`200`, `401`, `400`).

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `None` (`API Gateway` publishes commands to RabbitMQ; no DB writes).
- **Read-Only Tables Queried**: `None`
- **Migrations / Indexes**: `N/A`

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints**:
  - `POST /api/posts` (Auth: `UserOrAdmin`) -> `202 Accepted`
  - `POST /api/webhooks/payments` (Auth: `Gateway HMAC Signature`) -> `200 OK`
- **RabbitMQ Commands / Events**:
  - Publishes: `hawli.commands` -> `post.create` (`CreatePostCommand`), `hawli.commands` -> `payment.webhook` (`ProcessPaymentWebhookCommand`) (Publisher Confirms: `Yes`)
  - Consumes: `None`

### 4. Execution Steps
1. Create `IngestionDtos.cs` and `PaymentWebhookVerifier.cs` in `Hawli.ApiGateway`.
2. Create `PostIngestionController.cs` and `PaymentWebhookIngestionController.cs`.
3. Register controllers and webhook verifier in `Program.cs` and `appsettings.json`.
4. Add `GatewayProducersTests.cs` in `Hawli.ApiGateway.Tests` and run `dotnet test Hawli.sln`.

### 5. Verification Plan
- Build check: `dotnet build Hawli.sln --no-restore`
- Automated tests: `dotnet test Hawli.sln --no-build`
- Acceptance criteria check: Verify `POST /api/posts` publishes `CreatePostCommand` and returns `202 Accepted` with `submissionId`, and `POST /api/webhooks/payments` verifies HMAC signature, publishes `ProcessPaymentWebhookCommand`, and returns `200 OK`.

---

## Implementation Summary

- **Completed On**: `2026-12-06`
- **Key Changes Delivered**:
  - Added `SubmitPostRequest` / `SubmitPostResponse` (required story & goal; optional title, deadline, mediaItems; no category field) and `PaymentWebhookSignatureVerifier` (HMAC-SHA256 verification).
  - Implemented `PostIngestionController` (`POST /api/posts`) enforcing `UserOrAdmin`, rejecting unapproved `Charity` accounts with `403 Forbidden`, publishing `CreatePostCommand` to `hawli.commands` (`post.create`) with publisher confirms, and returning `202 Accepted` with `submissionId`.
  - Implemented `PaymentWebhookIngestionController` (`POST /api/webhooks/payments`) verifying raw-body HMAC signatures (`401` on invalid), publishing `ProcessPaymentWebhookCommand` to `hawli.commands` (`payment.webhook`) with publisher confirms, and returning `200 OK`.
  - Added `GatewayProducersTests` verifying `202`, `403`, `401`, and `200` flows.
- **Files Created / Modified**:
  - `src/Services/ApiGateway/Hawli.ApiGateway/Ingestion/{IngestionDtos,PaymentWebhookVerifier}.cs`
  - `src/Services/ApiGateway/Hawli.ApiGateway/Controllers/{PostIngestionController,PaymentWebhookIngestionController}.cs`
  - `src/Services/ApiGateway/Hawli.ApiGateway/{Program.cs,appsettings.json}`
  - `tests/Hawli.ApiGateway.Tests/GatewayProducersTests.cs`
- **Verification Results**:
  - Build & Tests: `dotnet test Hawli.sln` -> `Hawli.BuildingBlocks.Tests` (8 passed, 0 failed), `Hawli.UserService.Tests` (13 passed, 0 failed), `Hawli.ApiGateway.Tests` (14 passed, 0 failed)
  - Notes / Follow-Ups: EPIC-03 (`API Gateway`) is complete. Ready for `E04-T01` (`Poster Service` queue consumer and media presigning).
