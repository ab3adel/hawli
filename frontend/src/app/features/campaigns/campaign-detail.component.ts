import { CommonModule } from '@angular/common';
import { Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { CampaignComment, PostSummary, PublicDonation } from '../../core/models/campaign.models';
import { AuthService } from '../../core/services/auth.service';
import { CampaignService } from '../../core/services/campaign.service';
import { NotificationService } from '../../core/services/notification.service';
import { ProfileService } from '../../core/services/profile.service';

@Component({
  selector: 'app-campaign-detail',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink],
  template: `
    @if (donationPopup(); as popupStatus) {
      <div class="popup-backdrop" role="dialog" aria-modal="true" (click)="closeDonationPopup()">
        <div class="popup-card" [class.popup-success]="popupStatus === 'success'" [class.popup-failed]="popupStatus === 'failed'" (click)="$event.stopPropagation()">
          <div class="popup-icon">
            {{ popupStatus === 'success' ? '✓' : '✕' }}
          </div>
          @if (popupStatus === 'success') {
            <h2>Donation Successful!</h2>
            <p class="muted">
              Thank you for supporting this campaign. Your donation has been received and the campaign progress will update automatically once confirmed.
            </p>
            <div class="popup-actions">
              <button class="btn btn-primary" type="button" (click)="closeDonationPopup()">Continue</button>
            </div>
          } @else {
            <h2>Donation Not Completed</h2>
            <p class="muted">
              Your payment was canceled or did not succeed. No charge was made—you can try again whenever you're ready.
            </p>
            <div class="popup-actions">
              @if (post(); as p) {
                <a class="btn btn-primary" [routerLink]="['/checkout', p.id]" (click)="closeDonationPopup()">Try Again</a>
              }
              <button class="btn btn-secondary" type="button" (click)="closeDonationPopup()">Close</button>
            </div>
          }
        </div>
      </div>
    }

    @if (post(); as p) {
      <div class="detail-grid">
        <div class="main-col">
          <div class="card">
            <div class="meta-row">
              <a [routerLink]="['/users', p.creatorId]" class="creator">{{ p.creatorName }}</a>
              @if (p.isVerifiedCharity) {
                <span class="badge badge-success">Verified Charity</span>
              }
              <span class="badge">{{ p.status }}</span>
              @if (p.deadline) {
                <span class="badge badge-warn">Ends {{ p.deadline | date:'mediumDate' }}</span>
              }
            </div>

            <h1>{{ p.title || 'Humanitarian Support Request' }}</h1>

            @if (p.media.length) {
              <div class="media-gallery">
                @for (m of p.media; track m.id) {
                  @if (m.mediaType === 'Video') {
                    <video [src]="m.url" controls class="media-item"></video>
                  } @else {
                    <img [src]="m.url" [alt]="p.title || 'Campaign media'" class="media-item" />
                  }
                }
              </div>
            }

            <p class="story">{{ p.description }}</p>

            <div class="action-bar">
              <button class="btn btn-secondary" type="button" (click)="share(p.id)">
                Share ({{ p.shareCount }})
              </button>
              <button class="btn btn-ghost" type="button" (click)="toggleReportForm()">
                Report Campaign
              </button>
              @if (p.isVerifiedCharity && auth.isIndividual()) {
                <button class="btn btn-secondary" type="button" (click)="toggleFollow(p.creatorId)">
                  {{ following() ? 'Unfollow Charity' : 'Follow Charity' }}
                </button>
              }
            </div>

            @if (feedback()) {
              <div class="alert alert-info" style="margin-top:0.75rem;">{{ feedback() }}</div>
            }

            @if (showReportForm()) {
              <form (ngSubmit)="submitReport(p.id)" class="report-box">
                <label class="field">
                  <span>Reason</span>
                  <input type="text" name="reportReason" [(ngModel)]="reportReason" required placeholder="e.g., Misleading information" />
                </label>
                <label class="field">
                  <span>Details (optional)</span>
                  <textarea name="reportDetails" [(ngModel)]="reportDetails" rows="2"></textarea>
                </label>
                <button class="btn btn-danger" type="submit">Submit Report</button>
              </form>
            }
          </div>

          <div class="card" style="margin-top:1.5rem;">
            <h2>Comments ({{ comments().length }})</h2>

            @if (auth.isAuthenticated()) {
              <form (ngSubmit)="postComment(p.id)" class="comment-form">
                <textarea name="commentText" [(ngModel)]="commentText" rows="2" required placeholder="Leave a message of support..."></textarea>
                <button class="btn btn-primary" type="submit">Post Comment</button>
              </form>
            } @else {
              <p class="muted">
                <a routerLink="/auth/login">Sign in</a> to post a standalone comment, or donate with a public supporter message.
              </p>
            }

            @for (c of comments(); track c.id) {
              <div class="comment-row">
                <div class="comment-header">
                  <strong>{{ c.authorDisplayName }}</strong>
                  @if (c.isVerifiedDonorComment) {
                    <span class="badge badge-success">Verified Donor</span>
                  }
                  <span class="muted">{{ c.createdAt | date:'short' }}</span>
                </div>
                <p>{{ c.content }}</p>
              </div>
            } @empty {
              <p class="muted">No comments yet.</p>
            }
          </div>
        </div>

        <aside class="side-col">
          <div class="card">
            <div class="raised">{{ p.raisedAmount | number:'1.0-2' }} {{ p.currency }}</div>
            <div class="muted">raised of {{ p.goalAmount | number:'1.0-2' }} {{ p.currency }} goal</div>

            <div class="progress-bar">
              <div class="progress-fill" [style.width.%]="progressPercent(p)"></div>
            </div>
            <p class="muted">{{ p.donorCount }} donations</p>

            <a class="btn btn-primary full-width" [routerLink]="['/checkout', p.id]">
              Donate Now
            </a>

            @if (p.paypalLink) {
              <a
                class="btn btn-secondary full-width"
                style="margin-top:0.5rem;"
                [routerLink]="['/checkout', p.id]"
                [queryParams]="{ method: 'PayPal' }">
                Donate via PayPal
              </a>
            }

            @if (p.bankIban) {
              <a
                class="btn btn-secondary full-width"
                style="margin-top:0.5rem;"
                [routerLink]="['/checkout', p.id]"
                [queryParams]="{ method: 'BankTransferPis' }">
                Instant Bank Transfer (IBAN)
              </a>
              <div class="iban-box" style="margin-top:0.75rem;">
                <strong>Beneficiary IBAN</strong>
                <div><code>{{ p.bankIban }}</code></div>
                @if (p.bankDetails) {
                  <div class="muted">{{ p.bankDetails }}</div>
                }
              </div>
            }
          </div>

          <div class="card" style="margin-top:1.5rem;">
            <h2>Recent Donations</h2>
            @for (d of donations(); track d.id) {
              <div class="donor-row">
                <div>
                  <strong>{{ d.donorDisplayName }}</strong>
                  @if (d.supporterComment) {
                    <div class="muted">"{{ d.supporterComment }}"</div>
                  }
                </div>
                <strong>{{ d.amount | number:'1.0-0' }} {{ d.currency }}</strong>
              </div>
            } @empty {
              <p class="muted">Be the first to donate!</p>
            }
          </div>
        </aside>
      </div>
    } @else {
      <p class="muted">Loading campaign...</p>
    }
  `,
  styles: [`
    .detail-grid { display: grid; grid-template-columns: 1.5fr 1fr; gap: 1.5rem; }
    .meta-row { display: flex; gap: 0.5rem; align-items: center; flex-wrap: wrap; margin-bottom: 0.75rem; }
    .creator { font-weight: 700; color: var(--primary); text-decoration: none; }
    .media-gallery { display: grid; gap: 0.75rem; margin: 1rem 0; }
    .media-item { width: 100%; max-height: 360px; object-fit: cover; border-radius: 10px; }
    .story { line-height: 1.7; white-space: pre-wrap; }
    .action-bar { display: flex; gap: 0.5rem; flex-wrap: wrap; margin-top: 1rem; }
    .report-box { margin-top: 1rem; padding-top: 1rem; border-top: 1px solid var(--border); }
    .comment-form { display: flex; flex-direction: column; gap: 0.5rem; margin-bottom: 1rem; }
    .comment-form textarea { padding: 0.6rem; border: 1px solid var(--border); border-radius: 8px; font: inherit; }
    .comment-row { padding: 0.75rem 0; border-bottom: 1px solid var(--border); }
    .comment-header { display: flex; gap: 0.5rem; align-items: center; font-size: 0.85rem; }
    .raised { font-size: 1.65rem; font-weight: 800; color: var(--primary); }
    .progress-bar { height: 10px; background: var(--bg); border-radius: 999px; overflow: hidden; margin: 0.75rem 0; }
    .progress-fill { height: 100%; background: var(--primary); }
    .full-width { width: 100%; }
    .donor-row { display: flex; justify-content: space-between; align-items: flex-start; padding: 0.65rem 0; border-bottom: 1px solid var(--border); }
    .popup-backdrop {
      position: fixed; inset: 0; background: rgba(15, 23, 42, 0.55);
      display: flex; align-items: center; justify-content: center; padding: 1rem; z-index: 1000;
    }
    .popup-card {
      background: var(--surface, #fff); border-radius: 14px; padding: 1.75rem;
      max-width: 440px; width: 100%; text-align: center;
      box-shadow: 0 20px 45px rgba(15, 23, 42, 0.2); border: 1px solid var(--border);
    }
    .popup-card h2 { margin: 0.75rem 0 0.5rem; }
    .popup-icon {
      width: 52px; height: 52px; border-radius: 999px; margin: 0 auto;
      display: inline-flex; align-items: center; justify-content: center;
      font-size: 1.5rem; font-weight: 800; color: #fff;
    }
    .popup-success .popup-icon { background: #16a34a; }
    .popup-failed .popup-icon { background: #dc2626; }
    .popup-actions { display: flex; gap: 0.75rem; justify-content: center; margin-top: 1.25rem; }
    @media (max-width: 900px) { .detail-grid { grid-template-columns: 1fr; } }
  `]
})
export class CampaignDetailComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly campaignService = inject(CampaignService);
  private readonly profileService = inject(ProfileService);
  private readonly notificationService = inject(NotificationService);
  readonly auth = inject(AuthService);

  readonly post = signal<PostSummary | null>(null);
  readonly comments = signal<CampaignComment[]>([]);
  readonly donations = signal<PublicDonation[]>([]);
  readonly following = signal(false);
  readonly showReportForm = signal(false);
  readonly feedback = signal<string | null>(null);
  readonly donationPopup = signal<'success' | 'failed' | null>(null);

  commentText = '';
  reportReason = '';
  reportDetails = '';

  ngOnInit(): void {
    const id = this.route.snapshot.paramMap.get('id')!;
    this.loadCampaignData(id);

    const donationStatus = this.route.snapshot.queryParamMap.get('donation');
    if (donationStatus === 'success' || donationStatus === 'failed') {
      this.donationPopup.set(donationStatus);
      this.router.navigate([], {
        relativeTo: this.route,
        queryParams: { donation: null },
        queryParamsHandling: 'merge',
        replaceUrl: true
      });

      if (donationStatus === 'success') {
        const refreshTimer = setTimeout(() => {
          this.loadCampaignData(id);
          if (this.auth.isAuthenticated()) {
            this.notificationService.refreshUnreadCount();
          }
        }, 2500);
        this.destroyRef.onDestroy(() => clearTimeout(refreshTimer));
      }
    }
  }

  closeDonationPopup(): void {
    this.donationPopup.set(null);
  }

  private loadCampaignData(id: string): void {
    this.campaignService.getPostById(id).subscribe((p) => this.post.set(p));
    this.campaignService.getComments(id).subscribe((c) => this.comments.set(c));
    this.campaignService.getPublicDonations(id).subscribe((d) => this.donations.set(d));
  }

  progressPercent(post: PostSummary): number {
    if (!post.goalAmount) return 0;
    return Math.min(100, Math.round((post.raisedAmount / post.goalAmount) * 100));
  }

  postComment(postId: string): void {
    if (!this.commentText.trim()) return;
    this.campaignService.addComment(postId, this.commentText).subscribe((c) => {
      this.comments.update((list) => [...list, c]);
      this.commentText = '';
    });
  }

  share(postId: string): void {
    if (!this.auth.isAuthenticated()) {
      this.router.navigate(['/auth/login'], { queryParams: { returnUrl: `/campaigns/${postId}` } });
      return;
    }
    this.campaignService.sharePost(postId).subscribe((res) => {
      this.post.update((p) => (p ? { ...p, shareCount: res.shareCount } : p));
      this.feedback.set('Campaign link shared!');
    });
  }

  toggleFollow(charityId: string): void {
    const obs = this.following()
      ? this.profileService.unfollowCharity(charityId)
      : this.profileService.followCharity(charityId);
    obs.subscribe((res) => this.following.set(res.followed));
  }

  toggleReportForm(): void {
    if (!this.auth.isAuthenticated()) {
      this.router.navigate(['/auth/login'], { queryParams: { returnUrl: this.router.url } });
      return;
    }
    this.showReportForm.update((v) => !v);
  }

  submitReport(postId: string): void {
    if (!this.reportReason.trim()) return;
    this.campaignService.reportTarget('Post', postId, this.reportReason, this.reportDetails).subscribe(() => {
      this.showReportForm.set(false);
      this.reportReason = '';
      this.reportDetails = '';
      this.feedback.set('Report submitted to Hawli moderators.');
    });
  }
}
