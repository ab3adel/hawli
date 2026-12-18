# E05-T02: Queued Payment Webhook Consumer & Transactional Outbox

- **Task ID**: `E05-T02`
- **Epic**: `EPIC-05` — Registered & Guest Donations with Direct Payouts
- **Status**: `implemented`
- **Depends On**: `E03-T02`, `E05-T01`
- **Target**: `Donator Service` (`donations`, `payment_webhook_events`, `outbox_messages`)
- **PRD / HLD Refs**: PRD `FR-DON-05`, §6, HLD §1, §3.4, §4.2, §5.1, §5.2

## Summary
Implement the `Donator Service` `BackgroundService` worker that drains `donator.webhooks.q` at controlled concurrency, processes payment provider webhook events idempotently, updates `donations.status`, and emits `donation.succeeded` / `donation.failed` / `donation.refunded` via the transactional Outbox.

## High-Level Acceptance Criteria
- Duplicate webhook deliveries are safely deduplicated via `payment_webhook_events` / `processed_messages` without double-counting donations or duplicating donor comments.
- Verified `payment_succeeded` events transition the donation to `Succeeded` and emit `donation.succeeded` (carrying any non-anonymous display name and `supporter_comment` for `Poster Service`).
- Failed and refunded payment events update `donations.status` and emit corresponding domain events.

---

## Implementation Plan

### 1. Affected Projects & Files
- **Modify**: `src/Services/DonatorService/Hawli.DonatorService/Domain/DonatorEntities.cs` — add `PaymentWebhookEvent` entity (`payment_webhook_events`).
- **Modify**: `src/Services/DonatorService/Hawli.DonatorService/Persistence/DonatorDbContext.cs` — add `DbSet<PaymentWebhookEvent>` and EF Core mapping (`ux_payment_webhook_events_gateway_event_id`).
- **Create**: `src/Services/DonatorService/Hawli.DonatorService/Messaging/PaymentWebhookConsumer.cs` — `PaymentWebhookHandler` (deduplicates via `processed_messages` + `payment_webhook_events`, updates `donations.status`, stages `DonationSucceededEvent` / `DonationRefundedEvent` / `donation.failed` to Outbox) and `PaymentWebhookConsumer` (`donator.webhooks.q`).
- **Modify**: `src/Services/DonatorService/Hawli.DonatorService/Program.cs` — register `PaymentWebhookHandler`, `PaymentWebhookConsumer`, and `AddHawliOutboxPublisher<DonatorDbContext>()`.
- **Create**: `tests/Hawli.DonatorService.Tests/PaymentWebhookHandlerTests.cs` — xUnit tests for `payment.succeeded` (named + guest comment + secret masking), duplicate webhook deduplication, `payment.failed`, and `charge.refunded`.

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `donations`, `payment_webhook_events` (Owner: `Donator Service`), `outbox_messages`, `processed_messages`.
- **Read-Only Tables Queried**: `users` (for registered donor `full_name`).
- **Migrations / Indexes**:
  - `payment_webhook_events`: `UNIQUE(gateway_event_id)` (`ux_payment_webhook_events_gateway_event_id`).

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints**: `None`
- **RabbitMQ Commands / Events**:
  - Consumes: `donator.webhooks.q` (`hawli.commands` -> `payment.webhook`, `ProcessPaymentWebhookCommand`) (Idempotent via `processed_messages` + `payment_webhook_events`: `Yes`)
  - Publishes: `hawli.events` -> `donation.succeeded` (`DonationSucceededEvent`), `donation.refunded` (`DonationRefundedEvent`), `donation.failed` (Outbox: `Yes`)

### 4. Execution Steps
1. Add `PaymentWebhookEvent` to `DonatorEntities.cs` and `DonatorDbContext.cs`.
2. Implement `PaymentWebhookHandler` and `PaymentWebhookConsumer`.
3. Register handler, consumer, and `OutboxPublisherWorker<DonatorDbContext>` in `Program.cs`.
4. Add unit tests in `PaymentWebhookHandlerTests.cs` and run `dotnet test Hawli.sln`.

### 5. Verification Plan
- Build check: `dotnet build Hawli.sln --no-restore`
- Automated tests: `dotnet test Hawli.sln --no-build`
- Acceptance criteria check: Verify duplicate webhook deduplication, `Succeeded` transition + `DonationSucceededEvent` outbox payload, and `Failed`/`Refunded` transitions.

---

## Implementation Summary

- **Completed On**: `2026-12-06`
- **Key Changes Delivered**:
  - Added `PaymentWebhookEvent` entity (`payment_webhook_events`) with `UNIQUE(gateway_event_id)` in `DonatorDbContext`.
  - Implemented `PaymentWebhookHandler` and `PaymentWebhookConsumer` (`donator.webhooks.q`) deduplicating via `processed_messages` and `payment_webhook_events`, transitioning `donations.status`, and staging `DonationSucceededEvent` (including non-anonymous display name & `supporter_comment`), `DonationRefundedEvent`, and `donation.failed` to `outbox_messages`.
  - Registered `AddHawliOutboxPublisher<DonatorDbContext>()` in `Program.cs`.
  - Added `PaymentWebhookHandlerTests` to `Hawli.DonatorService.Tests`.
- **Files Created / Modified**:
  - `src/Services/DonatorService/Hawli.DonatorService/Domain/DonatorEntities.cs`
  - `src/Services/DonatorService/Hawli.DonatorService/Persistence/DonatorDbContext.cs`
  - `src/Services/DonatorService/Hawli.DonatorService/Messaging/PaymentWebhookConsumer.cs`
  - `src/Services/DonatorService/Hawli.DonatorService/Program.cs`
  - `tests/Hawli.DonatorService.Tests/PaymentWebhookHandlerTests.cs`
- **Verification Results**:
  - Build & Tests: `dotnet test Hawli.sln` -> `Hawli.BuildingBlocks.Tests` (8), `Hawli.UserService.Tests` (13), `Hawli.PosterService.Tests` (10), `Hawli.DonatorService.Tests` (5), `Hawli.ApiGateway.Tests` (14) — 50 passed, 0 failed
  - Notes / Follow-Ups: EPIC-05 (`Donator Service`) is complete. Ready for `E06-T01` (`Admin & Reporting Service`: User Reports & Platform Issues).
