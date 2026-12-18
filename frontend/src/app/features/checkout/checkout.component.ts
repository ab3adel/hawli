import { CommonModule } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { environment } from '../../../environments/environment';
import { PostSummary } from '../../core/models/campaign.models';
import { AuthService } from '../../core/services/auth.service';
import { CampaignService } from '../../core/services/campaign.service';
import {
  CheckoutSessionResponse,
  DonationService,
  DonationVisibility,
  PaymentMethod
} from '../../core/services/donation.service';

interface PaymentMethodOption {
  id: PaymentMethod;
  title: string;
  subtitle: string;
}

@Component({
  selector: 'app-checkout',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink],
  template: `
    <div class="card checkout-card">
      @if (post(); as p) {
        <div class="campaign-banner">
          <span class="muted">Donating to</span>
          <h1>{{ p.title || 'Humanitarian Support Request' }}</h1>
          <span class="muted">by {{ p.creatorName }}</span>
        </div>
      }

      @if (session(); as s) {
        <div class="alert alert-info">
          <h2>{{ sessionHeading(s) }}</h2>
          <p>
            Amount: <strong>{{ s.amount | number:'1.2-2' }} {{ s.currency }}</strong> ·
            Reference: <code>{{ s.gatewayPaymentId }}</code>
          </p>
          <p class="muted">
            {{ sessionDescription(s) }}
          </p>
          <div class="session-actions">
            <a class="btn btn-primary" [href]="s.checkoutUrl" target="_blank" rel="noopener">
              {{ sessionCtaLabel(s) }}
            </a>
            <a class="btn btn-secondary" routerLink="/checkout/success" [queryParams]="{ postId: postId }">Simulate Return (Success)</a>
          </div>
        </div>
      } @else {
        @if (error()) {
          <div class="alert alert-error">{{ error() }}</div>
        }

        <form (ngSubmit)="submit()" #form="ngForm">
          <div class="field">
            <span>Select Donation Amount ({{ post()?.currency || 'USD' }})</span>
            <div class="preset-row">
              @for (preset of presets; track preset) {
                <button
                  type="button"
                  class="preset-btn"
                  [class.active]="amount === preset"
                  (click)="amount = preset">
                  {{ preset }}
                </button>
              }
            </div>
            <input type="number" name="amount" [(ngModel)]="amount" required min="1" />
          </div>

          @if (availableMethods().length) {
            <div class="field">
              <span>Payment Method</span>
              <div class="mode-grid">
                @for (method of availableMethods(); track method.id) {
                  <button
                    type="button"
                    class="mode-card"
                    [class.active]="paymentMethod === method.id"
                    (click)="paymentMethod = method.id">
                    <strong>{{ method.title }}</strong>
                    <span>{{ method.subtitle }}</span>
                  </button>
                }
              </div>
            </div>
          } @else if (post()) {
            <div class="alert alert-error">
              This campaign does not have an online payment method configured yet.
            </div>
          }

          <div class="field">
            <span>Recognition & Comment Visibility</span>
            <div class="mode-grid">
              <button
                type="button"
                class="mode-card"
                [class.active]="visibility === 'Secret'"
                (click)="visibility = 'Secret'">
                <strong>Donate Secretly</strong>
                <span>Shown as "Anonymous Supporter"</span>
              </button>
              <button
                type="button"
                class="mode-card"
                [class.active]="visibility === 'NameOnly'"
                (click)="visibility = 'NameOnly'">
                <strong>Name in Donations Only</strong>
                <span>Display my name on donor wall</span>
              </button>
              <button
                type="button"
                class="mode-card"
                [class.active]="visibility === 'NameAndComment'"
                (click)="visibility = 'NameAndComment'">
                <strong>Leave Comment with Name</strong>
                <span>Publish a supporter comment after payment</span>
              </button>
            </div>
          </div>

          @if (!auth.isAuthenticated()) {
            <div class="guest-box">
              <h3>Guest Donor Details</h3>
              @if (visibility !== 'Secret') {
                <label class="field">
                  <span>Your Display Name *</span>
                  <input type="text" name="guestName" [(ngModel)]="guestName" required placeholder="e.g., Layla Hassan" />
                </label>
              }
              <label class="field">
                <span>Receipt Email (optional)</span>
                <input type="email" name="guestEmail" [(ngModel)]="guestEmail" placeholder="receipt@example.com" />
              </label>
            </div>
          }

          @if (visibility === 'NameAndComment') {
            <label class="field">
              <span>Supporter Comment *</span>
              <textarea name="supporterComment" [(ngModel)]="supporterComment" rows="3" required placeholder="Words of encouragement..."></textarea>
            </label>
          }

          <button
            class="btn btn-primary full-width"
            type="submit"
            [disabled]="loading() || form.invalid || (post() !== null && availableMethods().length === 0)">
            {{ loading() ? 'Creating Checkout...' : 'Continue to Payment' }}
          </button>
        </form>
      }
    </div>
  `,
  styles: [`
    .checkout-card { max-width: 660px; margin: 1.5rem auto; }
    .campaign-banner { margin-bottom: 1.25rem; padding-bottom: 1rem; border-bottom: 1px solid var(--border); }
    .campaign-banner h1 { margin: 0.25rem 0; font-size: 1.4rem; }
    .preset-row { display: grid; grid-template-columns: repeat(4, 1fr); gap: 0.5rem; margin-bottom: 0.5rem; }
    .preset-btn { padding: 0.55rem; border: 1px solid var(--border); border-radius: 8px; background: var(--surface); cursor: pointer; font-weight: 600; }
    .preset-btn.active { background: var(--primary); color: #fff; border-color: var(--primary); }
    .mode-grid { display: grid; grid-template-columns: repeat(3, 1fr); gap: 0.5rem; }
    .mode-card {
      text-align: left; padding: 0.75rem; border: 1px solid var(--border); border-radius: 8px;
      background: var(--surface); cursor: pointer; display: flex; flex-direction: column; gap: 0.25rem;
    }
    .mode-card span { font-size: 0.8rem; color: var(--muted); }
    .mode-card.active { border-color: var(--primary); background: #ecfdf5; }
    .guest-box { padding: 1rem; border: 1px solid var(--border); border-radius: 10px; margin-bottom: 1rem; background: var(--bg); }
    .session-actions { display: flex; gap: 0.5rem; flex-wrap: wrap; margin-top: 1rem; }
    .full-width { width: 100%; }
    @media (max-width: 700px) { .mode-grid { grid-template-columns: 1fr; } }
  `]
})
export class CheckoutComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly campaignService = inject(CampaignService);
  private readonly donationService = inject(DonationService);
  readonly auth = inject(AuthService);

  readonly presets = [10, 25, 50, 100];
  readonly post = signal<PostSummary | null>(null);
  readonly session = signal<CheckoutSessionResponse | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);

  readonly availableMethods = computed<PaymentMethodOption[]>(() => {
    const p = this.post();
    if (!p) return [];
    const methods: PaymentMethodOption[] = [];
    if (p.hasVerifiedPayout || environment.enableDirectCardCheckout) {
      methods.push({
        id: 'Card',
        title: 'Card / Gateway',
        subtitle: 'Pay securely by card via Stripe Checkout'
      });
    }
    if (p.paypalLink || environment.enableDirectPayPalCheckout) {
      methods.push({
        id: 'PayPal',
        title: 'PayPal',
        subtitle: 'Locked amount via PayPal Checkout'
      });
    }
    if (p.bankIban || environment.enableDirectBankTransferCheckout) {
      methods.push({
        id: 'BankTransferPis',
        title: 'Instant Bank Transfer',
        subtitle: 'Bank transfer via Stripe Checkout'
      });
    }
    return methods;
  });

  postId = '';
  amount = 25;
  visibility: DonationVisibility = 'NameOnly';
  paymentMethod: PaymentMethod | undefined;
  guestName = '';
  guestEmail = '';
  supporterComment = '';

  ngOnInit(): void {
    this.postId = this.route.snapshot.paramMap.get('postId')!;
    const requestedMethod = this.route.snapshot.queryParamMap.get('method');

    this.campaignService.getPostById(this.postId).subscribe({
      next: (p) => {
        this.post.set(p);
        const methods = this.availableMethods();
        const matchingRequested = methods.find(
          (m) => m.id.toLowerCase() === (requestedMethod ?? '').toLowerCase()
        );
        this.paymentMethod = matchingRequested?.id ?? methods[0]?.id;
      },
      error: () => {}
    });
  }

  submit(): void {
    this.loading.set(true);
    this.error.set(null);

    this.donationService.createCheckout({
      postId: this.postId,
      amount: this.amount,
      visibility: this.visibility,
      paymentMethod: this.paymentMethod,
      guestName: !this.auth.isAuthenticated() && this.visibility !== 'Secret' ? this.guestName : undefined,
      guestEmail: !this.auth.isAuthenticated() && this.guestEmail ? this.guestEmail : undefined,
      supporterComment: this.visibility === 'NameAndComment' ? this.supporterComment : undefined
    }).subscribe({
      next: (res) => {
        try {
          sessionStorage.setItem('hawli_last_checkout_post_id', this.postId);
        } catch {
          // Ignore storage errors in restricted contexts
        }
        this.session.set(res);
        this.loading.set(false);
      },
      error: (err) => {
        this.error.set(err?.error?.error || 'Could not initiate checkout.');
        this.loading.set(false);
      }
    });
  }

  sessionHeading(session: CheckoutSessionResponse): string {
    switch (session.paymentMethod) {
      case 'PayPal':
        return 'PayPal Order Ready';
      case 'BankTransferPis':
        return 'Bank Transfer Ready (PIS)';
      default:
        return 'Checkout Session Ready';
    }
  }

  sessionDescription(session: CheckoutSessionResponse): string {
    switch (session.paymentMethod) {
      case 'PayPal':
        return 'Approve your locked donation amount on PayPal. Hawli will update the campaign automatically once PayPal confirms the payment webhook.';
      case 'BankTransferPis':
        return 'Authorize the pre-filled transfer in your banking app. Hawli will confirm the donation automatically via Open Banking webhook.';
      default:
        return 'Proceed to the external payment gateway to complete your direct-payout donation.';
    }
  }

  sessionCtaLabel(session: CheckoutSessionResponse): string {
    switch (session.paymentMethod) {
      case 'PayPal':
        return 'Approve on PayPal';
      case 'BankTransferPis':
        return 'Authorize Bank Transfer';
      default:
        return 'Proceed to Payment Gateway';
    }
  }
}
