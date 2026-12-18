# E08-T05: Angular Unified Checkout Payment Methods (Card, PayPal API, PIS Bank Transfer)

- **Task ID**: `E08-T05`
- **Epic**: `EPIC-08` — Angular Web Application (User, Guest & Admin Views)
- **Status**: `implemented`
- **Depends On**: `E05-T03`, `E05-T04`, `E08-T03`
- **Target**: `Angular SPA` (`checkout`, `campaign-detail`)
- **PRD / HLD Refs**: PRD §4.3 (`FR-DON-01`–`FR-DON-06`), Journey 2, HLD §4.2, §8

## Summary
Update the Angular checkout flow (`/checkout/:postId`) and campaign detail entry points so Registered and Guest donors always go through the unified donation flow (amount selection, visibility/anonymity mode, supporter comment, guest details) and select from the campaign's available automated payment methods (**Card / Gateway**, **PayPal**, or **Instant Bank Transfer via Open Banking PIS**) before redirecting to the provider's authorization URL.

## High-Level Acceptance Criteria
- `/checkout/:postId` dynamically enables the available payment method selector cards (**Card / Gateway** when `hasVerifiedPayout`, **PayPal** when `paypalLink` / PayPal is configured, **Instant Bank Transfer** when `bankIban` is configured) alongside amount presets/input and the three donor visibility modes (`Secret`, `NameOnly`, `NameAndComment`).
- Submitting checkout sends the chosen `paymentMethod` in `POST /api/donations/checkout` and presents/redirects to the provider `checkoutUrl` returned by `Donator Service`, with clean error handling and return views (`/checkout/success`, `/checkout/cancel`).
- Both Explore (`/explore`), Affiliated Feed (`/following`), and Campaign Detail (`/campaigns/:id`) consistently route donors into `/checkout/:postId` for the unified donation experience.

---

## Implementation Plan

### 1. Affected Projects & Files
- **Modify**: `frontend/src/app/core/services/donation.service.ts` — add `PaymentMethod` (`'Card' | 'PayPal' | 'BankTransferPis'`), optional `paymentMethod` on `CreateCheckoutRequest` and `CheckoutSessionResponse`.
- **Modify**: `frontend/src/app/features/checkout/checkout.component.ts` — add payment method selector cards derived from `post` capabilities (`hasVerifiedPayout`, `paypalLink`, `bankIban`), support optional `?method=` query parameter pre-selection, display dynamic currency, send `paymentMethod` to `DonationService.createCheckout`, and tailor the session-ready CTA label for Card, PayPal, and PIS Bank Transfer.
- **Modify**: `frontend/src/app/features/campaigns/campaign-detail.component.ts` — route PayPal / Bank Transfer quick actions into `/checkout/:postId?method=PayPal` and `/checkout/:postId?method=BankTransferPis` alongside the primary **Donate Now** button so all paths enter the unified donation flow.
- **Modify**: `frontend/src/app/core/services/donation.service.spec.ts` — test `paymentMethod` serialization (`PayPal`, `BankTransferPis`).
- **Create**: `frontend/src/app/features/checkout/checkout.component.spec.ts` — Vitest component tests verifying dynamic payment method options, query-param pre-selection, and `createCheckout` invocation.

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `N/A` (Frontend SPA).
- **Read-Only Tables Queried**: `N/A`.
- **Migrations / Indexes**: `N/A`.

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints**:
  - `POST /api/donations/checkout` (Auth: `Public` — sends `paymentMethod`: `'Card' | 'PayPal' | 'BankTransferPis'`)
- **RabbitMQ Commands / Events**: `None`.

### 4. Execution Steps
1. Update `donation.service.ts` with `PaymentMethod` types and fields.
2. Update `checkout.component.ts` with the payment method selector, dynamic currency label, `?method=` pre-selection, and provider-aware session CTA.
3. Update `campaign-detail.component.ts` so all donation buttons enter the unified `/checkout/:postId` flow.
4. Add unit/component tests and run `ng test` + `ng build`.

### 5. Verification Plan
- Build check: `npx ng build` (in `frontend/`)
- Automated tests: `npx ng test --watch=false` (in `frontend/`)
- Acceptance criteria check: Verify `Card`, `PayPal`, and `BankTransferPis` appear when configured on the campaign, submit the selected `paymentMethod`, and render the returned provider `checkoutUrl`.

---

## Implementation Summary

- **Completed On**: `2026-12-08`
- **Key Changes Delivered**:
  - Added `PaymentMethod` (`'Card' | 'PayPal' | 'BankTransferPis'`) to `DonationService` request and response models.
  - Updated `CheckoutComponent` (`/checkout/:postId`) with dynamic payment method cards (`Card / Gateway`, `PayPal`, `Instant Bank Transfer`), dynamic campaign currency display, `?method=` query parameter pre-selection, and tailored session-ready instructions/CTA labels.
  - Updated `CampaignDetailComponent` so all donation actions (**Donate Now**, **Donate via PayPal**, **Instant Bank Transfer (IBAN)**) route into the unified `/checkout/:postId` flow.
- **Files Created / Modified**:
  - `frontend/src/app/core/services/donation.service.ts`
  - `frontend/src/app/features/checkout/checkout.component.ts`
  - `frontend/src/app/features/campaigns/campaign-detail.component.ts`
  - `frontend/src/app/core/services/donation.service.spec.ts`
  - `frontend/src/app/features/checkout/checkout.component.spec.ts`
- **Verification Results**:
  - Build: `npx ng build` -> PASS (`frontend/dist/hawli-web`).
  - Tests: `npx ng test --watch=false` -> 7 test files, 15 passed, 0 failed.
  - Full Solution Tests: `dotnet test Hawli.sln --no-restore -c Release` -> 67 passed across all 7 test projects, 0 failed.
  - Notes / Follow-Ups: Restart running local backend processes (`Hawli.DonatorService`, `Hawli.ApiGateway`) and Angular dev server if already running to serve the new endpoints and UI.
