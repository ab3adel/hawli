# Hawli — Epics & Task Backlog (`works/`)

Derived from [PRD.md](../docs/PRD.md) (v1.4) and [HLD.md](../docs/HLD.md) (v1.4).

## Directory Lifecycle
- `works/pending/` — Shallow task definitions awaiting detailed planning.
- `works/planned/` — Tasks expanded with a concrete technical implementation plan.
- `works/implemented/` — Completed and verified tasks.

> Agents: Always read and follow [`.agents/skills/works-task-lifecycle/SKILL.md`](../.agents/skills/works-task-lifecycle/SKILL.md) before picking, planning, or implementing any task.

---

## Epics Overview

| Epic ID | Epic Name | Primary Target | Tasks |
| :--- | :--- | :--- | :--- |
| **EPIC-01** | Platform Foundation & Shared Infrastructure | Monorepo, Docker, RabbitMQ & PostgreSQL Building Blocks | `E01-T01`, `E01-T02` |
| **EPIC-02** | Identity, Profiles, Charity Verification & Affiliation | `User Service` | `E02-T01`, `E02-T02`, `E02-T03` |
| **EPIC-03** | Edge Routing & High-Pressure Queue Ingestion | `API Gateway (.NET YARP)` | `E03-T01`, `E03-T02` |
| **EPIC-04** | Campaigns, Media & Community Engagement | `Poster Service` | `E04-T01`, `E04-T02`, `E04-T03` |
| **EPIC-05** | Registered & Guest Donations with Direct Payouts | `Donator Service` | `E05-T01`, `E05-T02`, `E05-T03`, `E05-T04` |
| **EPIC-06** | Moderation, Charity Approval & Analytics | `Admin & Reporting Service` | `E06-T01`, `E06-T02`, `E06-T03` |
| **EPIC-07** | Event-Driven Alerts & Charity Broadcasts | `Notification Service` | `E07-T01` |
| **EPIC-08** | Angular Web Application (User, Guest & Admin Views) | `Angular SPA` | `E08-T01`, `E08-T02`, `E08-T03`, `E08-T04`, `E08-T05` |

---

## Task Tracker

| Task ID | File Name | Epic | Depends On | Status |
| :--- | :--- | :--- | :--- | :--- |
| `E01-T01` | `E01-T01-monorepo-and-docker-infra.md` | EPIC-01 | None | `implemented` |
| `E01-T02` | `E01-T02-shared-messaging-and-db-contracts.md` | EPIC-01 | `E01-T01` | `implemented` |
| `E02-T01` | `E02-T01-auth-individual-and-charity-signup.md` | EPIC-02 | `E01-T02` | `implemented` |
| `E02-T02` | `E02-T02-user-profiles-and-payout-onboarding.md` | EPIC-02 | `E02-T01` | `implemented` |
| `E02-T03` | `E02-T03-charity-documents-and-affiliation.md` | EPIC-02 | `E02-T01` | `implemented` |
| `E03-T01` | `E03-T01-api-gateway-routing-auth-and-rate-limiting.md` | EPIC-03 | `E01-T02`, `E02-T01` | `implemented` |
| `E03-T02` | `E03-T02-gateway-high-pressure-rabbitmq-producers.md` | EPIC-03 | `E03-T01` | `implemented` |
| `E04-T01` | `E04-T01-post-queue-consumer-and-media-presigning.md` | EPIC-04 | `E01-T02`, `E02-T03`, `E03-T02` | `implemented` |
| `E04-T02` | `E04-T02-campaign-feeds-following-and-lifecycle.md` | EPIC-04 | `E04-T01` | `implemented` |
| `E04-T03` | `E04-T03-comments-shares-and-post-event-handlers.md` | EPIC-04 | `E04-T01` | `implemented` |
| `E05-T01` | `E05-T01-donation-checkout-guest-and-registered.md` | EPIC-05 | `E02-T02`, `E04-T01` | `implemented` |
| `E05-T02` | `E05-T02-payment-webhook-consumer-and-outbox.md` | EPIC-05 | `E03-T02`, `E05-T01` | `implemented` |
| `E05-T03` | `E05-T03-paypal-orders-api-and-webhook.md` | EPIC-05 | `E03-T02`, `E05-T02` | `implemented` |
| `E05-T04` | `E05-T04-open-banking-pis-iban-transfers.md` | EPIC-05 | `E05-T03` | `implemented` |
| `E06-T01` | `E06-T01-user-reports-and-platform-issues.md` | EPIC-06 | `E02-T01`, `E04-T01` | `implemented` |
| `E06-T02` | `E06-T02-admin-charity-verification-and-moderation.md` | EPIC-06 | `E02-T03`, `E06-T01` | `implemented` |
| `E06-T03` | `E06-T03-admin-statistics-dashboard-api.md` | EPIC-06 | `E05-T02`, `E06-T02` | `implemented` |
| `E07-T01` | `E07-T01-notification-event-consumers-and-charity-fanout.md` | EPIC-07 | `E02-T03`, `E04-T01`, `E05-T02`, `E06-T02` | `implemented` |
| `E08-T01` | `E08-T01-angular-core-auth-and-profiles.md` | EPIC-08 | `E02-T02`, `E02-T03`, `E03-T01` | `implemented` |
| `E08-T02` | `E08-T02-angular-campaigns-following-and-create-post.md` | EPIC-08 | `E04-T02`, `E04-T03`, `E08-T01` | `implemented` |
| `E08-T03` | `E08-T03-angular-guest-and-user-checkout.md` | EPIC-08 | `E05-T02`, `E08-T02` | `implemented` |
| `E08-T04` | `E08-T04-angular-notifications-and-admin-portal.md` | EPIC-08 | `E06-T03`, `E07-T01`, `E08-T01` | `implemented` |
| `E08-T05` | `E08-T05-angular-paypal-and-pis-checkout-methods.md` | EPIC-08 | `E05-T03`, `E05-T04`, `E08-T03` | `implemented` |
