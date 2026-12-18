import { CommonModule } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PostSummary } from '../../core/models/campaign.models';
import { CampaignService } from '../../core/services/campaign.service';

@Component({
  selector: 'app-following-feed',
  standalone: true,
  imports: [CommonModule, RouterLink],
  template: `
    <div class="header-row">
      <div>
        <h1>Affiliated Charities Feed</h1>
        <p class="muted">Latest cases published by verified charities you follow.</p>
      </div>
      <a class="btn btn-secondary" routerLink="/explore">Browse All Campaigns</a>
    </div>

    @if (loading()) {
      <p class="muted">Loading affiliated charity campaigns...</p>
    } @else {
      <div class="feed-list">
        @for (post of posts(); track post.id) {
          <article class="card">
            <div class="meta-row">
              <a [routerLink]="['/users', post.creatorId]" class="creator">{{ post.creatorName }}</a>
              <span class="badge badge-success">Verified Charity</span>
              @if (post.deadline) {
                <span class="badge badge-warn">Ends {{ post.deadline | date:'mediumDate' }}</span>
              }
            </div>
            <h2>
              <a [routerLink]="['/campaigns', post.id]">{{ post.title || 'Charity Relief Case' }}</a>
            </h2>
            <p class="muted">{{ post.description }}</p>
            <div class="actions">
              <a class="btn btn-secondary" [routerLink]="['/campaigns', post.id]">View Case</a>
              <a class="btn btn-primary" [routerLink]="['/checkout', post.id]">Donate</a>
            </div>
          </article>
        } @empty {
          <div class="card">
            <p class="muted">No posts from followed charities yet. Follow a Verified Charity from their profile or Explore page.</p>
          </div>
        }
      </div>
    }
  `,
  styles: [`
    .header-row { display: flex; justify-content: space-between; align-items: center; gap: 1rem; margin-bottom: 1.5rem; }
    .feed-list { display: flex; flex-direction: column; gap: 1rem; }
    .meta-row { display: flex; gap: 0.5rem; align-items: center; margin-bottom: 0.5rem; }
    .creator { font-weight: 700; color: var(--primary); text-decoration: none; }
    h2 a { color: var(--text); text-decoration: none; }
    .actions { display: flex; gap: 0.5rem; margin-top: 1rem; }
  `]
})
export class FollowingFeedComponent implements OnInit {
  private readonly campaignService = inject(CampaignService);

  readonly posts = signal<PostSummary[]>([]);
  readonly loading = signal(true);

  ngOnInit(): void {
    this.campaignService.getFollowingFeed().subscribe({
      next: (res) => {
        this.posts.set(res.items);
        this.loading.set(false);
      },
      error: () => this.loading.set(false)
    });
  }
}
