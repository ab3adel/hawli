# Hawli — High-Level Design (HLD)

| Field | Details |
| :--- | :--- |
| **System Name** | Hawli Crowdfunding Platform |
| **Document Version** | 1.4 |
| **Date** | 2026-12-06 |
| **Frontend Stack** | Angular (TypeScript) |
| **Backend Stack** | .NET (C# ASP.NET Core + BackgroundService Workers) |
| **Messaging & Queueing** | RabbitMQ |
| **Database** | PostgreSQL (Single Shared Database with Logical Table Ownership) |
| **External Integrations** | External Payment Gateway (Direct Payout / Connect Model), S3-Compatible Object Storage, Email/SMTP Provider |

---

## 1. Architectural Overview & Key Decisions

Hawli uses an **event-driven microservices architecture** fronted by an **API Gateway** and backed by **RabbitMQ** and a **single shared PostgreSQL database**.

### Summary of Aligned Architectural Decisions
1. **Six Approved Backend Services**:
   - **Core Domain Services**: `User Service`, `Poster Service`, `Donator Service`.
   - **Approved Supporting Services**: `API Gateway (.NET YARP)`, `Admin & Reporting Service`, `Notification Service`.
2. **High-Pressure Write Buffering via RabbitMQ (Posts & Payment Webhooks)**:
   - **Post Creation**: Rather than exposing `Poster Service` and PostgreSQL to unbounded concurrent write spikes, the **API Gateway** accepts post submissions (`POST /api/posts`), validates the JWT and payload schema, publishes `CreatePostCommand` to **RabbitMQ**, and immediately returns `202 Accepted` with a tracking ID. `Poster Service` consumes the queue at a controlled concurrency rate (`prefetchCount`).
   - **Donation Checkout vs. Payment Webhooks**: Checkout initiation (`POST /api/donations/checkout`) goes synchronously to `Donator Service` so the donor immediately receives their `checkoutUrl` / `clientSecret`. However, high-volume **payment gateway webhooks (`POST /api/webhooks/payments`)** are signature-verified at the **API Gateway**, persisted to a durable **RabbitMQ** queue (`donator.webhooks.q`), and acknowledged with `200 OK` immediately—allowing `Donator Service` workers to drain payment confirmations at controlled concurrency without webhook timeouts or database overload during viral campaigns.
3. **Lightweight Media Handling (No Separate Media Service)**:
   - Binary image/video files **never** flow through RabbitMQ messages. `Poster Service` generates short-lived **pre-signed upload URLs** for S3-compatible object storage (AWS S3 / Azure Blob / MinIO). The Angular client uploads media directly to storage and sends only the resulting media object keys/URLs in the queued post request.
4. **Two User Account Types (Individual & Admin-Verified Charity)**:
   - **Individual** accounts register immediately and can follow (affiliate with) verified Charities.
   - **Charity** accounts must upload legal proof/authorization documents (via private pre-signed Object Storage URLs) and require **Admin approval** (`charity_status = 'Approved'`) before they can publish cases or be followed. Once approved, Individual followers see the Charity's cases in an affiliated feed and receive automatic notifications whenever the Charity posts a new case.
5. **Immediate Post Publication + Reactive Moderation**:
   - Posts by eligible creators transition directly to `Active` once persisted by `Poster Service`. Admins moderate reactively using reports, issues, post deletion, and user bans via `Admin & Reporting Service`.
6. **External Payment Gateway with Direct Automatic Payouts**:
   - Campaigners (Individuals and Approved Charities) onboard connected payout accounts (e.g., Stripe Connect Express). Donations use destination charges / direct split routing so funds settle automatically to the campaigner without Hawli holding custodial balances.
7. **Single Shared PostgreSQL Database with Discipline**:
   - All services connect to a single PostgreSQL database for operational simplicity and rich relational reporting on the Admin Dashboard, while enforcing **single-writer table ownership** per service and communicating cross-service side effects asynchronously over RabbitMQ.

---

## 2. System Architecture Diagram

```mermaid
flowchart TD
    subgraph Clients["Client Layer"]
        ANG["Angular Web App (User & Admin Views)"]
    end

    subgraph Edge["Ingress & Edge Layer"]
        GW["API Gateway (.NET YARP + RabbitMQ Producer)"]
    end

    subgraph Services["Backend Microservices (.NET C#)"]
        USR["User Service"]
        PST["Poster Service (API + Queue Worker)"]
        DON["Donator Service (API + Queue Worker)"]
        ADM["Admin & Reporting Service"]
        NOT["Notification Service (Event Worker + API)"]
    end

    subgraph Infra["Data, Messaging & Storage"]
        RMQ["RabbitMQ (Commands & Domain Events)"]
        PG[("Shared PostgreSQL Database")]
        OBJ["Object Storage (S3 / Azure Blob / MinIO)"]
    end

    subgraph External["External Providers"]
        PAY["Payment Gateway (Stripe Connect / Direct Payout)"]
        SMTP["Email Provider (SMTP / SendGrid)"]
    end

    ANG -->|"HTTPS REST (JWT)"| GW
    ANG -->|"Direct Pre-Signed Upload (Post Media & Charity Docs)"| OBJ
    ANG -->|"Hosted Checkout / Tokenized Payment"| PAY

    GW -->|"Sync Proxy /api/users, /api/charities, /api/auth"| USR
    GW -->|"Sync Proxy GET /api/posts, comments, upload-url"| PST
    GW -->|"Sync Proxy /api/donations/checkout & reads"| DON
    GW -->|"Sync Proxy /api/admin, /api/reports, /api/issues"| ADM
    GW -->|"Sync Proxy /api/notifications"| NOT
    GW -->|"High-Pressure Async Enqueue (POST /api/posts & Payment Webhooks)"| RMQ

    PAY -->|"Signed Payment & Onboarding Webhooks"| GW
    GW -->|"Forward Account Onboarding Webhooks"| USR

    RMQ -->|"Consume CreatePostCommand"| PST
    RMQ -->|"Consume ProcessPaymentWebhookCommand"| DON
    USR <-->|"Publish / Subscribe Domain Events"| RMQ
    PST <-->|"Publish / Subscribe Domain Events"| RMQ
    DON <-->|"Publish / Subscribe Domain Events"| RMQ
    ADM <-->|"Publish Moderation Events"| RMQ
    RMQ -->|"Subscribe All User-Facing Events"| NOT

    USR --> PG
    PST --> PG
    DON --> PG
    ADM --> PG
    NOT --> PG

    PST -->|"Generate Pre-Signed URLs (Post Media)"| OBJ
    USR -->|"Generate Pre-Signed URLs (Charity Docs)"| OBJ
    ADM -->|"Generate Pre-Signed Read URLs (Charity Review)"| OBJ
    USR -->|"Create Connected Payout Account Link"| PAY
    DON -->|"Create Direct-Payout Payment Session"| PAY
    NOT -->|"Send Transactional Emails"| SMTP
```

---

## 3. Service Catalog & Ownership Boundaries

### 3.1 API Gateway (`.NET C# + YARP`)
- **Responsibilities**:
  - Single HTTPS entry point for the Angular SPA.
  - Validates JWT signatures, expiration, and role claims (`User`, `Admin`).
  - Rate limiting & IP/user throttling.
  - **High-Pressure Ingestion Producer**:
    - Intercepts burst-prone post submissions (`POST /api/posts`), validates request DTO structure and claims, assigns a `submission_id` (UUID), publishes `CreatePostCommand` to RabbitMQ with **Publisher Confirms**, and returns `202 Accepted` immediately.
    - Intercepts payment gateway webhook bursts (`POST /api/webhooks/payments`), verifies the cryptographic HMAC signature against the raw payload, publishes `ProcessPaymentWebhookCommand` to `donator.webhooks.q` with **Publisher Confirms**, and returns `200 OK` immediately so the payment provider never times out.
  - Routes synchronous CRUD/query calls (including `POST /api/donations/checkout` and onboarding webhooks) to downstream services.

### 3.2 User Service (`.NET C#`)
- **Responsibilities**:
  - Registration (`Individual` vs. `Charity`), password hashing (`Argon2id` / `BCrypt`), login, refresh token rotation, and JWT issuance (including `role` and `user_type` claims).
  - **Charity Document Submission**: Issues private pre-signed `PUT` URLs to Object Storage for charity authorization/proof documents and records `charity_documents` (`Pending` review).
  - **Charity Affiliation (Following)**: Allows `Individual` users to follow (`POST /api/charities/{id}/follow`) and unfollow (`DELETE /api/charities/{id}/follow`) `Approved` Charities, maintaining `charity_followers` and `follower_count`.
  - User profile CRUD: name / organization name, bio/mission, contact details, study/education details (for Individuals), and social media links.
  - Connected payout onboarding: generates onboarding links with the external payment gateway and tracks payout readiness (`NotConnected`, `Pending`, `Verified`).
  - **Event Subscriptions**:
    - `admin.charity.approved` / `admin.charity.rejected` -> updates `users.charity_status` (`Approved` / `Rejected`) and `charity_documents.status`.
    - `admin.user.banned` / `admin.user.unbanned` -> updates `users.status` (`Active` / `Banned`) and revokes refresh tokens immediately.
- **Owned Tables (Write Owner)**: `users`, `user_refresh_tokens`, `user_social_links`, `charity_documents`, `charity_followers`.

### 3.3 Poster Service (`.NET C#`)
- **Responsibilities**:
  - **Queue Consumer (`BackgroundService`)**: Listens to `poster.create-post.queue`, validates that the creator is `Active`, payout-verified, **and (if `user_type == 'Charity'`) has `charity_status == 'Approved'`**, inserts the post (`description` and `goal_amount` required; `title` and `deadline` optional/nullable; `category` omitted by user and stored implicitly as nullable for future AI recognition) and media references in PostgreSQL with status `Active` (immediate go-live), and emits `post.created` (including `creatorUserType`).
  - **Future AI Categorization Hook**: Because `post.created` is already emitted to RabbitMQ, a future AI classifier can subscribe asynchronously to infer and populate `posts.category` from the post text/media without changing the client contract or slowing down post publishing.
  - **Media Pre-Signing**: Issues short-lived pre-signed `PUT` URLs to Object Storage for image/video uploads before post submission.
  - **Campaign Reads, Affiliated Feed & Updates**: Serves global paginated feeds, the **Affiliated Charities feed (`GET /api/posts/following`)** via read-only join with `charity_followers`, search, post details, owner edits, and scheduled expiration jobs (for posts where optional `deadline IS NOT NULL`).
  - **Engagement**: Handles creating/deleting comments and recording share events.
  - **Event Subscriptions**:
    - `donation.succeeded` -> atomically updates `raised_amount` and `donor_count` on the post, and if the donation includes a verified supporter comment (`supporter_comment` with donor/guest name), inserts that comment into `comments` linked to `donation_id`.
    - `donation.refunded` -> decrements `raised_amount`.
    - `admin.post.deleted` -> soft-deletes the post (`status = 'Deleted'`) so it disappears from public feeds and blocks donations.
    - `admin.user.banned` -> suspends/unlists all `Active` posts belonging to the banned user.
- **Owned Tables (Write Owner)**: `posts`, `post_media`, `comments`, `post_shares`.

### 3.4 Donator Service (`.NET C#`)
- **Responsibilities**:
  - Supports **both Registered Users and unauthenticated Guest Donors** on checkout initiation.
  - Validates that the target post is `Active` (not expired, closed, or deleted) and retrieves the creator's connected `payout_account_id`.
  - Creates a checkout session / payment intent with the external payment gateway configured for **direct/automatic payout** to the campaign creator's connected account.
  - Persists the donation record supporting all visibility & recognition modes:
    1. **Secret / Anonymous** (`is_anonymous = true`): hides donor identity publicly (`"Anonymous Supporter"`), whether guest or registered user.
    2. **Name in Donations Record Only** (`is_anonymous = false`, `guest_name` or user's profile name, `supporter_comment = NULL`): displays donor name in the campaign's donations list without creating a post comment.
    3. **Leave Comment with Name** (`is_anonymous = false`, `guest_name` or user's profile name + `supporter_comment`): displays donor name in the donations list and forwards the comment in `donation.succeeded` (only after verified payment) so `Poster Service` publishes it on the post.
  - **Queue Consumer (`BackgroundService`)**: Listens to `donator.webhooks.q` at controlled concurrency (`prefetchCount`), processes payment events idempotently (`payment_intent.succeeded`, `payment_intent.payment_failed`, `charge.refunded`), updates `donations`, and emits `donation.succeeded`, `donation.failed`, or `donation.refunded` via the transactional Outbox.
- **Owned Tables (Write Owner)**: `donations`, `payment_webhook_events`.

### 3.5 Admin & Reporting Service (`.NET C#`)
- **Responsibilities**:
  - Accepts reports (against posts, comments, or users) and general platform issues from registered users.
  - **Charity Verification Queue**: Lists `Pending` charity applications and their `charity_documents` (issuing short-lived pre-signed `GET` URLs to Object Storage for Admin document inspection), and executes `ApproveCharity` / `RejectCharity` decisions—publishing `admin.charity.approved` or `admin.charity.rejected` to RabbitMQ.
  - Serves the **Admin Statistics Dashboard** using optimized read queries over the shared PostgreSQL database (Individual vs. Charity counts, post distribution by category/status, donation totals over time, open reports/issues).
  - Executes administrative moderation actions (`DeletePost`, `DeleteComment`, `BanUser`, `UnbanUser`, `ResolveReport`, `ResolveIssue`), writes an immutable audit log entry, and publishes moderation events to RabbitMQ so `User Service`, `Poster Service`, and `Notification Service` react cleanly.
- **Owned Tables (Write Owner)**: `reports`, `issues`, `admin_audit_logs`. *(Read-only access to `users`, `charity_documents`, `posts`, `donations`.)*

### 3.6 Notification Service (`.NET C#`)
- **Responsibilities**:
  - Subscribes to RabbitMQ domain events (`post.created`, `donation.succeeded`, `comment.created`, `admin.charity.approved`, `admin.charity.rejected`, `admin.post.deleted`, `admin.user.banned`, `report.resolved`).
  - **Affiliated Charity Follower Fan-Out**: When `post.created` arrives with `creatorUserType == "Charity"`, queries `charity_followers` (read-only) for that charity and batch-inserts notifications (and optional email alerts) to all affiliated Individual users informing them of the new case.
  - Persists in-app notifications and dispatches emails via SMTP / email API.
  - Provides endpoints (and optional SignalR hub) for the Angular client to fetch unread notifications and mark them as read.
- **Owned Tables (Write Owner)**: `notifications`. *(Read-only access to `charity_followers`.)*

---

## 4. Core End-to-End Sequence Flows

### 4.1 High-Pressure Post Creation (Pre-Signed Media + RabbitMQ Buffering)

```mermaid
sequenceDiagram
    autonumber
    actor User as Registered User (Angular)
    participant GW as API Gateway (.NET YARP)
    participant PST as Poster Service
    participant OBJ as Object Storage (S3/MinIO)
    participant RMQ as RabbitMQ
    participant PG as Shared PostgreSQL
    participant NOT as Notification Service

    Note over User,OBJ: Step 1 - Optional Image/Video Direct Upload
    User->>GW: POST /api/posts/media/upload-url (fileName, contentType, size)
    GW->>PST: Forward request (JWT validated)
    PST->>OBJ: Generate Pre-Signed PUT URL
    PST-->>User: Return (uploadUrl, mediaKey, publicUrl)
    User->>OBJ: PUT binary image/video directly to uploadUrl
    OBJ-->>User: 200 OK

    Note over User,RMQ: Step 2 - High-Pressure Buffered Post Submission
    User->>GW: POST /api/posts (story, goal, title?, deadline?, mediaKeys[])
    GW->>RMQ: Publish CreatePostCommand (durable, publisher confirm)
    RMQ-->>GW: ACK
    GW-->>User: 202 Accepted (submissionId, status="Queued")

    Note over RMQ,NOT: Step 3 - Controlled Asynchronous Processing & Immediate Go-Live
    RMQ->>PST: Deliver CreatePostCommand (prefetch-controlled)
    PST->>PG: Verify creator Active, payout Verified, and (if Charity) Approved, INSERT post + post_media
    PST->>RMQ: ACK command & Publish Event "post.created" (postId, creatorId, creatorType)
    RMQ->>NOT: Deliver "post.created"
    NOT->>PG: Notify creator + IF creatorType is Charity, notify all charity_followers
```

### 4.2 Registered or Guest Donation (Secret, Name-Only, or Name + Comment) & Direct Payout

```mermaid
sequenceDiagram
    autonumber
    actor Donor as Donor (Guest or Registered)
    participant GW as API Gateway
    participant DON as Donator Service
    participant PG as Shared PostgreSQL
    participant PAY as Payment Gateway (Direct Payout)
    participant RMQ as RabbitMQ
    participant PST as Poster Service
    participant NOT as Notification Service

    Note over Donor,PAY: Step 1 - Synchronous Checkout Initiation (Instant Redirect / Token)
    Donor->>GW: POST /api/donations/checkout (postId, amount, isAnonymous, guestName?, comment?)
    GW->>DON: Forward request (optional donorUserId if JWT present, IP rate-limited)
    DON->>PG: Read post status ('Active') & creator payout_account_id
    DON->>PG: INSERT donation (status='Pending', donor_user_id?, guest_name?, is_anonymous, supporter_comment?)
    DON->>PAY: Create Checkout/PaymentIntent (destination = creator payout_account_id)
    PAY-->>DON: Return (checkoutUrl / clientSecret, gatewayRef)
    DON-->>Donor: Return checkout session details

    Donor->>PAY: Complete payment on hosted/tokenized gateway UI
    PAY->>PAY: Process charge & schedule direct payout to campaigner

    Note over PAY,NOT: Step 2 - High-Pressure Buffered Webhook Processing via RabbitMQ
    PAY->>GW: POST /api/webhooks/payments (Signed Webhook payment_succeeded)
    GW->>GW: Verify cryptographic HMAC signature on raw payload
    GW->>RMQ: Publish ProcessPaymentWebhookCommand (durable, publisher confirm)
    RMQ-->>GW: ACK
    GW-->>PAY: 200 OK

    RMQ->>DON: Deliver ProcessPaymentWebhookCommand (prefetch-controlled)
    DON->>PG: Idempotent check + UPDATE donation SET status='Succeeded' ( + Outbox )
    DON->>RMQ: ACK command & Publish "donation.succeeded" (donationId, postId, creatorId, amount, isAnonymous, displayName?, comment?)
    RMQ->>PST: Deliver "donation.succeeded"
    PST->>PG: UPDATE posts (raised_amount, donor_count) + IF comment present INSERT comments (author_id?, guest_name, donation_id)
    RMQ->>NOT: Deliver "donation.succeeded"
    NOT->>PG: Notify campaign creator ("You received a new donation!")
```

### 4.3 Reactive Admin Moderation (Report -> Delete Post & Ban User)

```mermaid
sequenceDiagram
    autonumber
    actor Reporter as Registered User
    actor Admin as Admin (Angular Dashboard)
    participant GW as API Gateway
    participant ADM as Admin & Reporting Service
    participant PG as Shared PostgreSQL
    participant RMQ as RabbitMQ
    participant USR as User Service
    participant PST as Poster Service
    participant NOT as Notification Service

    Reporter->>GW: POST /api/reports (targetType="Post", targetId, reason, details)
    GW->>ADM: Forward request
    ADM->>PG: INSERT report (status='Open')
    ADM-->>Reporter: 201 Created

    Admin->>GW: GET /api/admin/dashboard & GET /api/admin/reports?status=Open
    GW->>ADM: Forward (Admin Role verified)
    ADM->>PG: Query aggregated stats & open reports
    ADM-->>Admin: Dashboard metrics & report details

    Admin->>GW: POST /api/admin/users/{offenderId}/ban (reason, deleteActivePosts=true)
    GW->>ADM: Forward Admin command
    ADM->>PG: INSERT admin_audit_logs & UPDATE reports SET status='Resolved'
    ADM->>RMQ: Publish "admin.user.banned" (offenderId, reason, adminId)
    ADM-->>Admin: 200 OK

    par Enforce Ban in User Service
        RMQ->>USR: Deliver "admin.user.banned"
        USR->>PG: UPDATE users SET status='Banned' and revoke refresh tokens
    and Suspend Campaigns in Poster Service
        RMQ->>PST: Deliver "admin.user.banned"
        PST->>PG: UPDATE posts SET status='Deleted' WHERE creator_id = offenderId AND status = 'Active'
    and Notify Affected User
        RMQ->>NOT: Deliver "admin.user.banned"
        NOT->>PG: Record notification & send account suspension email
    end
```

### 4.4 Charity Verification, Individual Affiliation & New-Case Broadcast

```mermaid
sequenceDiagram
    autonumber
    actor Charity as Charity Account
    actor Admin as Admin (Dashboard)
    actor Indiv as Individual User
    participant GW as API Gateway
    participant USR as User Service
    participant OBJ as Object Storage (Private Bucket)
    participant ADM as Admin & Reporting Service
    participant RMQ as RabbitMQ
    participant PST as Poster Service
    participant NOT as Notification Service
    participant PG as Shared PostgreSQL

    Note over Charity,PG: Step 1 - Charity Sign-Up & Proof Document Submission
    Charity->>GW: POST /api/auth/register (userType="Charity", orgName, email, password)
    GW->>USR: Forward registration
    USR->>PG: INSERT users (user_type='Charity', charity_status='Pending')
    Charity->>GW: POST /api/charities/me/documents/upload-url (fileName, contentType)
    GW->>USR: Forward request
    USR->>OBJ: Generate private Pre-Signed PUT URL
    USR-->>Charity: Return (uploadUrl, storageKey)
    Charity->>OBJ: PUT authorization/proof document
    Charity->>GW: POST /api/charities/me/documents (documentType, storageKey)
    GW->>USR: Forward metadata
    USR->>PG: INSERT charity_documents (status='Pending')

    Note over Admin,NOT: Step 2 - Admin Document Review & Charity Approval
    Admin->>GW: GET /api/admin/charities/pending
    GW->>ADM: Forward (Admin Role verified)
    ADM->>PG: Query pending charities & documents
    ADM->>OBJ: Generate short-lived Pre-Signed GET URL for document review
    ADM-->>Admin: Pending application + document review URL
    Admin->>GW: POST /api/admin/charities/{charityId}/approve
    GW->>ADM: Forward approval command
    ADM->>PG: INSERT admin_audit_logs (action='ApproveCharity')
    ADM->>RMQ: Publish "admin.charity.approved" (charityId, adminId)
    RMQ->>USR: Deliver "admin.charity.approved"
    USR->>PG: UPDATE users SET charity_status='Approved' & UPDATE charity_documents
    RMQ->>NOT: Deliver "admin.charity.approved"
    NOT->>PG: Notify Charity ("Your charity account is verified!")

    Note over Indiv,NOT: Step 3 - Individual Follows Charity & Receives New-Case Alerts
    Indiv->>GW: POST /api/charities/{charityId}/follow
    GW->>USR: Forward request (Individual user verified)
    USR->>PG: Verify charity_status='Approved' & INSERT charity_followers
    USR-->>Indiv: 200 OK (Affiliated)

    Charity->>GW: POST /api/posts (story, goal, mediaKeys[])
    GW->>RMQ: Publish CreatePostCommand
    RMQ->>PST: Deliver CreatePostCommand & INSERT post
    PST->>RMQ: Publish "post.created" (postId, creatorId=charityId, creatorType="Charity")
    RMQ->>NOT: Deliver "post.created"
    NOT->>PG: Read charity_followers for charityId & batch INSERT notifications for all followers
```

---

## 5. RabbitMQ Messaging Topology & Reliability

### 5.1 Exchanges, Queues & Routing Keys

| Exchange | Type | Routing Key | Bound Queue(s) | Producer | Consumer(s) | Purpose |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| `hawli.commands` | `direct` | `post.create` | `poster.create-post.q` | API Gateway | Poster Service | High-pressure post creation write buffer. |
| `hawli.commands` | `direct` | `payment.webhook` | `donator.webhooks.q` | API Gateway | Donator Service | High-pressure payment webhook write buffer. |
| `hawli.events` | `topic` | `post.created` | `notification.events.q` | Poster Service | Notification Service | Alert creator that post is live + fan out new-case alerts to `charity_followers` if creator is a Charity. |
| `hawli.events` | `topic` | `comment.created` | `notification.events.q` | Poster Service | Notification Service | Alert post creator of new comment. |
| `hawli.events` | `topic` | `donation.succeeded` | `poster.donations.q`, `notification.events.q` | Donator Service | Poster Service, Notification Service | Increment post `raised_amount` and notify creator/donor. |
| `hawli.events` | `topic` | `donation.refunded` | `poster.donations.q`, `notification.events.q` | Donator Service | Poster Service, Notification Service | Adjust post `raised_amount` and notify users. |
| `hawli.events` | `topic` | `admin.charity.approved` | `user.moderation.q`, `notification.events.q` | Admin Service | User, Notification Services | Mark charity `Approved` and notify charity. |
| `hawli.events` | `topic` | `admin.charity.rejected` | `user.moderation.q`, `notification.events.q` | Admin Service | User, Notification Services | Mark charity `Rejected` (with reason) and notify charity. |
| `hawli.events` | `topic` | `admin.post.deleted` | `poster.moderation.q`, `notification.events.q` | Admin Service | Poster Service, Notification Service | Soft-delete post and notify creator. |
| `hawli.events` | `topic` | `admin.user.banned` | `user.moderation.q`, `poster.moderation.q`, `notification.events.q` | Admin Service | User, Poster, Notification Services | Lock user account, unlist active posts, send notice. |
| `hawli.events` | `topic` | `admin.user.unbanned` | `user.moderation.q`, `notification.events.q` | Admin Service | User, Notification Services | Restore user access. |
| `hawli.events` | `topic` | `report.resolved` | `notification.events.q` | Admin Service | Notification Service | Notify reporting user of outcome. |
| `hawli.dlx` | `direct` | `*.dlq` | Per-queue `*.dlq` | RabbitMQ Broker | Ops / Admin Alerting | Captures poison messages after max retries. |

### 5.2 Messaging Reliability Patterns
1. **Durable Quorum Queues + Persistent Messages**: Survive RabbitMQ node restarts without losing buffered post creation requests or financial events.
2. **Transactional Outbox Pattern**: When `Donator Service`, `Poster Service`, or `Admin Service` updates PostgreSQL and emits an event, it writes the database row and an `outbox_messages` row in the **same PostgreSQL transaction**. A lightweight background publisher flushes `outbox_messages` to RabbitMQ—preventing dual-write inconsistencies.
3. **Consumer Idempotency**: Every command/event carries a unique `message_id`. Consumers check/insert `processed_messages (message_id, consumer_name)` inside their DB transaction so redeliveries never double-count a donation or create duplicate posts.
4. **Backpressure & Retry Policy**: Consumers use manual `BasicAck` with bounded `prefetchCount` (e.g., `10–25`), exponential backoff retries (3 attempts), and automatic routing to Dead-Letter Queues (`*.dlq`) if a message repeatedly fails.

---

## 6. Shared PostgreSQL Database Design

All backend services connect to a **single PostgreSQL database** (`hawli_db`). To prevent tight coupling while sharing one database, **each table has exactly one Write-Owner service**. Cross-service state transitions happen via RabbitMQ events, while `Admin & Reporting Service` can perform fast read-only `JOIN` and aggregation queries across tables for dashboard analytics.

### 6.1 Entity-Relationship Diagram

```mermaid
erDiagram
    USERS ||--o{ USER_SOCIAL_LINKS : "has"
    USERS ||--o{ CHARITY_DOCUMENTS : "submits (if Charity)"
    USERS ||--o{ CHARITY_FOLLOWERS : "follows / followed by"
    USERS ||--o{ POSTS : "creates"
    USERS |o--o{ DONATIONS : "makes (nullable for guest)"
    USERS |o--o{ COMMENTS : "writes (nullable for guest donor)"
    USERS ||--o{ REPORTS : "submits"
    USERS ||--o{ ISSUES : "submits"
    USERS ||--o{ NOTIFICATIONS : "receives"

    POSTS ||--o{ POST_MEDIA : "contains"
    POSTS ||--o{ DONATIONS : "receives"
    POSTS ||--o{ COMMENTS : "has"
    DONATIONS |o--o| COMMENTS : "optionally publishes"

    USERS {
        uuid id PK
        varchar email UK
        varchar password_hash
        varchar full_name "Person Name or Charity Name"
        text bio
        varchar contact_phone
        varchar contact_email
        varchar study_info "NULLABLE (Individual accounts)"
        varchar role "User | Admin"
        varchar user_type "Individual | Charity"
        varchar charity_status "NULLABLE (Pending | Approved | Rejected)"
        int follower_count "Used for Approved Charities"
        varchar status "Active | Banned"
        varchar payout_account_id "External Gateway Connected ID"
        varchar payout_status "NotConnected | Pending | Verified"
        timestamptz created_at
    }

    CHARITY_DOCUMENTS {
        uuid id PK
        uuid charity_user_id FK
        varchar document_type "Registration | Authorization | TaxExempt | Other"
        varchar storage_key "Private Object Storage key"
        varchar status "Pending | Approved | Rejected"
        text rejection_reason "NULLABLE"
        timestamptz created_at
    }

    CHARITY_FOLLOWERS {
        uuid follower_user_id FK "Composite PK + FK (Individual User ID)"
        uuid charity_user_id FK "Composite PK + FK (Approved Charity User ID)"
        timestamptz created_at
    }

    USER_SOCIAL_LINKS {
        uuid id PK
        uuid user_id FK
        varchar platform "LinkedIn | X | Facebook | Instagram | Website"
        varchar url
    }

    POSTS {
        uuid id PK
        uuid submission_id UK "Idempotency key from Gateway queue"
        uuid creator_id FK
        varchar title "NULLABLE (optional)"
        varchar category "NULLABLE (implicit, populated later via AI)"
        text description
        numeric goal_amount "NUMERIC(12,2)"
        numeric raised_amount "NUMERIC(12,2)"
        varchar currency "e.g. USD"
        int donor_count
        int share_count
        timestamptz deadline "NULLABLE (optional, open-ended if NULL)"
        varchar status "Active | Completed | Closed | Deleted"
        timestamptz created_at
    }

    POST_MEDIA {
        uuid id PK
        uuid post_id FK
        varchar media_type "Image | Video"
        varchar storage_key
        varchar url
        int sort_order
    }

    COMMENTS {
        uuid id PK
        uuid post_id FK
        uuid author_id FK "NULLABLE (NULL if guest donor comment)"
        uuid donation_id FK "NULLABLE (set when created via verified donation)"
        varchar guest_name "NULLABLE (guest display name when author_id is NULL)"
        text content
        boolean is_deleted
        timestamptz created_at
    }

    DONATIONS {
        uuid id PK
        uuid post_id FK
        uuid donor_user_id FK "NULLABLE (NULL for Guest Donors)"
        varchar guest_name "NULLABLE (name if guest chooses to share it)"
        varchar guest_email "NULLABLE (optional receipt email for guest)"
        numeric amount "NUMERIC(12,2)"
        varchar currency
        boolean is_anonymous "true = secret donation, false = show name"
        text supporter_comment "NULLABLE (published to comments only if provided)"
        varchar gateway_payment_id UK
        varchar status "Pending | Succeeded | Failed | Refunded"
        timestamptz created_at
    }

    REPORTS {
        uuid id PK
        uuid reporter_id FK
        varchar target_type "Post | Comment | User"
        uuid target_id
        varchar reason
        text details
        varchar status "Open | InReview | Resolved | Dismissed"
        uuid resolved_by_admin_id FK
        timestamptz created_at
    }

    ISSUES {
        uuid id PK
        uuid reporter_id FK
        varchar subject
        text description
        varchar status "Open | InReview | Resolved"
        text admin_notes
        timestamptz created_at
    }

    ADMIN_AUDIT_LOGS {
        uuid id PK
        uuid admin_id FK
        varchar action "ApproveCharity | RejectCharity | DeletePost | DeleteComment | BanUser | UnbanUser | ResolveReport"
        varchar target_type
        uuid target_id
        text reason
        timestamptz created_at
    }

    NOTIFICATIONS {
        uuid id PK
        uuid user_id FK
        varchar type
        varchar title
        text body
        boolean is_read
        timestamptz created_at
    }
```

### 6.2 Table Ownership Matrix

| Table(s) | Write Owner | Read Consumers | Key Indexes |
| :--- | :--- | :--- | :--- |
| `users`, `user_social_links`, `user_refresh_tokens`, `charity_documents`, `charity_followers` | **User Service** | Poster (`users`, `charity_followers` for feed), Donator (`users`), Admin (`users`, `charity_documents`), Notification (`charity_followers` for fan-out) | `UNIQUE(email)`, `INDEX(user_type, charity_status)`, `PRIMARY KEY(follower_user_id, charity_user_id)`, `INDEX(charity_user_id)` |
| `posts`, `post_media`, `comments`, `post_shares` | **Poster Service** | Donator (campaign check), Admin (dashboard/moderation) | `UNIQUE(submission_id)`, `INDEX(status, category, created_at DESC)`, `INDEX(creator_id)` |
| `donations`, `payment_webhook_events` | **Donator Service** | Poster (optional reconciliation), Admin (revenue/volume stats) | `UNIQUE(gateway_payment_id)`, `INDEX(post_id, status)`, `INDEX(donor_user_id)` |
| `reports`, `issues`, `admin_audit_logs` | **Admin & Reporting Service** | Admin Service only | `INDEX(status, created_at DESC)`, `INDEX(target_type, target_id)` |
| `notifications` | **Notification Service** | Notification Service only | `INDEX(user_id, is_read, created_at DESC)` |
| `outbox_messages`, `processed_messages` | **All Event-Driven Services** | Respective service workers | `INDEX(published_at NULLS FIRST)`, `PRIMARY KEY(message_id, consumer)` |

---

## 7. API Surface Summary (Exposed via API Gateway)

| Domain | Method & Route | Auth | Mode | Handled By |
| :--- | :--- | :--- | :--- | :--- |
| **Auth & Sign-Up** | `POST /api/auth/register` (`Individual` / `Charity`), `POST /api/auth/login`, `POST /api/auth/refresh` | Public | Sync | User Service |
| **Profile** | `GET /api/users/{id}`, `PUT /api/users/me`, `PUT /api/users/me/socials` | User | Sync | User Service |
| **Charity Docs & Follow** | `POST /api/charities/me/documents/upload-url`, `POST /api/charities/me/documents`, `POST /api/charities/{id}/follow`, `DELETE /api/charities/{id}/follow`, `GET /api/charities` | User (Public GET charities) | Sync | User Service |
| **Payout Setup** | `POST /api/users/me/payout-onboarding` | User | Sync | User Service |
| **Post Media** | `POST /api/posts/media/upload-url` | User | Sync | Poster Service |
| **Post Create** | `POST /api/posts` | User (Individual or Approved Charity) | **Async (`202` -> RabbitMQ)** | API Gateway -> Poster Service |
| **Posts Feed** | `GET /api/posts`, `GET /api/posts/following`, `GET /api/posts/{id}`, `PUT /api/posts/{id}`, `POST /api/posts/{id}/share` | Public GET (`following` = Individual) / User Write | Sync | Poster Service |
| **Comments** | `GET /api/posts/{id}/comments`, `POST /api/posts/{id}/comments`, `DELETE /api/comments/{id}` | Public GET / User Write | Sync | Poster Service |
| **Donations** | `POST /api/donations/checkout`, `GET /api/posts/{id}/donations` | Public (Guest or User) | Sync | Donator Service |
| **My Donations** | `GET /api/donations/me` | User | Sync | Donator Service |
| **Payment Webhooks** | `POST /api/webhooks/payments` | Gateway HMAC Signature | **Async (`200` -> RabbitMQ)** | API Gateway -> Donator Service |
| **Onboarding Webhooks** | `POST /api/webhooks/payout-onboarding` | Gateway HMAC Signature | Sync | User Service |
| **Reports/Issues** | `POST /api/reports`, `POST /api/issues` | User | Sync | Admin & Reporting Service |
| **Admin Ops** | `GET /api/admin/dashboard`, `GET /api/admin/charities/pending`, `GET /api/admin/reports`, `GET /api/admin/issues` | **Admin** | Sync | Admin & Reporting Service |
| **Charity & Content Mod** | `POST /api/admin/charities/{id}/approve`, `POST /api/admin/charities/{id}/reject`, `DELETE /api/admin/posts/{id}`, `POST /api/admin/users/{id}/ban`, `POST /api/admin/users/{id}/unban` | **Admin** | Sync -> Event | Admin & Reporting Service |
| **Notifications** | `GET /api/notifications`, `PATCH /api/notifications/{id}/read` | User / Admin | Sync | Notification Service |

---

## 8. Frontend Architecture (Angular)

The Angular application is structured as a modular Single-Page Application (SPA) with lazy-loaded feature routes:
- **`CoreModule` / Standalone Providers**: `JwtAuthInterceptor` (attaches Bearer token when logged in & handles token refresh), `AuthGuard` (protects posting, standalone commenting, sharing, profile, and reporting/issues—while allowing unauthenticated access to viewing campaigns and `/checkout`), `AdminGuard` (restricts `/admin/**` routes).
- **Feature Areas**:
  - **`explore`, `following-feed` & `campaign-detail`**: Global campaign feed, dedicated *Affiliated Charities* feed for logged-in Individuals, Verified Charity badges & Follow/Unfollow button, video/image carousel, funding progress bar, share actions, public donor wall, and comments section.
  - **`create-campaign`**: Payout readiness & (for Charities) Admin verification check, direct S3/MinIO upload progress bar via pre-signed URLs, streamlined post form (required story + target goal; optional title, optional deadline, optional media; **no category field**), and optimistic `"Queued / Going Live"` submission state.
  - **`checkout` (Accessible to Guests & Registered Users)**: Donation amount selector, visibility & recognition selector (*Donate Secretly*, *Show my name in Donations only*, or *Leave a comment with my name*), guest name/receipt-email inputs (when unauthenticated), and redirect/embed for external payment gateway checkout.
  - **`profile` & `charity-verification`**: Bio/mission, contacts, study/education section (for Individuals), authorization/proof document upload & status tracker (for Charities), social media links editor, connected payout onboarding status, and tabs for *My Posts*, *My Donations*, and *Followed Charities*.
  - **`admin` (Lazy-Loaded)**: Statistics overview cards & charts, **Charity Verification Review queue (document viewer + Approve/Reject)**, Reports moderation table, Platform Issues queue, User management (Ban/Unban), and Audit Log viewer.

---

## 9. Security, Scalability & Observability

1. **Authentication & Fast Ban Enforcement**: Short-lived JWT access tokens (e.g., 15 minutes) paired with revocable refresh tokens ensure banned users lose write access rapidly; critical write paths (`Poster Service` consumer, `Donator Service` checkout) also verify `users.status = 'Active'`.
2. **Webhook Security**: The API Gateway verifies payment gateway HMAC cryptographic signatures against the raw request body *before* enqueueing `ProcessPaymentWebhookCommand` into RabbitMQ, rejecting forged webhooks at the edge.
3. **Horizontal Scaling**:
   - Under heavy campaign creation or viral donation bursts, **RabbitMQ** absorbs the spikes while multiple instances of `Poster Service` and `Donator Service` workers scale horizontally to drain `poster.create-post.q` and `donator.webhooks.q` without exhausting PostgreSQL connection pools (managed via **PgBouncer** or bounded EF Core/Npgsql pool sizes per service).
4. **Observability**:
   - Propagate a `X-Correlation-Id` / OpenTelemetry `traceparent` header from Angular -> API Gateway -> RabbitMQ message headers -> downstream `.NET` consumers, with structured JSON logging (Serilog) and health check endpoints (`/health/live`, `/health/ready`) on every service.
