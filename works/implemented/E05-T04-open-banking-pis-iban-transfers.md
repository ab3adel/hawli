# E05-T04: Open Banking (PIS) Automated IBAN Bank Transfers & Webhooks

- **Task ID**: `E05-T04`
- **Epic**: `EPIC-05` — Registered & Guest Donations with Direct Payouts
- **Status**: `implemented`
- **Depends On**: `E05-T03`
- **Target**: `Donator Service` (`donations`, `payment_webhook_events`, `outbox_messages`), `API Gateway (.NET YARP)`
- **PRD / HLD Refs**: PRD `FR-DON-01`–`FR-DON-06`, HLD §3.1, §3.4, §4.2, §5.1, §5.2, §6.1, §6.2, §7

## Summary
Integrate an **Open Banking / Payment Initiation Service (PIS)** client in `Donator Service` so donors can initiate direct bank-to-bank transfers to a campaign's `posts.bank_iban` with the exact amount, currency, beneficiary IBAN/name, and `donationId` remittance reference locked behind the scenes, paired with PIS webhook signature verification in `API Gateway` feeding `donator.webhooks.q`.

## High-Level Acceptance Criteria
- `DonatorPostReadModel` projects `posts.bank_iban` (read-only, excluded from migrations per HLD §6.2), and `POST /api/donations/checkout` supports `paymentMethod = "BankTransferPis"` on `Active` campaigns with a configured `bankIban`, creating a PIS payment initiation session with pre-filled amount, currency, recipient IBAN, and `donationId` reference and returning the bank authorization URL.
- `API Gateway` verifies PIS webhook signatures on `POST /api/webhooks/payments/pis` (rejecting invalid signatures with `401`) and publishes `ProcessPaymentWebhookCommand` to `donator.webhooks.q`.
- `PaymentWebhookHandler` in `Donator Service` processes PIS settled/executed, failed/rejected, and refunded/reversed events idempotently via `processed_messages` and `payment_webhook_events`, updating `donations.status` and staging `donation.succeeded` / `donation.failed` / `donation.refunded` to `outbox_messages`.
- Unconfirmed or abandoned bank authorizations remain `Pending` / `Failed` and never inflate `raisedAmount`, `donorCount`, or public supporter comments.

---

## Implementation Plan

### 1. Affected Projects & Files
- **Create**: `src/Services/DonatorService/Hawli.DonatorService/Checkout/PisInitiationClient.cs` — `PisOptions`, `IPisInitiationClient`, and `PisInitiationClient` (Open Banking PIS REST client via `HttpClient` when credentials are configured, with deterministic local sandbox simulation fallback).
- **Modify**: `src/Services/DonatorService/Hawli.DonatorService/Domain/DonatorEntities.cs` & `Persistence/DonatorDbContext.cs` — project read-only `posts.bank_iban` on `DonatorPostReadModel`.
- **Modify**: `src/Services/DonatorService/Hawli.DonatorService/Checkout/DonationDtos.cs` & `DonationService.cs` — add `PaymentMethods.BankTransferPis` and support PIS checkout initiation using `post.BankIban` and `creator.FullName`.
- **Modify**: `src/Services/DonatorService/Hawli.DonatorService/Messaging/PaymentWebhookConsumer.cs` — handle PIS webhook event types (`payment_executed`, `payment_settled`, `pis.payment.settled`, `pis.payment.failed`, `pis.payment.cancelled`, `pis.payment.refunded`) and extract `payment_id` / `resource_id` / `metadata.donation_id`.
- **Modify**: `src/Services/DonatorService/Hawli.DonatorService/Program.cs` & `appsettings.json` — register `PisOptions` and `IPisInitiationClient` via `AddHttpClient`.
- **Create**: `src/Services/ApiGateway/Hawli.ApiGateway/Ingestion/PisWebhookVerifier.cs` — `PisWebhookOptions`, `IPisWebhookVerifier`, and `PisWebhookVerifier` (HMAC-SHA256 constant-time verification).
- **Modify**: `src/Services/ApiGateway/Hawli.ApiGateway/Controllers/PaymentWebhookIngestionController.cs`, `Program.cs`, & `appsettings.json` — add `POST /api/webhooks/payments/pis` (`AllowAnonymous`), verify signature, and publish `ProcessPaymentWebhookCommand` to `donator.webhooks.q`.
- **Modify**: `tests/Hawli.ApiGateway.Tests/GatewayProducersTests.cs` & `tests/Hawli.DonatorService.Tests/{DonationCheckoutTests,PaymentWebhookHandlerTests}.cs` — add tests for PIS checkout initiation, gateway PIS webhook (`200`, `401`), and idempotent PIS webhook processing.

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `donations`, `payment_webhook_events`, `outbox_messages`, `processed_messages` (Owner: `Donator Service`). `API Gateway` performs zero DB writes.
- **Read-Only Tables Queried**: `posts` (`bank_iban`, `paypal_link`, `status`, `currency`, `deadline`, `creator_id` — Owner: `Poster Service`), `users` (Owner: `User Service`) — both excluded from migrations.
- **Migrations / Indexes**: `None`.

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints**:
  - `POST /api/donations/checkout` (Auth: `Public` — accepts `paymentMethod`: `Card` | `PayPal` | `BankTransferPis`)
  - `POST /api/webhooks/payments/pis` (Auth: `Public` — PIS webhook signature verified on raw body)
- **RabbitMQ Commands / Events**:
  - Publishes (`API Gateway`): `hawli.commands` -> `payment.webhook` (`ProcessPaymentWebhookCommand`)
  - Consumes (`Donator Service`): `donator.webhooks.q`
  - Publishes (`Donator Service` Outbox): `hawli.events` -> `donation.succeeded` / `donation.failed` / `donation.refunded`

### 4. Execution Steps
1. Extend `DonatorPostReadModel` + `DonatorDbContext`, create `PisInitiationClient.cs`, and wire `BankTransferPis` in `DonationDtos.cs`, `DonationService.cs`, `PaymentWebhookConsumer.cs`, `Program.cs`, and `appsettings.json`.
2. Create `PisWebhookVerifier.cs` and add `POST /api/webhooks/payments/pis` in `PaymentWebhookIngestionController.cs` + `Program.cs` / `appsettings.json`.
3. Add unit/integration tests in `Hawli.DonatorService.Tests` and `Hawli.ApiGateway.Tests` and run verification.

### 5. Verification Plan
- Build check: `dotnet build Hawli.sln --no-restore -c Release`
- Automated tests: `dotnet test tests\Hawli.DonatorService.Tests\Hawli.DonatorService.Tests.csproj --no-restore -c Release` and `dotnet test tests\Hawli.ApiGateway.Tests\Hawli.ApiGateway.Tests.csproj --no-restore -c Release`
- Acceptance criteria check: Verify PIS initiation pre-fills `bankIban` + amount, gateway rejects invalid PIS signatures with `401`, and valid PIS webhooks transition `donations` and stage Outbox events idempotently.

---

## Implementation Summary

- **Completed On**: `2026-12-08`
- **Key Changes Delivered**:
  - Projected read-only `posts.bank_iban` on `DonatorPostReadModel` (excluded from migrations per HLD §6.2).
  - Implemented `PisInitiationClient` (`IPisInitiationClient` + `PisOptions`) supporting Open Banking PIS `/connect/token` + `/v3/payments` with beneficiary IBAN, locked amount/currency, `HWL-...` remittance reference, and deterministic sandbox simulation fallback.
  - Added `PaymentMethods.BankTransferPis` to `DonationDtos` and `DonationService.CreateCheckoutAsync`.
  - Added `PisWebhookVerifier` and `POST /api/webhooks/payments/pis` in `PaymentWebhookIngestionController`, plus PIS event/ID extraction in `PaymentWebhookHandler`.
- **Files Created / Modified**:
  - `src/Services/DonatorService/Hawli.DonatorService/Checkout/PisInitiationClient.cs`
  - `src/Services/DonatorService/Hawli.DonatorService/Domain/DonatorEntities.cs`
  - `src/Services/DonatorService/Hawli.DonatorService/Persistence/DonatorDbContext.cs`
  - `src/Services/DonatorService/Hawli.DonatorService/Checkout/DonationDtos.cs`
  - `src/Services/DonatorService/Hawli.DonatorService/Checkout/DonationService.cs`
  - `src/Services/DonatorService/Hawli.DonatorService/Messaging/PaymentWebhookConsumer.cs`
  - `src/Services/DonatorService/Hawli.DonatorService/Program.cs`
  - `src/Services/DonatorService/Hawli.DonatorService/appsettings.json`
  - `src/Services/ApiGateway/Hawli.ApiGateway/Ingestion/PisWebhookVerifier.cs`
  - `src/Services/ApiGateway/Hawli.ApiGateway/Controllers/PaymentWebhookIngestionController.cs`
  - `src/Services/ApiGateway/Hawli.ApiGateway/Program.cs`
  - `src/Services/ApiGateway/Hawli.ApiGateway/appsettings.json`
  - `tests/Hawli.DonatorService.Tests/DonationCheckoutTests.cs`
  - `tests/Hawli.DonatorService.Tests/PaymentWebhookHandlerTests.cs`
  - `tests/Hawli.ApiGateway.Tests/GatewayProducersTests.cs`
- **Verification Results**:
  - Tests: `dotnet test tests\Hawli.DonatorService.Tests\Hawli.DonatorService.Tests.csproj --no-restore -c Release` -> 10 passed, 0 failed.
  - Tests: `dotnet test tests\Hawli.ApiGateway.Tests\Hawli.ApiGateway.Tests.csproj --no-restore -c Release` -> 18 passed, 0 failed.
  - Notes / Follow-Ups: `E08-T05` exposes `Card`, `PayPal`, and `BankTransferPis` in the Angular checkout flow.
