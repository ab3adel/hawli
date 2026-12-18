import { CommonModule } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ApprovedCharity, MyProfile, SocialLink } from '../../core/models/auth.models';
import { DonationService, MyDonation } from '../../core/services/donation.service';
import { ProfileService } from '../../core/services/profile.service';

@Component({
  selector: 'app-my-profile',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink],
  template: `
    @if (profile(); as p) {
      <div class="profile-grid">
        <section class="card">
          <div class="header-row">
            <div>
              <h1>{{ p.fullName }}</h1>
              <span class="badge">{{ p.userType }}</span>
              @if (p.isVerifiedCharity) {
                <span class="badge badge-success">Verified Charity · {{ p.followerCount }} followers</span>
              } @else if (p.userType === 'Charity') {
                <span class="badge badge-warn">Verification: {{ p.charityStatus }}</span>
              }
            </div>
            @if (p.userType === 'Charity') {
              <a class="btn btn-secondary" routerLink="/charity-verification">Verification Docs</a>
            }
          </div>

          @if (message()) {
            <div class="alert alert-info">{{ message() }}</div>
          }

          <form (ngSubmit)="saveProfile()">
            <label class="field">
              <span>{{ p.userType === 'Charity' ? 'Organization Name' : 'Full Name' }}</span>
              <input type="text" name="fullName" [(ngModel)]="form.fullName" required />
            </label>

            <label class="field">
              <span>{{ p.userType === 'Charity' ? 'Mission' : 'Bio' }}</span>
              <textarea name="bio" [(ngModel)]="form.bio" rows="3"></textarea>
            </label>

            <div class="two-col">
              <label class="field">
                <span>Contact Phone</span>
                <input type="text" name="contactPhone" [(ngModel)]="form.contactPhone" />
              </label>
              <label class="field">
                <span>Contact Email</span>
                <input type="email" name="contactEmail" [(ngModel)]="form.contactEmail" />
              </label>
            </div>

            @if (p.userType === 'Individual') {
              <label class="field">
                <span>Study / Educational Background</span>
                <input type="text" name="studyInfo" [(ngModel)]="form.studyInfo" />
              </label>
            }

            <h3 style="margin-top:1.25rem;">Alternative Receiving Methods (Optional)</h3>
            <label class="field">
              <span>PayPal Link (e.g., https://paypal.me/yourname)</span>
              <input type="url" name="paypalLink" [(ngModel)]="form.paypalLink" placeholder="https://paypal.me/..." />
            </label>

            <div class="two-col">
              <label class="field">
                <span>Bank IBAN</span>
                <input type="text" name="bankIban" [(ngModel)]="form.bankIban" placeholder="DE89 3704 0044 ..." />
              </label>
              <label class="field">
                <span>Bank / Account Holder Details</span>
                <input type="text" name="bankDetails" [(ngModel)]="form.bankDetails" placeholder="Bank name, account holder..." />
              </label>
            </div>

            <button class="btn btn-primary" type="submit" [disabled]="saving()">
              {{ saving() ? 'Saving...' : 'Save Profile' }}
            </button>
          </form>
        </section>

        <section class="stack">
          <div class="card">
            <h2>Connected Payout Account</h2>
            <p class="muted">
              Status: <strong>{{ p.payoutStatus }}</strong>
              @if (p.payoutAccountId) {
                <span>({{ p.payoutAccountId }})</span>
              }
            </p>
            <button class="btn btn-secondary" type="button" (click)="startPayoutOnboarding()">
              {{ p.payoutStatus === 'Verified' ? 'Manage Payout Account' : 'Connect Payout Account' }}
            </button>
            @if (onboardingUrl()) {
              <p class="muted" style="margin-top:0.75rem;">
                Onboarding link generated: <a [href]="onboardingUrl()" target="_blank" rel="noopener">Open Stripe Connect</a>
              </p>
            }
          </div>

          <div class="card">
            <h2>Social Media Links</h2>
            @for (link of socialLinks; track $index) {
              <div class="social-row">
                <select [(ngModel)]="link.platform" [name]="'platform_' + $index">
                  <option value="LinkedIn">LinkedIn</option>
                  <option value="X">X</option>
                  <option value="Facebook">Facebook</option>
                  <option value="Instagram">Instagram</option>
                  <option value="Website">Website</option>
                </select>
                <input type="url" [(ngModel)]="link.url" [name]="'url_' + $index" placeholder="https://..." />
                <button class="btn btn-danger" type="button" (click)="removeSocial($index)">×</button>
              </div>
            }
            <div class="actions">
              <button class="btn btn-secondary" type="button" (click)="addSocial()">+ Add Link</button>
              <button class="btn btn-primary" type="button" (click)="saveSocials()">Save Links</button>
            </div>
          </div>

          @if (p.userType === 'Individual') {
            <div class="card">
              <h2>Followed Charities ({{ followedCharities().length }})</h2>
              @for (c of followedCharities(); track c.id) {
                <div class="follow-item">
                  <a [routerLink]="['/users', c.id]">{{ c.fullName }}</a>
                  <span class="muted">{{ c.followerCount }} followers</span>
                </div>
              } @empty {
                <p class="muted">You are not following any verified charities yet.</p>
              }
            </div>
          }

          <div class="card">
            <h2>My Donations ({{ myDonations().length }})</h2>
            @for (d of myDonations(); track d.id) {
              <div class="follow-item">
                <div>
                  <a [routerLink]="['/campaigns', d.postId]">{{ d.postTitle || 'Campaign' }}</a>
                  <div class="muted">{{ d.status }} · {{ d.isAnonymous ? 'Secret' : 'Public' }}</div>
                </div>
                <strong>{{ d.amount | number:'1.2-2' }} {{ d.currency }}</strong>
              </div>
            } @empty {
              <p class="muted">You haven't made any donations yet.</p>
            }
          </div>
        </section>
      </div>
    } @else {
      <p class="muted">Loading profile...</p>
    }
  `,
  styles: [`
    .profile-grid { display: grid; grid-template-columns: 1.2fr 1fr; gap: 1.5rem; }
    .stack { display: flex; flex-direction: column; gap: 1.5rem; }
    .header-row { display: flex; justify-content: space-between; align-items: flex-start; gap: 1rem; margin-bottom: 1rem; }
    .two-col { display: grid; grid-template-columns: 1fr 1fr; gap: 1rem; }
    .social-row { display: grid; grid-template-columns: 130px 1fr auto; gap: 0.5rem; margin-bottom: 0.5rem; }
    .actions { display: flex; gap: 0.5rem; margin-top: 0.75rem; }
    .follow-item { display: flex; justify-content: space-between; padding: 0.4rem 0; border-bottom: 1px solid var(--border); }
    @media (max-width: 900px) { .profile-grid { grid-template-columns: 1fr; } }
  `]
})
export class MyProfileComponent implements OnInit {
  private readonly profileService = inject(ProfileService);
  private readonly donationService = inject(DonationService);

  readonly profile = signal<MyProfile | null>(null);
  readonly followedCharities = signal<ApprovedCharity[]>([]);
  readonly myDonations = signal<MyDonation[]>([]);
  readonly onboardingUrl = signal<string | null>(null);
  readonly saving = signal(false);
  readonly message = signal<string | null>(null);

  form = { fullName: '', bio: '', contactPhone: '', contactEmail: '', studyInfo: '', paypalLink: '', bankIban: '', bankDetails: '' };
  socialLinks: SocialLink[] = [];

  ngOnInit(): void {
    this.profileService.getMyProfile().subscribe((p) => {
      this.profile.set(p);
      this.form = {
        fullName: p.fullName,
        bio: p.bio ?? '',
        contactPhone: p.contactPhone ?? '',
        contactEmail: p.contactEmail ?? '',
        studyInfo: p.studyInfo ?? '',
        paypalLink: p.paypalLink ?? '',
        bankIban: p.bankIban ?? '',
        bankDetails: p.bankDetails ?? ''
      };
      this.socialLinks = p.socialLinks.map((s) => ({ ...s }));

      if (p.userType === 'Individual') {
        this.profileService.getFollowedCharities().subscribe((list) => this.followedCharities.set(list));
      }
      this.donationService.getMyDonations().subscribe({
        next: (list) => this.myDonations.set(list),
        error: () => {}
      });
    });
  }

  saveProfile(): void {
    this.saving.set(true);
    this.profileService.updateMyProfile(this.form).subscribe({
      next: (updated) => {
        this.profile.set(updated);
        this.message.set('Profile updated successfully.');
        this.saving.set(false);
      },
      error: (err) => {
        this.message.set(err?.error?.error || 'Failed to update profile.');
        this.saving.set(false);
      }
    });
  }

  addSocial(): void {
    this.socialLinks.push({ platform: 'Website', url: '' });
  }

  removeSocial(index: number): void {
    this.socialLinks.splice(index, 1);
  }

  saveSocials(): void {
    this.profileService.updateSocialLinks(this.socialLinks.filter((l) => l.url.trim())).subscribe({
      next: (links) => {
        this.socialLinks = links.map((l) => ({ ...l }));
        this.message.set('Social links updated.');
      },
      error: (err) => this.message.set(err?.error?.error || 'Invalid social link.')
    });
  }

  startPayoutOnboarding(): void {
    this.profileService.initiatePayoutOnboarding().subscribe({
      next: (res) => {
        this.onboardingUrl.set(res.onboardingUrl);
        this.message.set(`Payout onboarding initiated (${res.payoutStatus}).`);
      },
      error: (err) => this.message.set(err?.error?.error || 'Failed to start payout onboarding.')
    });
  }
}
