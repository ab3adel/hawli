import { CommonModule } from '@angular/common';
import { HttpEventType } from '@angular/common/http';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MyProfile } from '../../core/models/auth.models';
import { PostMediaItemInput, SubmitPostResponse } from '../../core/models/campaign.models';
import { CampaignService } from '../../core/services/campaign.service';
import { ProfileService } from '../../core/services/profile.service';

@Component({
  selector: 'app-create-campaign',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink],
  template: `
    <div class="card create-card">
      <h1>Start a Donation Campaign</h1>
      <p class="muted">Share your story and funding goal. No category selection needed.</p>

      @if (profile(); as p) {
        @if (p.userType === 'Charity' && !p.isVerifiedCharity) {
          <div class="alert alert-error">
            <strong>Charity Approval Required:</strong>
            Your Charity account must be <strong>Approved</strong> (<a routerLink="/charity-verification">Check Verification</a>).
          </div>
        } @else if (!hasAnyReceivingMethod()) {
          <div class="alert alert-info">
            Provide at least one receiving method below (a <strong>PayPal Link</strong>, <strong>Bank IBAN</strong>, or a <strong>Verified Payment Provider</strong> in your <a routerLink="/profile">Profile</a>).
          </div>
        }
      }

      @if (queuedResult(); as res) {
        <div class="alert alert-info">
          <strong>Queued / Going Live!</strong> Your campaign submission (<code>{{ res.submissionId }}</code>) has been accepted and will appear in Explore shortly.
          <div style="margin-top:0.75rem;">
            <a class="btn btn-primary" routerLink="/explore">Go to Explore</a>
          </div>
        </div>
      } @else {
        @if (error()) {
          <div class="alert alert-error">{{ error() }}</div>
        }

        <form (ngSubmit)="submit()" #form="ngForm">
          <label class="field">
            <span>Campaign Title (optional)</span>
            <input type="text" name="title" [(ngModel)]="title" maxlength="200" placeholder="e.g., Winter Relief Kits" />
          </label>

          <label class="field">
            <span>Story / Humanitarian Need *</span>
            <textarea name="story" [(ngModel)]="story" rows="5" required placeholder="Describe the situation and how funds will help..."></textarea>
          </label>

          <div class="two-col">
            <label class="field">
              <span>Goal Amount (USD) *</span>
              <input type="number" name="goalAmount" [(ngModel)]="goalAmount" required min="1" />
            </label>

            <label class="field">
              <span>Deadline (optional — leave blank for open-ended)</span>
              <input type="date" name="deadline" [(ngModel)]="deadline" />
            </label>
          </div>

          <div class="field">
            <span>Media (optional images or MP4 video)</span>
            <input type="file" accept="image/jpeg,image/png,image/webp,video/mp4" (change)="onFileSelected($event)" />
            @if (uploadProgress() !== null) {
              <div class="muted">Upload progress: {{ uploadProgress() }}%</div>
            }
            @if (uploadedMedia().length) {
              <div class="muted">{{ uploadedMedia().length }} media file(s) attached.</div>
            }
          </div>

          <h3 style="margin-top:1.25rem;">Direct Receiving Options (Optional if Provider is Verified)</h3>
          <label class="field">
            <span>PayPal Link</span>
            <input type="url" name="paypalLink" [(ngModel)]="paypalLink" placeholder="https://paypal.me/..." />
          </label>

          <div class="two-col">
            <label class="field">
              <span>Bank IBAN</span>
              <input type="text" name="bankIban" [(ngModel)]="bankIban" placeholder="DE89 3704 0044 ..." />
            </label>
            <label class="field">
              <span>Bank / Account Holder Details</span>
              <input type="text" name="bankDetails" [(ngModel)]="bankDetails" placeholder="Bank name, account holder..." />
            </label>
          </div>

          <button class="btn btn-primary" type="submit" [disabled]="submitting() || form.invalid || !hasAnyReceivingMethod()">
            {{ submitting() ? 'Submitting...' : 'Publish Campaign' }}
          </button>
        </form>
      }
    </div>
  `,
  styles: [`
    .create-card { max-width: 720px; margin: 1.5rem auto; }
    .two-col { display: grid; grid-template-columns: 1fr 1fr; gap: 1rem; }
    @media (max-width: 700px) { .two-col { grid-template-columns: 1fr; } }
  `]
})
export class CreateCampaignComponent implements OnInit {
  private readonly campaignService = inject(CampaignService);
  private readonly profileService = inject(ProfileService);

  readonly profile = signal<MyProfile | null>(null);
  readonly uploadedMedia = signal<PostMediaItemInput[]>([]);
  readonly uploadProgress = signal<number | null>(null);
  readonly queuedResult = signal<SubmitPostResponse | null>(null);
  readonly submitting = signal(false);
  readonly error = signal<string | null>(null);

  title = '';
  story = '';
  goalAmount = 500;
  deadline = '';
  paypalLink = '';
  bankIban = '';
  bankDetails = '';

  ngOnInit(): void {
    this.profileService.getMyProfile().subscribe({
      next: (p) => {
        this.profile.set(p);
        this.paypalLink = p.paypalLink ?? '';
        this.bankIban = p.bankIban ?? '';
        this.bankDetails = p.bankDetails ?? '';
      },
      error: () => {}
    });
  }

  hasAnyReceivingMethod(): boolean {
    const p = this.profile();
    return p?.payoutStatus === 'Verified' || !!this.paypalLink.trim() || !!this.bankIban.trim();
  }

  onFileSelected(event: Event): void {
    const file = (event.target as HTMLInputElement).files?.[0];
    if (!file) return;

    this.uploadProgress.set(0);
    this.error.set(null);

    this.campaignService.getMediaUploadUrl(file.name, file.type, file.size).subscribe({
      next: (presign) => {
        this.campaignService.uploadMediaToPresignedUrl(presign.uploadUrl, file).subscribe({
          next: (ev) => {
            if (ev.type === HttpEventType.UploadProgress && ev.total) {
              this.uploadProgress.set(Math.round((ev.loaded / ev.total) * 100));
            } else if (ev.type === HttpEventType.Response) {
              this.uploadProgress.set(100);
              this.uploadedMedia.update((list) => [
                ...list,
                {
                  objectKey: presign.storageKey,
                  contentType: file.type,
                  sizeBytes: file.size,
                  sortOrder: list.length
                }
              ]);
            }
          },
          error: () => {
            this.error.set('Media upload failed.');
            this.uploadProgress.set(null);
          }
        });
      },
      error: (err) => {
        this.error.set(err?.error?.error || 'Invalid media file.');
        this.uploadProgress.set(null);
      }
    });
  }

  submit(): void {
    this.submitting.set(true);
    this.error.set(null);

    this.campaignService.submitPost({
      title: this.title.trim() || undefined,
      story: this.story,
      goalAmount: this.goalAmount,
      currency: 'USD',
      deadline: this.deadline ? new Date(this.deadline).toISOString() : undefined,
      mediaItems: this.uploadedMedia(),
      paypalLink: this.paypalLink.trim() || undefined,
      bankIban: this.bankIban.trim() || undefined,
      bankDetails: this.bankDetails.trim() || undefined
    }).subscribe({
      next: (res) => {
        this.queuedResult.set(res);
        this.submitting.set(false);
      },
      error: (err) => {
        this.error.set(err?.error?.error || 'Could not queue campaign.');
        this.submitting.set(false);
      }
    });
  }
}
