# Hawli — Product Requirements Document (PRD)

| Field | Details |
| :--- | :--- |
| **Product Name** | Hawli |
| **Document Version** | 1.4 |
| **Date** | 2026-12-06 |
| **Status** | Updated (Individual vs. Charity Accounts, Verification & Affiliation) |
| **Platform** | Web Application (Angular SPA) |

---

## 1. Executive Summary & Vision

**Hawli** is a community-driven crowdfunding and mutual-aid web platform (similar to GoFundMe) where individuals can raise financial support for meaningful causes and donate to help others. Causes span urgent humanitarian needs (supporting families in need, urgent pediatric or medical surgeries, emergency relief) as well as developmental goals (scholarships, educational expenses, community or entrepreneurial projects).

Hawli prioritizes **speed to help** and **zero-friction generosity**—serving both **Individuals** and **Verified Charities**, allowing approved campaigners to publish rich text and media fundraising posts that go live immediately, enabling **Individuals to affiliate with (follow) Charities** for dedicated updates, letting **both registered users and unauthenticated guests** donate with flexible privacy choices, routing **direct payouts** to campaign creators, and absorbing high-traffic spikes via an **event-driven backend**.

---

## 2. Goals & Non-Goals

### 2.1 Product Goals
1. **Frictionless Cause Publishing (Individuals & Verified Charities)**: Enable registered Individuals and Admin-verified Charities to publish donation requests with story text, a monetary target, and optional images/videos, title, and deadline—without requiring manual category selection or per-post approval bottlenecks.
2. **Charity Verification & Follower Affiliation**: Ensure Charities submit proof/authorization documents for Admin approval before operating as verified organizations, and allow Individual users to affiliate with (follow) Charities to receive their cases in a dedicated feed along with instant notifications when they post a new case.
3. **Inclusive & Flexible Giving (Registered + Guest Donors)**: Allow both registered users and unauthenticated guests to donate securely via an external payment gateway with automatic/direct payout routing to the campaign creator's connected account, choosing whether to donate **secretly**, show **their name in the donations list only**, or **leave a public comment with their name**.
4. **Community Trust & Reactive Safety**: Empower registered members to comment, share, and flag suspicious content or platform issues, giving Admins a real-time statistics dashboard and moderation tools to verify charities, delete posts/comments, or ban bad actors.
5. **High-Pressure Resilience**: Absorb sudden surges in post submissions and platform activity gracefully via asynchronous queue buffering without dropping user requests.

### 2.2 Non-Goals (Current Scope)
- **Guest (Unauthenticated) Non-Donation Operations**: Unauthenticated (guest) users can **donate only** (with optional name or donation comment attached to that donation); **all other operations**—creating posts, standalone commenting, sharing, reporting, submitting issues, and profile management—strictly require registration.
- **Platform Escrow / Manual Payout Holding**: Hawli does not hold custodial balances awaiting manual admin disbursement; funds route directly/automatically via the payment gateway to the creator's connected payout account.
- **Pre-Publish Moderation Queue**: Posts are not held in a pending admin approval state prior to publication.
- **Custom Video Streaming / Transcoding Pipeline**: Media is uploaded directly to object storage in standard web-playable formats rather than processed by a custom media microservice.
- **Manual User Category Selection (Deferred to Future AI)**: Users do not pick a category when creating a post; `category` is kept implicit (`NULL` / `Uncategorized` in MVP) and designed to be populated automatically by AI classification in a future phase.

---

## 3. User Roles & Personas

| Role / User Type | Description | Key Capabilities |
| :--- | :--- | :--- |
| **Guest User** | Unauthenticated visitor viewing a campaign without logging in. | View public campaigns and **donate only** (without creating an account) using one of three visibility choices at checkout: (1) **Secretly (Anonymous)**, (2) **Name in Donations List Only**, or (3) **Leave a Comment with Name** as part of their donation. All other platform operations require registration. |
| **Registered User — Individual** | Standard personal account signed up immediately without manual document review. | All Guest capabilities plus: manage personal profile (contacts, study/education, social links); connect payout account & publish personal/humanitarian donation posts; **affiliate with (follow/unfollow) Verified Charities** to view their cases in a followed feed and receive notifications whenever they post a new case; comment, share, and submit reports/issues. |
| **Registered User — Charity** | Organization account representing a charitable foundation or authorized entity; **requires Admin verification**. | Submit legal proof / authorization documents for Admin review; manage organization profile (mission/bio, contacts, social links); once **Approved by Admin** (and payout-verified), display a **Verified Charity** badge, publish donation cases, and **gain Individual followers (affiliates)** who automatically receive their posts and new-case notifications. |
| **Admin** | Platform moderator and operations manager. | View platform-wide statistics dashboard; **review Charity verification documents and Approve or Reject charity accounts**; review and resolve user-submitted reports and technical/platform issues; delete violating posts or comments (including guest donor comments); ban or unban users. |

---

## 4. Functional Requirements

### 4.1 Authentication & User Profile (`User Service` Domain)

| ID | Requirement | Priority |
| :--- | :--- | :--- |
| **FR-USR-01** | **Individual & Charity Registration**: Users choose their account type at sign-up:<br>- **Individual**: Registers with email and password and becomes active immediately.<br>- **Charity**: Registers with organization details and enters `PendingVerification` status until its proof/authorization documents are approved by an Admin. | Must Have |
| **FR-USR-02** | **Charity Verification Document Submission**: Charity accounts must upload official documents proving their charitable nature or legal authorization (PDF/images uploaded privately via pre-signed URLs). If rejected by an Admin, the charity can view the rejection reason and upload updated documents. Unapproved charities cannot publish donation cases or be followed. | Must Have |
| **FR-USR-03** | **Banned User Enforcement**: Users (Individual or Charity) banned by an Admin cannot log in, create posts, comment, or initiate authenticated actions; active sessions are rejected upon ban enforcement. | Must Have |
| **FR-USR-04** | **Rich User Profile**: Each registered user has a profile section displaying and allowing edits to: Name / Organization Name, Avatar/Logo, Bio/Mission, Contact Information, Study / Educational Background (applicable to Individuals), Social Media Links, and—for Approved Charities—a **Verified Charity** badge and follower count. | Must Have |
| **FR-USR-05** | **Connected Payout Onboarding**: Registered Individuals and Approved Charities intending to create donation requests must link/onboard a payout account with the external payment provider (e.g., Stripe Connect Express) so donations route directly to them (`NotConnected`, `PendingVerification`, `Verified`). | Must Have |
| **FR-USR-06** | **Charity Affiliation (Follow / Unfollow)**: Registered **Individual** users can affiliate with (follow) or unfollow any **Approved Charity** (Individual accounts do not have followers). Users can view the list of charities they are affiliated with. | Must Have |
| **FR-USR-07** | **User Activity History**: Registered users can view their own published donation posts and their personal donation history (including donations made with anonymous public display). | Should Have |

### 4.2 Donation Request Posts (`Poster Service` Domain)

| ID | Requirement | Priority |
| :--- | :--- | :--- |
| **FR-PST-01** | **Create Donation Request**: Registered **Individuals** (with a verified payout account) and **Approved Charities** (with `charity_status = 'Approved'` and a verified payout account) can submit a donation request with:<br>- **Required**: Story/Problem Description (text) and Target Goal Amount + Currency.<br>- **Optional**: Title, Campaign Deadline (open-ended if omitted), and Media (images and/or videos).<br>- **Implicit (Not User-Entered)**: Cause Category (*Humanitarian / Medical*, *Needy Person*, *Scholarship / Education*, *Project Support*, etc.) is **not** entered by the user; it is stored implicitly for future automatic AI classification. | Must Have |
| **FR-PST-02** | **Text-Only or Rich Media Support**: A post is valid with text alone explaining the problem, or enriched with one or more images/videos uploaded via pre-signed storage URLs. | Must Have |
| **FR-PST-03** | **Asynchronous High-Pressure Submission**: When a user submits a post, the system persists the request reliably in the message queue and immediately confirms receipt (`Submission Received / Publishing`). Once processed, the post goes **live immediately** without requiring Admin pre-approval, and the creator is notified. | Must Have |
| **FR-PST-04** | **Campaign Progress & Lifecycle**: Each post displays real-time progress (`raised_amount`, `goal_amount`, percentage funded, donor count, and time remaining **if an optional deadline was set**). Lifecycle statuses: `Queued` -> `Active` -> `Completed` (optional deadline reached or closed by owner) / `Deleted` (removed by owner or Admin). | Must Have |
| **FR-PST-05** | **Discovery, Affiliated Charity Feed & Search**: Visitors and users can browse global active donation posts sorted by recency or urgency (for posts with a deadline) and search by keywords. In addition, **Individual users have a dedicated "Affiliated Charities" feed** surfacing cases posted by the charities they follow. | Must Have |
| **FR-PST-06** | **Post Owner Controls**: Campaign creators can post updates/edits to their description or close their own campaign early, and cannot lower the goal below already-raised funds. | Should Have |

### 4.3 Donations & Payments (`Donator Service` Domain)

| ID | Requirement | Priority |
| :--- | :--- | :--- |
| **FR-DON-01** | **Registered & Guest Donation Checkout**: Both **Registered Users** and **Guest Users** (without signing in) can select an `Active` post, enter a donation amount, choose their visibility/comment preference, and complete checkout. Donations are blocked on `Closed` or `Deleted` posts, or posts of banned creators. | Must Have |
| **FR-DON-02** | **Guest Donor Visibility & Comment Modes**: When donating as a Guest, the donor can choose one of three options:<br>1. **Donate Secretly (Anonymous)**: No name or comment entered; recorded with `is_anonymous = true` and shown publicly as `"Anonymous Supporter"`.<br>2. **Name in Donations Record Only**: Guest provides their display name (`guest_name`) without a comment; their name is displayed **only in the campaign's donations list** (`is_anonymous = false`, no comment created).<br>3. **Leave Comment with Name**: Guest provides their display name (`guest_name`) and a comment (`supporter_comment`); once payment succeeds, their name appears in the donations list **and** their named comment is published on the post. | Must Have |
| **FR-DON-03** | **Registered Donor Visibility & Comment Modes**: Registered donors have their `donor_user_id` linked to the donation for personal history/audit and can similarly donate publicly (using their profile name, with or without a supporter comment) or toggle **Donate Secretly (Anonymous)** (`"Anonymous Supporter"`, hiding identity on public endpoints). | Must Have |
| **FR-DON-04** | **External Payment Gateway & Direct Payout**: Payments are processed through an external payment gateway configured for **direct/automatic payout** to the campaign creator's connected payout account. | Must Have |
| **FR-DON-05** | **Webhook-Driven Confirmation & Anti-Spam Gate**: A donation only increments `raised_amount`, appears on the donations wall, and publishes any attached guest/supporter comment **after** payment success is cryptographically verified via the payment gateway webhook (preventing unpaid checkout spam in comments). | Must Have |
| **FR-DON-06** | **Donation Receipt & Status**: Registered donors see full status (`Pending`, `Succeeded`, `Failed`, `Refunded`) in their profile; Guest donors see checkout confirmation on return and receive a payment receipt if they provide an optional receipt email at checkout. | Must Have |

### 4.4 Community Engagement: Comments & Sharing (`Poster Service` Domain)

| ID | Requirement | Priority |
| :--- | :--- | :--- |
| **FR-ENG-01** | **Commenting**: Registered users can write standalone text comments on active posts and delete their own comments. Verified Guest Donors who chose *"Leave Comment with Name"* during checkout also have their named comment displayed on the post (tagged as a supporter/donor comment). | Must Have |
| **FR-ENG-02** | **Sharing**: Registered users can share campaigns via social/share links (WhatsApp, Facebook, X, Telegram, LinkedIn) and record share events on the post to surface trending causes. | Must Have |

### 4.5 Reporting, Issues & Admin Operations (`Admin & Reporting Service` Domain)

| ID | Requirement | Priority |
| :--- | :--- | :--- |
| **FR-ADM-01** | **Report a Post / Comment / User**: Registered users can flag a post, comment (including guest donor comments), or user profile with a structured reason (*Suspected Fraud*, *Misleading Information*, *Inappropriate Media/Language*, *Spam*, *Other*) and optional description. | Must Have |
| **FR-ADM-02** | **Submit Platform Issue**: Registered users can submit technical or operational issues (e.g., payout onboarding problem, broken media, donation inquiry) for Admin review. | Must Have |
| **FR-ADM-03** | **Admin Statistics Dashboard**: Admins have a dedicated dashboard displaying key metrics: total & newly registered users (Individuals vs. Verified/Pending Charities), active vs. completed vs. deleted posts, breakdown by implicit cause category (when populated / `Uncategorized` before AI rollout), total donation volume & transaction count (split by registered vs. guest donations), and open vs. resolved reports/issues. | Must Have |
| **FR-ADM-04** | **Charity Verification Review (Approve / Reject)**: Admins have a queue of `Pending` charity applications where they can inspect uploaded legal/authorization documents and **Approve** (`charity_status = 'Approved'`) or **Reject** (`charity_status = 'Rejected'` with mandatory reason) the charity. | Must Have |
| **FR-ADM-05** | **Moderation — Delete Post / Comment**: Admins can delete any post or comment (registered or guest) with a mandatory moderation reason. Deleted posts are immediately hidden from public feeds and stop accepting donations. | Must Have |
| **FR-ADM-06** | **Moderation — Ban / Unban User**: Admins can ban a user (Individual or Charity) with a recorded reason (and unban if appealed/mistaken). Banning a user revokes their platform access and automatically suspends/unlists their active donation posts. | Must Have |
| **FR-ADM-07** | **Report & Issue Workflow**: Admins can filter reports and issues by status (`Open`, `InReview`, `Resolved`, `Dismissed`), record resolution notes, and trigger moderation actions directly from a report view. | Must Have |
| **FR-ADM-08** | **Admin Audit Trail**: Every administrative action (approve/reject charity, delete post, delete comment, ban/unban user, resolve report) is logged with admin ID, target entity, reason, and timestamp. | Should Have |

### 4.6 Notifications (`Notification Service` Domain)

| ID | Requirement | Priority |
| :--- | :--- | :--- |
| **FR-NOT-01** | **In-App & Email Alerts**: Registered users receive notifications when: (a) their queued post is published live, (b) **an Approved Charity they follow (are affiliated with) publishes a new case**, (c) an Admin approves or rejects their Charity verification application, (d) someone (registered or guest) donates to their post, (e) someone comments on their post, (f) their submitted report/issue is resolved, or (g) an Admin deletes their post or bans their account. | Must Have |
| **FR-NOT-02** | **Notification Center**: Angular UI displays an unread notification badge and dropdown list allowing registered users to mark notifications as read. | Should Have |

---

## 5. Key User Journeys & Acceptance Criteria

### Journey 1: Creating a Humanitarian Donation Request Under High Load
- **Given** a registered, non-banned user with a verified payout account,
- **When** the user uploads a medical document/video, writes the story explaining the problem, sets a \$5,000 goal (optionally adding a title and/or deadline, with **no** category input required), and submits the post during peak traffic,
- **Then** media uploads directly to object storage, the post creation command is persisted in RabbitMQ within `< 300 ms`, the user sees `"Post submitted and going live shortly"`, and once consumed by `Poster Service`, the post transitions directly to `Active` (without waiting for Admin approval) and triggers a `"Your campaign is live!"` notification.

### Journey 2: Guest & Registered Donations Across Visibility Modes
- **Scenario 2A — Guest Donates Secretly**:
  - **When** an unauthenticated guest selects *Donate Secretly* and completes a \$50 payment,
  - **Then** funds route directly toward the campaigner's connected payout account, `raised_amount` increases by \$50, the donations list shows `"Anonymous Supporter — $50"`, and no comment is added.
- **Scenario 2B — Guest Records Name in Donations Only**:
  - **When** a guest enters their name (`"Layla"`) with no comment and completes a \$100 payment,
  - **Then** the donations list displays `"Layla — $100"`, while no entry is added to the post's comments section.
- **Scenario 2C — Guest Leaves a Comment with Their Name**:
  - **When** a guest enters their name (`"Omar"`) and comment (`"Wishing a speedy recovery!"`) and completes a \$75 payment,
  - **Then** upon webhook payment confirmation, `"Omar — $75"` is recorded in the donations list **and** `"Omar: Wishing a speedy recovery!"` is published in the post's comments section.

### Journey 3: Reactive Admin Moderation via User Report
- **Given** multiple users report a post for *Suspected Fraud* (or an abusive comment),
- **When** an Admin inspects the report in the Admin Dashboard and selects **Delete Post & Ban User** (or **Delete Comment**),
- **Then** the violating content is immediately unlisted, any banned user's account status changes to `Banned`, an audit log is recorded, and open reports against that target are marked `Resolved`.

### Journey 4: Charity Verification, Individual Affiliation & New-Case Notifications
- **Given** an organization signs up as a **Charity** and uploads its official authorization certificate,
- **When** an Admin reviews the document in the Admin Dashboard and clicks **Approve Charity**,
- **Then** the charity's status becomes `Approved` (notifying the charity), **Individual** users can click **Follow / Affiliate** on the charity's profile, and whenever that Charity subsequently publishes a new donation case, the case appears in its followers' *Affiliated Charities* feed and triggers an instant notification to every affiliated Individual user.

---

## 6. Non-Functional Requirements (NFRs)

1. **Throughput & Spike Absorption**: Post submission ingestion (`HTTP 202`) and payment gateway webhook ingestion (`HTTP 200`) at the API Gateway + RabbitMQ layer must sustain viral burst traffic without losing accepted payloads or timing out payment webhooks (durable queues + publisher confirms).
2. **Response Latency**:
   - Standard read endpoints (feed, post details, profile): `p95 < 300 ms`.
   - Buffered post enqueue response (`HTTP 202 Accepted`): `p95 < 200 ms`.
3. **Data Integrity & Financial Accuracy**:
   - Donation totals and attached donor comments must be **idempotent** against duplicate payment gateway webhooks.
   - All monetary values must be stored using exact fixed-point types (`NUMERIC(12,2)` or integer minor units/cents)—never floating-point numbers.
4. **Security, Anti-Abuse & Privacy**:
   - Role-Based Access Control (RBAC) enforcing `User` vs `Admin` claims at both API Gateway and service levels, plus IP rate-limiting on public guest checkout endpoints.
   - Guest comments are strictly gated behind verified payment completion (`donation.succeeded`) so unauthenticated bots cannot spam comments via abandoned checkouts.
   - PCI-DSS scope minimization: raw card details never touch Hawli servers (handled via hosted/tokenized external payment gateway elements).
   - Secret/anonymous donor details (`donor_user_id`, `guest_email`) must never be serialized in public campaign API responses.
5. **Media & Verification Document Constraints**: Validate post media MIME types (`image/jpeg`, `image/png`, `image/webp`, `video/mp4`; e.g., 10 MB per image, 100 MB per video) and store Charity proof/authorization documents (`application/pdf`, `image/jpeg`, `image/png`) in private object storage paths accessible only via short-lived pre-signed URLs to the owning Charity and Admins.

