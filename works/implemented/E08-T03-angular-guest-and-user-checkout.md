# E08-T03: Angular Guest & Registered Donation Checkout Flow

- **Task ID**: `E08-T03`
- **Epic**: `EPIC-08` — Angular Web Application (User, Guest & Admin Views)
- **Status**: `implemented`
- **Depends On**: `E05-T02`, `E08-T02`
- **Target**: `Angular SPA` (`checkout`, `profile` donation history)
- **PRD / HLD Refs**: PRD §4.3, Journey 2, HLD §4.2, §8

## Summary
Build the `/checkout` experience accessible to both Registered Users and unauthenticated Guests, supporting all three donor recognition/comment modes, external payment gateway redirect/tokenized checkout, return confirmation view, and personal donation history tab for logged-in users.

## High-Level Acceptance Criteria
- Guests and Registered Users can choose: (1) *Donate Secretly*, (2) *Show Name in Donations Only*, or (3) *Leave a Comment with Name* (requiring `guestName` for non-secret guest modes, plus optional receipt email).
- Checkout initiates `POST /api/donations/checkout` and transitions smoothly to the payment gateway session and post-payment confirmation screen.
- Public donor wall and post comments reflect verified donations accurately while preserving anonymity for secret donors.

---

## Implementation Plan

### 1. Affected Projects & Files
- **Create**: `frontend/src/app/core/services/donation.service.ts` — `createCheckout` (`POST /api/donations/checkout`) and `getMyDonations` (`GET /api/donations/me`) + DTOs.
- **Create**: `frontend/src/app/features/checkout/{checkout.component.ts,checkout-return.component.ts}` — guest & registered checkout supporting all three visibility modes (`Secret`, `NameOnly`, `NameAndComment`), guest name/email inputs, gateway redirect/session view, and post-payment confirmation/cancel views.
- **Modify**: `frontend/src/app/features/profile/my-profile.component.ts` — add *My Donations* history section powered by `GET /api/donations/me`.
- **Modify**: `frontend/src/app/app.routes.ts` — wire `/checkout/:postId`, `/checkout/success`, `/checkout/cancel`.
- **Create**: `frontend/src/app/core/services/donation.service.spec.ts` — Vitest unit tests for `DonationService`.

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `N/A` (Frontend SPA).
- **Read-Only Tables Queried**: `N/A`
- **Migrations / Indexes**: `N/A`

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints Consumed**: `POST /api/donations/checkout`, `GET /api/donations/me`, `GET /api/posts/{id}`.
- **RabbitMQ Commands / Events**: `N/A`

### 4. Execution Steps
1. Create `DonationService` and checkout DTOs.
2. Build `CheckoutComponent` and `CheckoutReturnComponent`.
3. Add *My Donations* history card to `MyProfileComponent` and update `app.routes.ts`.
4. Add `donation.service.spec.ts` and run `npm --prefix frontend run build` and `ng test --watch=false`.

### 5. Verification Plan
- Build check: `npm --prefix frontend run build`
- Automated tests: `ng test --watch=false`
- Acceptance criteria check: Verify all 3 visibility modes, guest name/email rules, checkout session creation, return confirmation view, and personal donation history.

---

## Implementation Summary

- **Completed On**: `2026-12-06`
- **Key Changes Delivered**:
  - Added `DonationService` (`POST /api/donations/checkout`, `GET /api/donations/me`).
  - Built `CheckoutComponent` (guest & registered donor support, preset & custom amounts, all three recognition modes: `Secret`, `NameOnly`, `NameAndComment`, guest name/email inputs, external payment gateway redirect/session screen) and `CheckoutReturnComponent` (`/checkout/success` and `/checkout/cancel`).
  - Added *My Donations* history section to `MyProfileComponent` and wired routes in `app.routes.ts`.
  - Added `donation.service.spec.ts`.
- **Files Created / Modified**:
  - `frontend/src/app/core/services/{donation.service.ts,donation.service.spec.ts}`
  - `frontend/src/app/features/checkout/{checkout.component.ts,checkout-return.component.ts}`
  - `frontend/src/app/features/profile/my-profile.component.ts`
  - `frontend/src/app/app.routes.ts`
- **Verification Results**:
  - Build: `npm --prefix frontend run build` -> `Application bundle generation complete` (exit code 0)
  - Tests: `.\node_modules\.bin\ng.cmd test --watch=false` -> `Test Files 4 passed (4), Tests 9 passed (9)`
  - Notes / Follow-Ups: Ready for the final task `E08-T04` (Angular Notifications & Admin Portal).
