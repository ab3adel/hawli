# E05-T03: PayPal Orders API & Webhook Integration

- **Task ID**: `E05-T03`
- **Epic**: `EPIC-05` — Registered & Guest Donations with Direct Payouts
- **Status**: `implemented`
- **Depends On**: `E03-T02`, `E05-T02`
- **Target**: `Donator Service` (`donations`, `payment_webhook_events`, `outbox_messages`), `API Gateway (.NET YARP)`
- **PRD / HLD Refs**: PRD `FR-DON-01`–`FR-DON-06`, HLD §3.1, §3.4, §4.2, §5.1, §5.2, §6.1, §6.2, §7

## Summary
Replace the static `paypalLink` redirect with a backend **PayPal Orders / Checkout API** client in `Donator Service` and PayPal webhook signature verification in `API Gateway` reusing `ProcessPaymentWebhookCommand` (`hawli.commands` -> `payment.webhook` -> `donator.webhooks.q`). This locks the donation amount, currency, and donor visibility/comment metadata behind the scenes and confirms payment completion automatically via webhook.

## High-Level Acceptance Criteria
- `POST /api/donations/checkout` accepts an explicit `paymentMethod` (defaulting cleanly when omitted for backward compatibility) and, when `PayPal` is selected on an `Active` campaign configured for PayPal, creates a PayPal Order with the exact amount, currency, and `donationId` reference, persisting a `Pending` `donations` row with the PayPal order ID as `gateway_payment_id` and returning the PayPal approval URL.
- `API Gateway` verifies PayPal webhook headers/signatures on `POST /api/webhooks/payments/paypal` (rejecting invalid signatures with `401`) and publishes `ProcessPaymentWebhookCommand` to `donator.webhooks.q` without direct database writes.
- `PaymentWebhookHandler` in `Donator Service` extracts the PayPal order/capture correlation ID and processes PayPal completion, denial/failure, and refund events idempotently via `processed_messages` and `payment_webhook_events`, updating `donations.status` and staging `donation.succeeded` / `donation.failed` / `donation.refunded` to `outbox_messages`.
- Respects HLD §6.2 Single-Writer Table Ownership (`Donator Service` writes only `donations`, `payment_webhook_events`, `outbox_messages`, `processed_messages`; reads `posts` and `users` read-only) and only increments campaign totals/comments after verified webhook confirmation.

---

## Implementation Plan

### 1. Affected Projects & Files
- **Create**: `src/Services/DonatorService/Hawli.DonatorService/Checkout/PayPalOrdersClient.cs` — `PayPalOptions`, `IPayPalOrdersClient`, and `PayPalOrdersClient` (PayPal v2 Orders API client via `HttpClient` when credentials are configured, with deterministic local sandbox simulation fallback).
- **Modify**: `src/Services/DonatorService/Hawli.DonatorService/Checkout/DonationDtos.cs` — add `PaymentMethods` constants (`Card`, `PayPal`), optional `PaymentMethod` on `CreateCheckoutRequest`, and `PaymentMethod` on `CheckoutSessionResponse`.
- **Modify**: `src/Services/DonatorService/Hawli.DonatorService/Checkout/DonationService.cs` — route `CreateCheckoutAsync` between `IPaymentCheckoutClient` (`Card`) and `IPayPalOrdersClient` (`PayPal`), locking amount/currency/donationId on the backend.
- **Modify**: `src/Services/DonatorService/Hawli.DonatorService/Messaging/PaymentWebhookConsumer.cs` — support PayPal webhook `event_type` values (`PAYMENT.CAPTURE.COMPLETED`, `PAYMENT.CAPTURE.DENIED`, `PAYMENT.CAPTURE.REFUNDED`, `CHECKOUT.ORDER.COMPLETED`, `CHECKOUT.ORDER.VOIDED`) and extract PayPal order/resource IDs (`resource.supplementary_data.related_ids.order_id`, `resource.id`, `resource.custom_id`).
- **Modify**: `src/Services/DonatorService/Hawli.DonatorService/Program.cs` & `appsettings.json` — register `PayPalOptions` and `IPayPalOrdersClient` via `AddHttpClient`.
- **Create**: `src/Services/ApiGateway/Hawli.ApiGateway/Ingestion/PayPalWebhookVerifier.cs` — `PayPalWebhookOptions`, `IPayPalWebhookVerifier`, and `PayPalWebhookVerifier` (HMAC-SHA256 / PayPal signature verification).
- **Modify**: `src/Services/ApiGateway/Hawli.ApiGateway/Controllers/PaymentWebhookIngestionController.cs` — add `POST /api/webhooks/payments/paypal` (`AllowAnonymous`), verify PayPal signature, parse `id` and `event_type`, and publish `ProcessPaymentWebhookCommand` to `donator.webhooks.q`.
- **Modify**: `src/Services/ApiGateway/Hawli.ApiGateway/Program.cs` & `appsettings.json` — configure `PayPalWebhookOptions` and register `IPayPalWebhookVerifier`.
- **Modify**: `tests/Hawli.ApiGateway.Tests/GatewayProducersTests.cs` & `tests/Hawli.DonatorService.Tests/{DonationCheckoutTests,PaymentWebhookHandlerTests}.cs` — add unit/integration tests for PayPal checkout creation, gateway webhook ingestion (`200`, `401`, `400`), and idempotent PayPal webhook handling.

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `donations`, `payment_webhook_events`, `outbox_messages`, `processed_messages` (Owner: `Donator Service`). `API Gateway` performs zero DB writes.
- **Read-Only Tables Queried**: `posts` (Owner: `Poster Service`), `users` (Owner: `User Service`) — both excluded from migrations.
- **Migrations / Indexes**: `None` (`donations.gateway_payment_id` already stores provider order/payment IDs up to 150 chars with unique index `ux_donations_gateway_payment_id`).

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints**:
  - `POST /api/donations/checkout` (Auth: `Public` — accepts `paymentMethod`: `Card` | `PayPal`)
  - `POST /api/webhooks/payments/paypal` (Auth: `Public` — PayPal signature verified on raw body)
- **RabbitMQ Commands / Events**:
  - Publishes (`API Gateway`): `hawli.commands` -> `payment.webhook` (`ProcessPaymentWebhookCommand`)
  - Consumes (`Donator Service`): `donator.webhooks.q` (Idempotent via `processed_messages` + `payment_webhook_events`)
  - Publishes (`Donator Service` Outbox): `hawli.events` -> `donation.succeeded` / `donation.failed` / `donation.refunded`

### 4. Execution Steps
1. Add `PayPalOrdersClient.cs` and update `DonationDtos.cs`, `DonationService.cs`, `PaymentWebhookConsumer.cs`, `Program.cs`, and `appsettings.json` in `Hawli.DonatorService`.
2. Add `PayPalWebhookVerifier.cs` and extend `PaymentWebhookIngestionController.cs`, `Program.cs`, and `appsettings.json` in `Hawli.ApiGateway`.
3. Add comprehensive tests in `Hawli.DonatorService.Tests` and `Hawli.ApiGateway.Tests`.
4. Build and run unit/integration tests.

### 5. Verification Plan
- Build check: `dotnet build Hawli.sln --no-restore -c Release`
- Automated tests: `dotnet test tests\Hawli.DonatorService.Tests\Hawli.DonatorService.Tests.csproj --no-restore -c Release` and `dotnet test tests\Hawli.ApiGateway.Tests\Hawli.ApiGateway.Tests.csproj --no-restore -c Release`
- Acceptance criteria check: Verify PayPal order checkout creation, gateway `401`/`400`/`200` webhook responses, and idempotent `PaymentWebhookHandler` transitions + Outbox events.

---

## Implementation Summary

- **Completed On**: `2026-12-08`
- **Key Changes Delivered**:
  - Implemented `PayPalOrdersClient` (`IPayPalOrdersClient` + `PayPalOptions`) supporting PayPal v2 Orders API (`/v1/oauth2/token` + `/v2/checkout/orders`) with deterministic sandbox simulation fallback.
  - Updated `DonationDtos` and `DonationService.CreateCheckoutAsync` to support `paymentMethod = "Card" | "PayPal"` while preserving backward-compatible fallback when `paymentMethod` is omitted.
  - Extended `PaymentWebhookIngestionController` with `POST /api/webhooks/payments/paypal` and `PayPalWebhookVerifier` (supporting PayPal transmission signature verification and HMAC-SHA256 simulation), publishing `ProcessPaymentWebhookCommand` into `donator.webhooks.q`.
  - Extended `PaymentWebhookHandler` to correlate PayPal order/capture IDs (`resource.supplementary_data.related_ids.order_id`, `resource.id`, `custom_id`) and process `PAYMENT.CAPTURE.COMPLETED`, `CHECKOUT.ORDER.COMPLETED`, `PAYMENT.CAPTURE.DENIED`, `PAYMENT.CAPTURE.DECLINED`, `CHECKOUT.ORDER.VOIDED`, and `PAYMENT.CAPTURE.REFUNDED` idempotently.
- **Files Created / Modified**:
  - `src/Services/DonatorService/Hawli.DonatorService/Checkout/PayPalOrdersClient.cs`
  - `src/Services/DonatorService/Hawli.DonatorService/Checkout/DonationDtos.cs`
  - `src/Services/DonatorService/Hawli.DonatorService/Checkout/DonationService.cs`
  - `src/Services/DonatorService/Hawli.DonatorService/Messaging/PaymentWebhookConsumer.cs`
  - `src/Services/DonatorService/Hawli.DonatorService/Program.cs`
  - `src/Services/DonatorService/Hawli.DonatorService/appsettings.json`
  - `src/Services/ApiGateway/Hawli.ApiGateway/Ingestion/PayPalWebhookVerifier.cs`
  - `src/Services/ApiGateway/Hawli.ApiGateway/Controllers/PaymentWebhookIngestionController.cs`
  - `src/Services/ApiGateway/Hawli.ApiGateway/Program.cs`
  - `src/Services/ApiGateway/Hawli.ApiGateway/appsettings.json`
  - `tests/Hawli.DonatorService.Tests/DonationCheckoutTests.cs`
  - `tests/Hawli.DonatorService.Tests/PaymentWebhookHandlerTests.cs`
  - `tests/Hawli.ApiGateway.Tests/GatewayProducersTests.cs`
- **Verification Results**:
  - Tests: `dotnet test tests\Hawli.DonatorService.Tests\Hawli.DonatorService.Tests.csproj --no-restore -c Release` -> 8 passed, 0 failed.
  - Tests: `dotnet test tests\Hawli.ApiGateway.Tests\Hawli.ApiGateway.Tests.csproj --no-restore -c Release` -> 16 passed, 0 failed.
  - Notes / Follow-Ups: `E05-T04` builds on top of `DonationService` and `PaymentWebhookHandler` for Open Banking (PIS) IBAN transfers.
