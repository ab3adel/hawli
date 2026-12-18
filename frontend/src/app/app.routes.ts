import { Routes } from '@angular/router';
import { adminGuard, authGuard } from './core/guards/auth.guard';
import { LoginComponent } from './features/auth/login.component';
import { RegisterComponent } from './features/auth/register.component';
import { CampaignDetailComponent } from './features/campaigns/campaign-detail.component';
import { CreateCampaignComponent } from './features/campaigns/create-campaign.component';
import { ExploreComponent } from './features/campaigns/explore.component';
import { FollowingFeedComponent } from './features/campaigns/following-feed.component';
import { CheckoutReturnComponent } from './features/checkout/checkout-return.component';
import { CheckoutComponent } from './features/checkout/checkout.component';
import { CharityVerificationComponent } from './features/charity-verification/charity-verification.component';
import { NotificationsComponent } from './features/notifications/notifications.component';
import { MyProfileComponent } from './features/profile/my-profile.component';
import { PublicProfileComponent } from './features/profile/public-profile.component';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'explore' },
  { path: 'explore', component: ExploreComponent },
  { path: 'campaigns/:id', component: CampaignDetailComponent },
  { path: 'checkout/success', component: CheckoutReturnComponent, data: { status: 'success' } },
  { path: 'checkout/cancel', component: CheckoutReturnComponent, data: { status: 'cancel' } },
  { path: 'checkout/:postId', component: CheckoutComponent },
  { path: 'auth/login', component: LoginComponent },
  { path: 'auth/register', component: RegisterComponent },
  { path: 'users/:id', component: PublicProfileComponent },
  { path: 'profile', component: MyProfileComponent, canActivate: [authGuard] },
  { path: 'charity-verification', component: CharityVerificationComponent, canActivate: [authGuard] },
  { path: 'following', component: FollowingFeedComponent, canActivate: [authGuard] },
  { path: 'create-campaign', component: CreateCampaignComponent, canActivate: [authGuard] },
  { path: 'notifications', component: NotificationsComponent, canActivate: [authGuard] },
  {
    path: 'admin',
    loadComponent: () => import('./features/admin/admin-portal.component').then((m) => m.AdminPortalComponent),
    canActivate: [adminGuard]
  },
  { path: '**', redirectTo: 'explore' }
];
