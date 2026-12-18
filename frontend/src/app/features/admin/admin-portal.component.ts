import { CommonModule } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import {
  AdminDashboard,
  AdminIssue,
  AdminReport,
  AdminService,
  AuditLogItem,
  PendingCharity
} from '../../core/services/admin.service';

@Component({
  selector: 'app-admin-portal',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="admin-header">
      <h1>Hawli Admin Portal</h1>
      <div class="tabs">
        <button class="btn" [class.btn-primary]="tab() === 'overview'" [class.btn-secondary]="tab() !== 'overview'" (click)="tab.set('overview')">Overview</button>
        <button class="btn" [class.btn-primary]="tab() === 'charities'" [class.btn-secondary]="tab() !== 'charities'" (click)="loadCharities()">Charities ({{ pendingCharities().length }})</button>
        <button class="btn" [class.btn-primary]="tab() === 'moderation'" [class.btn-secondary]="tab() !== 'moderation'" (click)="loadModeration()">Reports & Issues</button>
        <button class="btn" [class.btn-primary]="tab() === 'audit'" [class.btn-secondary]="tab() !== 'audit'" (click)="loadAuditLogs()">Audit Logs</button>
      </div>
    </div>

    @if (feedback()) {
      <div class="alert alert-info">{{ feedback() }}</div>
    }

    @if (tab() === 'overview' && dashboard(); as d) {
      <div class="kpi-grid">
        <div class="card">
          <div class="muted">Users</div>
          <div class="kpi">{{ d.users.totalIndividuals }} Individuals</div>
          <div class="muted">{{ d.users.verifiedCharities }} Verified · {{ d.users.pendingCharities }} Pending · {{ d.users.bannedUsers }} Banned</div>
        </div>
        <div class="card">
          <div class="muted">Campaigns</div>
          <div class="kpi">{{ d.posts.activePosts }} Active</div>
          <div class="muted">{{ d.posts.totalPosts }} Total · {{ d.posts.completedPosts }} Completed · {{ d.posts.deletedPosts }} Deleted</div>
        </div>
        <div class="card">
          <div class="muted">Donations (Succeeded)</div>
          <div class="kpi">\${{ d.donations.totalSucceededAmount | number:'1.0-0' }}</div>
          <div class="muted">Registered: \${{ d.donations.registeredDonorAmount | number:'1.0-0' }} · Guest: \${{ d.donations.guestDonorAmount | number:'1.0-0' }}</div>
        </div>
        <div class="card">
          <div class="muted">Moderation Queue</div>
          <div class="kpi">{{ d.moderation.openReports }} Open Reports</div>
          <div class="muted">{{ d.moderation.openIssues }} Open Issues</div>
        </div>
      </div>

      <div class="card" style="margin-top:1.5rem;">
        <h2>Posts by Category</h2>
        @for (c of d.posts.byCategory; track c.category) {
          <div class="bar-row">
            <span>{{ c.category }}</span>
            <div class="bar-track">
              <div class="bar-fill" [style.width.%]="d.posts.totalPosts ? (c.count / d.posts.totalPosts) * 100 : 0"></div>
            </div>
            <strong>{{ c.count }}</strong>
          </div>
        }
      </div>
    }

    @if (tab() === 'charities') {
      <div class="stack">
        @for (c of pendingCharities(); track c.charityId) {
          <div class="card">
            <div class="row-between">
              <div>
                <h2>{{ c.organizationName }}</h2>
                <div class="muted">{{ c.email }} · Applied {{ c.createdAt | date:'mediumDate' }}</div>
              </div>
              <div class="actions">
                <button class="btn btn-primary" (click)="approveCharity(c.charityId)">Approve Charity</button>
              </div>
            </div>

            <h3>Verification Documents</h3>
            @for (doc of c.documents; track doc.id) {
              <div class="doc-item">
                <span>{{ doc.documentType }} ({{ doc.status }})</span>
                <a class="btn btn-secondary" [href]="doc.viewUrl" target="_blank" rel="noopener">Inspect Document</a>
              </div>
            }

            <div class="reject-row">
              <input type="text" [(ngModel)]="rejectReasons[c.charityId]" placeholder="Rejection reason..." />
              <button class="btn btn-danger" (click)="rejectCharity(c.charityId)">Reject</button>
            </div>
          </div>
        } @empty {
          <div class="card"><p class="muted">No pending charity applications.</p></div>
        }
      </div>
    }

    @if (tab() === 'moderation') {
      <div class="two-col">
        <div class="card">
          <h2>User Reports ({{ reports().length }})</h2>
          @for (r of reports(); track r.id) {
            <div class="mod-item">
              <div>
                <strong>{{ r.targetType }}</strong> · <span class="badge">{{ r.status }}</span>
                <div>{{ r.reason }}</div>
                @if (r.details) { <div class="muted">{{ r.details }}</div> }
              </div>
              <div class="actions">
                @if (r.targetType === 'Post') {
                  <button class="btn btn-danger" (click)="deletePost(r.targetId, r.reason)">Delete Post</button>
                } @else if (r.targetType === 'User') {
                  <button class="btn btn-danger" (click)="banUser(r.targetId, r.reason)">Ban User</button>
                }
                <button class="btn btn-secondary" (click)="resolveReport(r.id, 'Resolved')">Resolve</button>
                <button class="btn btn-ghost" (click)="resolveReport(r.id, 'Dismissed')">Dismiss</button>
              </div>
            </div>
          } @empty {
            <p class="muted">No reports found.</p>
          }
        </div>

        <div class="card">
          <h2>Platform Issues ({{ issues().length }})</h2>
          @for (i of issues(); track i.id) {
            <div class="mod-item">
              <div>
                <strong>{{ i.subject }}</strong> · <span class="badge">{{ i.status }}</span>
                <div class="muted">{{ i.description }}</div>
              </div>
              <div class="actions">
                <button class="btn btn-primary" (click)="resolveIssue(i.id)">Mark Resolved</button>
              </div>
            </div>
          } @empty {
            <p class="muted">No issues found.</p>
          }
        </div>
      </div>
    }

    @if (tab() === 'audit') {
      <div class="card">
        <h2>Admin Audit Logs</h2>
        @for (log of auditLogs(); track log.id) {
          <div class="mod-item">
            <div>
              <strong>{{ log.action }}</strong> on {{ log.targetType }} (<code>{{ log.targetId }}</code>)
              @if (log.reason) { <div class="muted">Reason: {{ log.reason }}</div> }
            </div>
            <span class="muted">{{ log.createdAt | date:'short' }}</span>
          </div>
        } @empty {
          <p class="muted">No audit entries yet.</p>
        }
      </div>
    }
  `,
  styles: [`
    .admin-header { display: flex; justify-content: space-between; align-items: center; flex-wrap: wrap; gap: 1rem; margin-bottom: 1.5rem; }
    .tabs { display: flex; gap: 0.5rem; flex-wrap: wrap; }
    .kpi-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); gap: 1rem; }
    .kpi { font-size: 1.5rem; font-weight: 800; color: var(--primary); margin: 0.35rem 0; }
    .bar-row { display: grid; grid-template-columns: 140px 1fr 40px; gap: 0.75rem; align-items: center; margin: 0.5rem 0; }
    .bar-track { height: 10px; background: var(--bg); border-radius: 999px; overflow: hidden; }
    .bar-fill { height: 100%; background: var(--primary); }
    .stack { display: flex; flex-direction: column; gap: 1rem; }
    .row-between { display: flex; justify-content: space-between; align-items: flex-start; gap: 1rem; }
    .doc-item { display: flex; justify-content: space-between; align-items: center; padding: 0.5rem 0; border-bottom: 1px solid var(--border); }
    .reject-row { display: flex; gap: 0.5rem; margin-top: 1rem; }
    .reject-row input { flex: 1; padding: 0.5rem; border: 1px solid var(--border); border-radius: 8px; }
    .two-col { display: grid; grid-template-columns: 1fr 1fr; gap: 1.25rem; }
    .mod-item { padding: 0.75rem 0; border-bottom: 1px solid var(--border); display: flex; justify-content: space-between; align-items: flex-start; gap: 0.75rem; flex-wrap: wrap; }
    .actions { display: flex; gap: 0.4rem; flex-wrap: wrap; }
    @media (max-width: 900px) { .two-col { grid-template-columns: 1fr; } }
  `]
})
export class AdminPortalComponent implements OnInit {
  private readonly adminService = inject(AdminService);

  readonly tab = signal<'overview' | 'charities' | 'moderation' | 'audit'>('overview');
  readonly dashboard = signal<AdminDashboard | null>(null);
  readonly pendingCharities = signal<PendingCharity[]>([]);
  readonly reports = signal<AdminReport[]>([]);
  readonly issues = signal<AdminIssue[]>([]);
  readonly auditLogs = signal<AuditLogItem[]>([]);
  readonly feedback = signal<string | null>(null);

  rejectReasons: Record<string, string> = {};

  ngOnInit(): void {
    this.adminService.getDashboard().subscribe((d) => this.dashboard.set(d));
    this.adminService.getPendingCharities().subscribe((list) => this.pendingCharities.set(list));
  }

  loadCharities(): void {
    this.tab.set('charities');
    this.adminService.getPendingCharities().subscribe((list) => this.pendingCharities.set(list));
  }

  loadModeration(): void {
    this.tab.set('moderation');
    this.adminService.getReports().subscribe((r) => this.reports.set(r));
    this.adminService.getIssues().subscribe((i) => this.issues.set(i));
  }

  loadAuditLogs(): void {
    this.tab.set('audit');
    this.adminService.getAuditLogs().subscribe((logs) => this.auditLogs.set(logs));
  }

  approveCharity(id: string): void {
    this.adminService.approveCharity(id).subscribe(() => {
      this.pendingCharities.update((list) => list.filter((c) => c.charityId !== id));
      this.feedback.set('Charity approved and notification event queued.');
    });
  }

  rejectCharity(id: string): void {
    const reason = this.rejectReasons[id]?.trim();
    if (!reason) return;
    this.adminService.rejectCharity(id, reason).subscribe(() => {
      this.pendingCharities.update((list) => list.filter((c) => c.charityId !== id));
      this.feedback.set('Charity rejected with reason.');
    });
  }

  resolveReport(id: string, status: 'Resolved' | 'Dismissed'): void {
    this.adminService.resolveReport(id, status, `${status} via Admin Portal`).subscribe((updated) => {
      this.reports.update((list) => list.map((r) => (r.id === updated.id ? updated : r)));
      this.feedback.set(`Report ${status.toLowerCase()}.`);
    });
  }

  resolveIssue(id: string): void {
    this.adminService.resolveIssue(id, 'Resolved', 'Resolved via Admin Portal').subscribe((updated) => {
      this.issues.update((list) => list.map((i) => (i.id === updated.id ? updated : i)));
      this.feedback.set('Issue marked resolved.');
    });
  }

  deletePost(postId: string, reason: string): void {
    this.adminService.deletePost(postId, reason).subscribe(() => {
      this.feedback.set('Post soft-deleted and moderation event queued.');
    });
  }

  banUser(userId: string, reason: string): void {
    this.adminService.banUser(userId, reason).subscribe(() => {
      this.feedback.set('User banned and moderation event queued.');
    });
  }
}
