# E08-T02: Angular Campaign Feeds, Charity Affiliation & Create Post Flow

- **Task ID**: `E08-T02`
- **Epic**: `EPIC-08` — Angular Web Application (User, Guest & Admin Views)
- **Status**: `implemented`
- **Depends On**: `E04-T02`, `E04-T03`, `E08-T01`
- **Target**: `Angular SPA` (`explore`, `following-feed`, `campaign-detail`, `create-campaign`)
- **PRD / HLD Refs**: PRD §4.2, §4.4, `FR-ADM-01`, `FR-ADM-02`, HLD §8

## Summary
Implement the public campaign explore/search view, the *Affiliated Charities* feed and Charity Follow/Unfollow interactions for Individual users, the campaign detail page (media carousel, progress bar, donor wall, comments, share, report/issue modals), and the Create Donation Request form.

## High-Level Acceptance Criteria
- Create Post form enforces payout (& Charity approval) readiness, uploads optional images/videos via pre-signed URLs with progress indicators, requires story + goal amount, keeps title & deadline optional, omits any category selector, and handles `202 Accepted` queued feedback cleanly.
- Individual users can follow/unfollow Approved Charities and browse their dedicated *Affiliated Charities* feed.
- Campaign detail renders remaining time only when `deadline` is set, supports authenticated commenting/sharing/reporting, and prompts guests to sign in if they attempt non-donation actions.

---

## Implementation Plan

### 1. Affected Projects & Files
- **Create**: `frontend/src/app/core/models/campaign.models.ts` — campaign, media, comment, public donation, and post submission DTOs.
- **Create**: `frontend/src/app/core/services/campaign.service.ts` — HTTP client methods for feeds, details, media pre-signing/upload, queued post creation, comments, shares, donor wall, and reports.
- **Create**: `frontend/src/app/features/campaigns/explore.component.ts` — public campaign search, `recent`/`urgent` sort, and paginated grid.
- **Create**: `frontend/src/app/features/campaigns/following-feed.component.ts` — Individual-only Affiliated Charities feed.
- **Create**: `frontend/src/app/features/campaigns/campaign-detail.component.ts` — media gallery, progress bar, conditional deadline countdown, Follow Charity toggle, Donate CTA, Share, Report, Public Donor Wall, and Comments.
- **Create**: `frontend/src/app/features/campaigns/create-campaign.component.ts` — payout/charity readiness check, pre-signed media upload with progress, streamlined form (no category), and `202 Accepted` queued state.
- **Modify**: `frontend/src/app/app.routes.ts` — wire `/explore`, `/campaigns/:id`, `/following`, `/create-campaign`.
- **Create**: `frontend/src/app/core/services/campaign.service.spec.ts` — Vitest unit tests for `CampaignService`.

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `N/A` (Frontend SPA).
- **Read-Only Tables Queried**: `N/A`
- **Migrations / Indexes**: `N/A`

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints Consumed**: `GET /api/posts`, `GET /api/posts/following`, `GET /api/posts/{id}`, `POST /api/posts/media/upload-url`, `POST /api/posts` (`202 Accepted`), `GET/POST /api/posts/{id}/comments`, `DELETE /api/comments/{id}`, `POST /api/posts/{id}/share`, `GET /api/posts/{id}/donations`, `POST /api/reports`.
- **RabbitMQ Commands / Events**: `N/A`

### 4. Execution Steps
1. Create `campaign.models.ts` and `CampaignService`.
2. Build `ExploreComponent`, `FollowingFeedComponent`, `CampaignDetailComponent`, and `CreateCampaignComponent`.
3. Update `app.routes.ts`.
4. Add `campaign.service.spec.ts` and run `npm --prefix frontend run build` and `ng test --watch=false`.

### 5. Verification Plan
- Build check: `npm --prefix frontend run build`
- Automated tests: `ng test --watch=false`
- Acceptance criteria check: Verify readiness gate + no-category form + `202` queued feedback, Affiliated Charities feed, conditional deadline rendering, and guest sign-in prompts for non-donation writes.

---

## Implementation Summary

- **Completed On**: `2026-12-06`
- **Key Changes Delivered**:
  - Added `campaign.models.ts` and `CampaignService` covering feeds, search/urgency sorting, media pre-signing/upload progress, queued `POST /api/posts`, comments, shares, donor wall, and reporting.
  - Built `ExploreComponent`, `FollowingFeedComponent` (Individual-only Affiliated Charities feed), `CampaignDetailComponent` (media gallery, conditional deadline badge, Follow Charity toggle, Donate CTA, Share, Report, Public Donor Wall, Comments with guest sign-in prompts), and `CreateCampaignComponent` (payout & charity approval readiness check, pre-signed media upload progress, no category field, `202 Accepted` queued state).
  - Updated `app.routes.ts` and added `campaign.service.spec.ts`.
- **Files Created / Modified**:
  - `frontend/src/app/core/models/campaign.models.ts`
  - `frontend/src/app/core/services/{campaign.service.ts,campaign.service.spec.ts}`
  - `frontend/src/app/features/campaigns/{explore.component.ts,following-feed.component.ts,campaign-detail.component.ts,create-campaign.component.ts}`
  - `frontend/src/app/app.routes.ts`
- **Verification Results**:
  - Build: `npm --prefix frontend run build` -> `Application bundle generation complete` (exit code 0)
  - Tests: `.\node_modules\.bin\ng.cmd test --watch=false` -> `Test Files 3 passed (3), Tests 7 passed (7)`
  - Notes / Follow-Ups: Ready for `E08-T03` (Angular Guest & User Checkout).
