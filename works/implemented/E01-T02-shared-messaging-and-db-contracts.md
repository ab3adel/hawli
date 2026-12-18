# E01-T02: Shared Messaging, Outbox & Database Building Blocks

- **Task ID**: `E01-T02`
- **Epic**: `EPIC-01` — Platform Foundation & Shared Infrastructure
- **Status**: `implemented`
- **Depends On**: `E01-T01`
- **Target**: Shared `.NET` library & `hawli_db` baseline infrastructure tables
- **PRD / HLD Refs**: PRD §6, HLD §5.1, §5.2, §6.2, §9

## Summary
Provide reusable C# abstractions for RabbitMQ topology declaration (`hawli.commands`, `hawli.events`, `hawli.dlx`), publisher confirms, the transactional Outbox publisher (`outbox_messages`), consumer idempotency (`processed_messages`), and correlation ID propagation across HTTP and RabbitMQ headers.

## High-Level Acceptance Criteria
- Durable exchanges, queues, retry policies, and dead-letter queues (`*.dlq`) can be declared declaratively by producers and consumers.
- Shared Outbox and `processed_messages` idempotency helpers work within EF Core / Npgsql transactions on the shared PostgreSQL database.
- Shared integration command and domain event contracts are defined without coupling service domain logic.
- `X-Correlation-Id` flows from HTTP requests into RabbitMQ message headers and structured logs.

---

## Implementation Plan

### 1. Affected Projects & Files
- **Modify**: `src/BuildingBlocks/Hawli.BuildingBlocks/Hawli.BuildingBlocks.csproj` — add `RabbitMQ.Client`, `Microsoft.EntityFrameworkCore`, and `Npgsql.EntityFrameworkCore.PostgreSQL` package references.
- **Create**: `src/BuildingBlocks/Hawli.BuildingBlocks/Observability/` — `ICorrelationIdAccessor`, `CorrelationIdAccessor`, and `CorrelationIdMiddleware` for `X-Correlation-Id` propagation and logger scope enrichment.
- **Create**: `src/BuildingBlocks/Hawli.BuildingBlocks/Contracts/` — `HawliTopology` constants, `CreatePostCommand`, `ProcessPaymentWebhookCommand`, and domain event records (`PostCreatedEvent`, `CommentCreatedEvent`, `DonationSucceededEvent`, `DonationRefundedEvent`, `CharityApprovedEvent`, `CharityRejectedEvent`, `PostDeletedByAdminEvent`, `UserBannedEvent`, `UserUnbannedEvent`, `ReportResolvedEvent`).
- **Create**: `src/BuildingBlocks/Hawli.BuildingBlocks/Messaging/` — `RabbitMqOptions`, `RabbitMqTopologyBuilder` (declares `hawli.commands`, `hawli.events`, `hawli.dlx`, durable queues, and `*.dlq`), `IMessagePublisher` / `RabbitMqPublisher` (publisher confirms + `X-Correlation-Id` header), and `RabbitMqConsumerBase<T>` (manual ack, `prefetchCount`, 3-attempt exponential backoff, DLQ routing).
- **Create**: `src/BuildingBlocks/Hawli.BuildingBlocks/Persistence/` — `OutboxMessage`, `ProcessedMessage`, `HawliModelBuilderExtensions` (`outbox_messages`, `processed_messages`), `OutboxWriter`, `OutboxPublisherWorker<TDbContext>`, and `ProcessedMessageStore`.
- **Create**: `tests/Hawli.BuildingBlocks.Tests/Hawli.BuildingBlocks.Tests.csproj` — xUnit test suite covering topology, contracts, EF Core model mappings, idempotency/outbox helpers, and correlation ID middleware.

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `outbox_messages`, `processed_messages` (Owner: All Event-Driven Services per HLD §6.2; shared EF Core entity mappings provided in `Hawli.BuildingBlocks`).
- **Read-Only Tables Queried**: `None`
- **Migrations / Indexes**:
  - `outbox_messages`: `INDEX(published_at NULLS FIRST)` (`IX_outbox_messages_published_at`).
  - `processed_messages`: `PRIMARY KEY(message_id, consumer)`.

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints**: `None` (middleware propagates `X-Correlation-Id` across all HTTP endpoints).
- **RabbitMQ Commands / Events**:
  - Exchanges: `hawli.commands` (`direct`), `hawli.events` (`topic`), `hawli.dlx` (`direct`).
  - Queues & DLQs: `poster.create-post.q`, `donator.webhooks.q`, `notification.events.q`, `poster.donations.q`, `poster.moderation.q`, `user.moderation.q` and corresponding `*.dlq` queues.
  - Shared contract records defined in `Hawli.BuildingBlocks.Contracts`.

### 4. Execution Steps
1. Add NuGet packages (`RabbitMQ.Client`, `Microsoft.EntityFrameworkCore`, `Npgsql.EntityFrameworkCore.PostgreSQL`) to `Hawli.BuildingBlocks.csproj`.
2. Implement `Observability` (`CorrelationIdAccessor`, `CorrelationIdMiddleware`).
3. Implement `Contracts` (topology constants, command records, domain event records).
4. Implement `Messaging` (RabbitMQ connection/options, topology declaration with DLQs, publisher with confirms, consumer base with retry/backoff and idempotency hook).
5. Implement `Persistence` (`OutboxMessage`, `ProcessedMessage`, EF Core configuration, `OutboxWriter`, `OutboxPublisherWorker`, `ProcessedMessageStore`).
6. Create `tests/Hawli.BuildingBlocks.Tests`, add to `Hawli.sln`, restore packages, and run `dotnet build` and `dotnet test`.

### 5. Verification Plan
- Build check: `dotnet build Hawli.sln --no-restore`
- Automated tests: `dotnet test Hawli.sln --no-restore`
- Acceptance criteria check: Verify `hawli.commands`, `hawli.events`, `hawli.dlx`, and `*.dlq` declarations, `outbox_messages` and `processed_messages` EF Core schema/idempotency, shared contracts, and `X-Correlation-Id` propagation.

---

## Implementation Summary

- **Completed On**: `2026-12-06`
- **Key Changes Delivered**:
  - Added `HawliTopology` and shared integration commands (`CreatePostCommand`, `ProcessPaymentWebhookCommand`) and domain events (`PostCreatedEvent`, `CommentCreatedEvent`, `DonationSucceededEvent`, `DonationRefundedEvent`, `CharityApprovedEvent`, `CharityRejectedEvent`, `PostDeletedByAdminEvent`, `UserBannedEvent`, `UserUnbannedEvent`, `ReportResolvedEvent`) in `Hawli.BuildingBlocks.Contracts`.
  - Implemented `RabbitMqOptions`, `RabbitMqConnectionProvider`, `RabbitMqTopologyBuilder` (`hawli.commands`, `hawli.events`, `hawli.dlx`, durable queues + `*.dlq`), `RabbitMqPublisher` (publisher confirms + `X-Correlation-Id` headers), and `RabbitMqConsumerBase<T>` (bounded prefetch, 3-attempt exponential backoff, DLQ routing).
  - Implemented `OutboxMessage`, `ProcessedMessage`, `HawliModelBuilderExtensions` (`outbox_messages`, `processed_messages`), `OutboxWriter`, `ProcessedMessageStore`, and `OutboxPublisherWorker<TDbContext>`.
  - Implemented `CorrelationIdAccessor` and `CorrelationIdMiddleware` for `X-Correlation-Id` propagation across HTTP requests, RabbitMQ headers, and structured logger scopes.
  - Added `tests/Hawli.BuildingBlocks.Tests` covering topology/contracts, correlation ID middleware, EF Core mappings, outbox staging/flushing, and consumer idempotency.
- **Files Created / Modified**:
  - `src/BuildingBlocks/Hawli.BuildingBlocks/Hawli.BuildingBlocks.csproj`, `BuildingBlocksExtensions.cs`
  - `src/BuildingBlocks/Hawli.BuildingBlocks/Contracts/{HawliTopology,IntegrationCommands,DomainEvents}.cs`
  - `src/BuildingBlocks/Hawli.BuildingBlocks/Observability/{CorrelationIdAccessor,CorrelationIdMiddleware}.cs`
  - `src/BuildingBlocks/Hawli.BuildingBlocks/Messaging/{RabbitMqOptions,RabbitMqConnectionProvider,RabbitMqTopologyBuilder,RabbitMqPublisher,RabbitMqConsumerBase}.cs`
  - `src/BuildingBlocks/Hawli.BuildingBlocks/Persistence/{OutboxEntities,HawliModelBuilderExtensions,OutboxAndIdempotencyHelpers,OutboxPublisherWorker}.cs`
  - `tests/Hawli.BuildingBlocks.Tests/{Hawli.BuildingBlocks.Tests.csproj,TopologyAndContractsTests.cs,CorrelationIdMiddlewareTests.cs,OutboxAndIdempotencyTests.cs}`
  - `Hawli.sln`
- **Verification Results**:
  - Build: `dotnet build Hawli.sln --no-restore` -> `Build succeeded. 0 Warning(s), 0 Error(s)`
  - Tests: `dotnet test Hawli.sln --no-build` -> `Passed! - Failed: 0, Passed: 8, Skipped: 0, Total: 8`
  - Notes / Follow-Ups: Ready for `E02-T01` (User Service auth & signup) and `E03-T01` (API Gateway).
