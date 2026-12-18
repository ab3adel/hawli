import { CommonModule } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { PublicProfile } from '../../core/models/auth.models';
import { AuthService } from '../../core/services/auth.service';
import { ProfileService } from '../../core/services/profile.service';

@Component({
  selector: 'app-public-profile',
  standalone: true,
  imports: [CommonModule],
  template: `
    @if (profile(); as p) {
      <div class="card public-card">
        <div class="top-row">
          <div>
            <h1>{{ p.fullName }}</h1>
            <span class="badge">{{ p.userType }}</span>
            @if (p.isVerifiedCharity) {
              <span class="badge badge-success">Verified Charity · {{ p.followerCount ?? 0 }} followers</span>
            }
          </div>
          @if (p.isVerifiedCharity && auth.isIndividual()) {
            <button class="btn btn-primary" type="button" (click)="toggleFollow(p.id)">
              {{ following() ? 'Unfollow Charity' : 'Follow Charity' }}
            </button>
          }
        </div>

        @if (p.bio) {
          <p class="bio">{{ p.bio }}</p>
        }

        @if (p.studyInfo) {
          <p><strong>Education:</strong> {{ p.studyInfo }}</p>
        }

        <div class="contacts">
          @if (p.contactEmail) { <span>Email: {{ p.contactEmail }}</span> }
          @if (p.contactPhone) { <span>Phone: {{ p.contactPhone }}</span> }
        </div>

        @if (p.paypalLink || p.bankIban) {
          <div class="payout-box">
            <h3>Direct Support Details</h3>
            @if (p.paypalLink) {
              <div><strong>PayPal:</strong> <a [href]="p.paypalLink" target="_blank" rel="noopener">{{ p.paypalLink }}</a></div>
            }
            @if (p.bankIban) {
              <div><strong>Bank IBAN:</strong> <code>{{ p.bankIban }}</code></div>
              @if (p.bankDetails) {
                <div class="muted">{{ p.bankDetails }}</div>
              }
            }
          </div>
        }

        @if (p.socialLinks.length) {
          <div class="socials">
            <h3>Links</h3>
            <ul>
              @for (s of p.socialLinks; track s.url) {
                <li><a [href]="s.url" target="_blank" rel="noopener">{{ s.platform }}</a></li>
              }
            </ul>
          </div>
        }
      </div>
    } @else {
      <p class="muted">Loading profile...</p>
    }
  `,
  styles: [`
    .public-card { max-width: 720px; margin: 1.5rem auto; }
    .top-row { display: flex; justify-content: space-between; align-items: flex-start; gap: 1rem; margin-bottom: 1rem; }
    .bio { line-height: 1.6; margin-bottom: 1rem; }
    .contacts { display: flex; gap: 1.5rem; color: var(--muted); margin-bottom: 1rem; }
  `]
})
export class PublicProfileComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly profileService = inject(ProfileService);
  readonly auth = inject(AuthService);

  readonly profile = signal<PublicProfile | null>(null);
  readonly following = signal(false);

  ngOnInit(): void {
    const id = this.route.snapshot.paramMap.get('id')!;
    this.profileService.getPublicProfile(id).subscribe((p) => this.profile.set(p));
  }

  toggleFollow(charityId: string): void {
    const obs = this.following()
      ? this.profileService.unfollowCharity(charityId)
      : this.profileService.followCharity(charityId);

    obs.subscribe((res) => {
      this.following.set(res.followed);
      this.profileService.getPublicProfile(charityId).subscribe((p) => this.profile.set(p));
    });
  }
}
