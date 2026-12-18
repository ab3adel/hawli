import { Component, OnInit, inject } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';
import { DonationService } from '../../core/services/donation.service';

@Component({
  selector: 'app-checkout-return',
  standalone: true,
  imports: [RouterLink],
  template: `
    <div class="card" style="max-width:540px;margin:2.5rem auto;text-align:center;">
      @if (isSuccess) {
        <h1>Finalizing Your Donation...</h1>
        <p class="muted">
          Your payment has been received. Confirming and redirecting you back to the campaign.
        </p>
      } @else {
        <h1>Checkout Canceled</h1>
        <p class="muted">No charge was made. You can return to the campaign at any time.</p>
      }
      <div style="display:flex;gap:0.75rem;justify-content:center;margin-top:1.25rem;">
        <a class="btn btn-primary" routerLink="/explore">Explore Campaigns</a>
        @if (auth.isAuthenticated()) {
          <a class="btn btn-secondary" routerLink="/profile">My Donations</a>
        }
      </div>
    </div>
  `
})
export class CheckoutReturnComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly donationService = inject(DonationService);
  readonly auth = inject(AuthService);
  readonly isSuccess = this.route.snapshot.data['status'] === 'success';

  ngOnInit(): void {
    let postId = this.route.snapshot.queryParamMap.get('postId');
    const paypalOrderToken = this.route.snapshot.queryParamMap.get('token');

    if (!postId) {
      try {
        postId = sessionStorage.getItem('hawli_last_checkout_post_id');
      } catch {
        postId = null;
      }
    }

    const redirectToCampaign = (targetPostId: string | null, status: 'success' | 'failed'): void => {
      if (!targetPostId) {
        return;
      }
      try {
        sessionStorage.removeItem('hawli_last_checkout_post_id');
      } catch {
        // Ignore storage errors
      }
      this.router.navigate(['/campaigns', targetPostId], {
        queryParams: { donation: status },
        replaceUrl: true
      });
    };

    if (this.isSuccess && paypalOrderToken) {
      this.donationService.capturePayPalOrder(paypalOrderToken).subscribe({
        next: (res) => redirectToCampaign(res.postId || postId, 'success'),
        error: () => redirectToCampaign(postId, 'failed')
      });
      return;
    }

    redirectToCampaign(postId, this.isSuccess ? 'success' : 'failed');
  }
}
