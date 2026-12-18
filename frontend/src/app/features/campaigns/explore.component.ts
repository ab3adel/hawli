import { CommonModule } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { PostSummary } from '../../core/models/campaign.models';
import { CampaignService } from '../../core/services/campaign.service';

@Component({
  selector: 'app-explore',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink],
  template: `
    <div class="explore-header">
      <div>
        <h1>Explore Campaigns</h1>
        <p class="muted">Support verified charities and individuals making a direct impact.</p>
      </div>
      <div class="filters">
        <input
          type="search"
          [(ngModel)]="search"
          (keyup.enter)="load()"
          placeholder="Search campaigns..."
          class="search-input" />
        <select [(ngModel)]="sort" (change)="load()" class="sort-select">
          <option value="recent">Most Recent</option>
          <option value="urgent">Urgent (Deadline)</option>
        </select>
        <button class="btn btn-primary" type="button" (click)="load()">Search</button>
      </div>
    </div>

    @if (loading()) {
      <p class="muted">Loading campaigns...</p>
    } @else {
      <div class="campaign-grid">
        @for (post of posts(); track post.id) {
          <article class="card campaign-card">
            @if (post.media.length && post.media[0].mediaType === 'Image') {
              <img [src]="post.media[0].url" [alt]="post.title || 'Campaign image'" class="cover-img" />
            }
            <div class="meta-row">
              <a [routerLink]="['/users', post.creatorId]" class="creator-link">{{ post.creatorName }}</a>
              @if (post.isVerifiedCharity) {
                <span class="badge badge-success">Verified Charity</span>
              }
              @if (post.deadline) {
                <span class="badge badge-warn">Ends {{ post.deadline | date:'mediumDate' }}</span>
              }
            </div>

            <h2>
              <a [routerLink]="['/campaigns', post.id]" class="title-link">
                {{ post.title || 'Humanitarian Support Request' }}
              </a>
            </h2>
            <p class="excerpt">{{ post.description }}</p>

            <div class="progress-wrap">
              <div class="progress-bar">
                <div class="progress-fill" [style.width.%]="progressPercent(post)"></div>
              </div>
              <div class="stats-row">
                <strong>{{ post.raisedAmount | number:'1.0-0' }} {{ post.currency }}</strong>
                <span class="muted">of {{ post.goalAmount | number:'1.0-0' }} {{ post.currency }} · {{ post.donorCount }} donors</span>
              </div>
            </div>

            <div class="card-actions">
              <a class="btn btn-secondary" [routerLink]="['/campaigns', post.id]">View Details</a>
              <a class="btn btn-primary" [routerLink]="['/checkout', post.id]">Donate Now</a>
            </div>
          </article>
        } @empty {
          <div class="card" style="grid-column:1/-1;text-align:center;">
            <p class="muted">No active campaigns matched your search.</p>
          </div>
        }
      </div>
    }
  `,
  styles: [`
    .explore-header { display: flex; justify-content: space-between; align-items: flex-end; gap: 1rem; flex-wrap: wrap; margin-bottom: 1.5rem; }
    .filters { display: flex; gap: 0.5rem; align-items: center; flex-wrap: wrap; }
    .search-input, .sort-select { padding: 0.55rem 0.75rem; border: 1px solid var(--border); border-radius: 8px; background: #fff; font: inherit; }
    .campaign-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(310px, 1fr)); gap: 1.25rem; }
    .campaign-card { display: flex; flex-direction: column; gap: 0.75rem; }
    .cover-img { width: 100%; height: 180px; object-fit: cover; border-radius: 8px; }
    .meta-row { display: flex; align-items: center; gap: 0.4rem; flex-wrap: wrap; font-size: 0.85rem; }
    .creator-link { color: var(--primary); font-weight: 600; text-decoration: none; }
    .title-link { color: var(--text); text-decoration: none; font-size: 1.15rem; }
    .excerpt { color: var(--muted); font-size: 0.92rem; display: -webkit-box; -webkit-line-clamp: 3; -webkit-box-orient: vertical; overflow: hidden; margin: 0; }
    .progress-bar { height: 8px; background: var(--bg); border-radius: 999px; overflow: hidden; margin-bottom: 0.4rem; }
    .progress-fill { height: 100%; background: var(--primary); border-radius: 999px; }
    .stats-row { display: flex; justify-content: space-between; font-size: 0.85rem; }
    .card-actions { display: flex; gap: 0.5rem; margin-top: auto; }
    .card-actions .btn { flex: 1; }
  `]
})
export class ExploreComponent implements OnInit {
  private readonly campaignService = inject(CampaignService);

  readonly posts = signal<PostSummary[]>([]);
  readonly loading = signal(true);
  search = '';
  sort: 'recent' | 'urgent' = 'recent';

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.campaignService.getFeed(this.search, this.sort).subscribe({
      next: (res) => {
        this.posts.set(res.items);
        this.loading.set(false);
      },
      error: () => this.loading.set(false)
    });
  }

  progressPercent(post: PostSummary): number {
    if (!post.goalAmount) return 0;
    return Math.min(100, Math.round((post.raisedAmount / post.goalAmount) * 100));
  }
}
