# Card (Stripe) Checkout Flow

This document describes the end-to-end **Card / Gateway (Stripe)** donation checkout flow in Hawli, including all participating microservices, ports, messaging topics, and database interactions.

## Service Architecture Overview

```mermaid
flowchart LR
    Browser["Angular Web App (:4200)"]
    Gateway["Hawli.ApiGateway (:5000)"]
    Poster["Hawli.PosterService (:5020)"]
    Donator["Hawli.DonatorService (:5030)"]
    Notify["Hawli.NotificationService (:5050)"]
    Stripe["Stripe API & Hosted Checkout"]
    CLI["Stripe CLI (dev webhook tunnel)"]
    RMQ["RabbitMQ (:5672)"]
    PG["PostgreSQL (:5432)"]

    Browser -->|"GET /api/posts/{id}"| Gateway
    Browser -->|"POST /api/donations/checkout"| Gateway
    Browser -->|"Redirect to checkoutUrl"| Stripe

    Gateway -->|"YARP: poster-cluster"| Poster
    Gateway -->|"YARP: donator-cluster"| Donator

    Donator -->|"POST /v1/checkout/sessions"| Stripe
    Donator --> PG

    Stripe -->|"Webhook (dev: via CLI)"| CLI
    CLI -->|"POST /api/webhooks/payments"| Gateway
    Stripe -.->|"Webhook (prod)"| Gateway

    Gateway -->|"payment.webhook (hawli.commands)"| RMQ
    RMQ -->|"donator.webhooks"| Donator
    Donator -->|"donation.succeeded (Outbox -> hawli.events)"| RMQ
    RMQ -->|"donation.succeeded"| Poster
    RMQ -->|"donation.succeeded"| Notify

    Poster --> PG
    Notify --> PG
```

## End-to-End Sequence Diagram

```mermaid
sequenceDiagram
    autonumber
    actor Donor as Donor (Browser)
    participant Web as Angular Frontend (:4200)
    participant GW as Hawli.ApiGateway (:5000)
    participant Poster as Hawli.PosterService (:5020)
    participant Donator as Hawli.DonatorService (:5030)
    participant Stripe as Stripe API / Hosted Checkout
    participant RMQ as RabbitMQ (:5672)
    participant Notify as Hawli.NotificationService (:5050)

    Note over Donor,Poster: Phase 1 - Load Campaign & Create Stripe Checkout Session
    Donor->>Web: Open /checkout/{postId}
    Web->>GW: GET /api/posts/{postId}
    GW->>Poster: Forward (posts-public-get-route)
    Poster-->>Web: PostSummary (title, currency, payout options)

    Donor->>Web: Select Amount, Card / Gateway, Visibility & Submit
    Web->>GW: POST /api/donations/checkout (paymentMethod: "Card")
    GW->>Donator: Forward (donations-checkout-route, rate-limited)
    Donator->>Donator: Validate post, deadline, visibility & method
    Donator->>Stripe: POST /v1/checkout/sessions (Idempotency-Key = donationId)
    Stripe-->>Donator: Session { id: "cs_test_...", url: "https://checkout.stripe.com/..." }
    Donator->>Donator: Insert Pending Donation (GatewayPaymentId = cs_test_...)
    Donator-->>Web: 201 Created { donationId, gatewayPaymentId, checkoutUrl }

    Note over Donor,Stripe: Phase 2 - Hosted Payment on Stripe
    Donor->>Stripe: Click "Proceed to Payment Gateway" & complete card payment
    Stripe-->>Web: Redirect to /checkout/success?session_id={CHECKOUT_SESSION_ID}

    Note over Stripe,Notify: Phase 3 - Async Webhook Verification & Event Fan-Out
    Stripe->>GW: POST /api/webhooks/payments (Stripe-Signature: t=...,v1=...)
    GW->>GW: Verify HMAC-SHA256 Stripe-Signature & timestamp tolerance
    GW->>RMQ: Publish ProcessPaymentWebhookCommand (hawli.commands / payment.webhook)
    GW-->>Stripe: 200 OK

    RMQ->>Donator: Deliver to PaymentWebhookConsumer (donator.webhooks)
    Donator->>Donator: Deduplicate event, match cs_test_... / metadata.donation_id
    Donator->>Donator: Mark Donation = Succeeded & stage DonationSucceededEvent in Outbox
    Donator->>RMQ: OutboxPublisher emits donation.succeeded (hawli.events)

    par Downstream Projections & Notifications
        RMQ->>Poster: PosterDonationsConsumer handles donation.succeeded
        Poster->>Poster: Increment raised_amount & donor_count, add supporter comment
    and
        RMQ->>Notify: NotificationEventsConsumer handles donation.succeeded
        Notify->>Notify: Create donation notifications for creator / donor
    end
```

## Participating Services & Key Files

| Service | Port | Role in Card Checkout | Key Entry Points |
| :--- | :--- | :--- | :--- |
| **Angular Frontend** | `:4200` | Renders `/checkout/:postId`, submits checkout request, links to `checkoutUrl`, and shows `/checkout/success` or `/checkout/cancel`. | `frontend/src/app/features/checkout/checkout.component.ts`, `frontend/src/app/core/services/donation.service.ts` |
| **Hawli.ApiGateway** | `:5000` | Routes `/api/posts/*` and `/api/donations/checkout` via YARP (with `guest-checkout` rate limiting); ingests & verifies Stripe webhooks at `POST /api/webhooks/payments`. | `src/Services/ApiGateway/Hawli.ApiGateway/appsettings.json`, `Controllers/PaymentWebhookIngestionController.cs`, `Ingestion/PaymentWebhookVerifier.cs` |
| **Hawli.DonatorService** | `:5030` | Validates campaign & donor rules, creates Stripe Checkout Sessions, stores `Pending` donations, processes webhook commands idempotently, and publishes `DonationSucceededEvent` via Outbox. | `Controllers/DonationsController.cs`, `Checkout/DonationService.cs`, `Checkout/PaymentCheckoutClient.cs`, `Messaging/PaymentWebhookConsumer.cs` |
| **Hawli.PosterService** | `:5020` | Serves campaign metadata to the checkout page and updates campaign totals (`raised_amount`, `donor_count`) and verified donor comments on `donation.succeeded`. | `Messaging/PosterDonationsConsumer.cs` |
| **Hawli.NotificationService** | `:5050` | Creates in-app notifications when `donation.succeeded` is published. | `Messaging/NotificationEventsConsumer.cs` |
| **Stripe (+ Stripe CLI in dev)** | External | Hosts PCI-compliant card payment page and dispatches signed webhook events (`checkout.session.completed`, `payment_intent.succeeded`, `payment_intent.payment_failed`, `charge.refunded`). | `https://api.stripe.com/v1/checkout/sessions` |
| **RabbitMQ & PostgreSQL** | `:5672` / `:5432` | Async command/event transport (`hawli.commands`, `hawli.events`) and transactional persistence + Outbox / idempotency tables. | `docker-compose.yml` |
