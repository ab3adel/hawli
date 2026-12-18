# E08-T01: Angular Core Shell, Auth, Profiles & Charity Onboarding UI

- **Task ID**: `E08-T01`
- **Epic**: `EPIC-08` — Angular Web Application (User, Guest & Admin Views)
- **Status**: `implemented`
- **Depends On**: `E02-T02`, `E02-T03`, `E03-T01`
- **Target**: `Angular SPA` (`core`, `auth`, `profile`, `charity-verification`)
- **PRD / HLD Refs**: PRD §3, §4.1, HLD §8

## Summary
Build the Angular SPA shell, navigation, `JwtAuthInterceptor`, `AuthGuard` & `AdminGuard`, registration/login flows (`Individual` vs. `Charity`), user/charity profile pages, payout onboarding trigger, and Charity verification document upload & status view.

## High-Level Acceptance Criteria
- Users can sign up as `Individual` or `Charity`, sign in, auto-refresh tokens, and view/edit their profile (including contacts, study info for Individuals, and social media links).
- Charities can upload verification/authorization documents via pre-signed URLs and see their verification status (`Pending`, `Approved`, `Rejected` with reason).
- Route guards allow guests to browse campaigns and `/checkout` while requiring authentication for all other operations and `Admin` role for `/admin/**`.

---

## Implementation Plan

### 1. Affected Projects & Files
- **Create**: `frontend/src/environments/environment.ts` — API Gateway base URL configuration.
- **Create**: `frontend/src/app/core/models/auth.models.ts` — TypeScript interfaces for auth, profiles, social links, payout onboarding, and charity documents.
- **Create**: `frontend/src/app/core/services/{auth.service.ts,profile.service.ts}` — signal-based auth state, token refresh, profile CRUD, social links, payout onboarding, and charity pre-signed document uploads.
- **Create**: `frontend/src/app/core/interceptors/jwt-auth.interceptor.ts` — attaches Bearer token and performs automatic 401 token refresh.
- **Create**: `frontend/src/app/core/guards/auth.guard.ts` — `authGuard` and `adminGuard`.
- **Create**: `frontend/src/app/features/auth/{login.component.ts,register.component.ts}` — Login and Individual/Charity sign-up views.
- **Create**: `frontend/src/app/features/profile/{my-profile.component.ts,public-profile.component.ts}` — self-service profile editor, payout onboarding, and public profile view with Verified Charity badge.
- **Create**: `frontend/src/app/features/charity-verification/charity-verification.component.ts` — Charity document pre-signed upload and status/rejection tracker.
- **Modify**: `frontend/src/app/{app.config.ts,app.routes.ts,app.ts,app.html,app.scss}` and `frontend/src/styles.scss` — wire `provideHttpClient(withInterceptors([jwtAuthInterceptor]))`, routes, and SPA shell/navbar.
- **Create**: `frontend/src/app/core/guards/auth.guard.spec.ts` — Vitest unit tests for `authGuard`, `adminGuard`, and `AuthService`.

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `N/A` (Frontend SPA consuming API Gateway).
- **Read-Only Tables Queried**: `N/A`
- **Migrations / Indexes**: `N/A`

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints Consumed**: `POST /api/auth/{register,login,refresh}`, `GET/PUT /api/users/me`, `PUT /api/users/me/socials`, `POST /api/users/me/payout-onboarding`, `GET /api/users/{id}`, `GET /api/charities/following`, `GET/POST /api/charities/me/documents`, `POST /api/charities/me/documents/upload-url`.
- **RabbitMQ Commands / Events**: `N/A`

### 4. Execution Steps
1. Create `environment.ts`, `auth.models.ts`, `AuthService`, `ProfileService`, `jwtAuthInterceptor`, and `authGuard` / `adminGuard`.
2. Build standalone components for Login, Register (`Individual` vs. `Charity`), My Profile, Public Profile, and Charity Verification.
3. Update `app.config.ts`, `app.routes.ts`, `app.ts`, `app.html`, and global styles.
4. Add Vitest specs and run `npm --prefix frontend run build` and `npm --prefix frontend test -- --watch=false`.

### 5. Verification Plan
- Build check: `npm --prefix frontend run build`
- Automated tests: `npm --prefix frontend test -- --watch=false`
- Acceptance criteria check: Verify `Individual`/`Charity` signup & login, token refresh interceptor, profile & social links editing, charity document pre-signed upload UI, and route guards.

---

## Implementation Summary

- **Completed On**: `2026-12-06`
- **Key Changes Delivered**:
  - Added `environment.ts`, `auth.models.ts`, `AuthService` (signal-based session + refresh), `ProfileService`, `jwtAuthInterceptor` (Bearer attachment + 401 auto-refresh), and `authGuard` / `adminGuard`.
  - Built standalone views: `LoginComponent`, `RegisterComponent` (`Individual` vs. `Charity`), `MyProfileComponent` (profile editor, study info, social links, payout onboarding, followed charities), `PublicProfileComponent` (Verified Charity badge + follow/unfollow), and `CharityVerificationComponent` (pre-signed PUT upload + status/rejection tracker).
  - Configured `app.config.ts`, `app.routes.ts`, responsive navbar in `app.html` / `app.scss`, and global styles in `styles.scss`.
  - Added Vitest unit tests in `auth.guard.spec.ts` and updated `app.spec.ts`.
- **Files Created / Modified**:
  - `frontend/src/environments/environment.ts`
  - `frontend/src/app/core/{models/auth.models.ts,services/auth.service.ts,services/profile.service.ts,interceptors/jwt-auth.interceptor.ts,guards/auth.guard.ts,guards/auth.guard.spec.ts}`
  - `frontend/src/app/features/{auth/login.component.ts,auth/register.component.ts,profile/my-profile.component.ts,profile/public-profile.component.ts,charity-verification/charity-verification.component.ts,shared/feature-placeholder.component.ts}`
  - `frontend/src/app/{app.config.ts,app.routes.ts,app.ts,app.html,app.scss,app.spec.ts}` & `frontend/src/styles.scss`
- **Verification Results**:
  - Build: `npm --prefix frontend run build` -> `Application bundle generation complete` (exit code 0)
  - Tests: `.\node_modules\.bin\ng.cmd test --watch=false` -> `Test Files 2 passed (2), Tests 5 passed (5)`
  - Notes / Follow-Ups: Ready for `E08-T02` (Angular Campaigns, Following & Create Post).
