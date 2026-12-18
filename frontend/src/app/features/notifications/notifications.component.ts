import { CommonModule } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { NotificationItem, NotificationService } from '../../core/services/notification.service';

@Component({
  selector: 'app-notifications',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div class="card notif-card">
      <div class="header-row">
        <div>
          <h1>Notifications</h1>
          <span class="badge badge-warn">{{ notifService.unreadCount() }} unread</span>
        </div>
        <label class="filter-check">
          <input type="checkbox" [checked]="unreadOnly()" (change)="toggleUnreadOnly()" />
          Unread only
        </label>
      </div>

      @for (n of items(); track n.id) {
        <div class="notif-row" [class.unread]="!n.isRead">
          <div>
            <div class="title-row">
              <strong>{{ n.title }}</strong>
              <span class="badge">{{ n.type }}</span>
            </div>
            <p class="muted" style="margin:0.25rem 0;">{{ n.body }}</p>
            <small class="muted">{{ n.createdAt | date:'medium' }}</small>
          </div>
          @if (!n.isRead) {
            <button class="btn btn-secondary" type="button" (click)="markRead(n)">Mark Read</button>
          }
        </div>
      } @empty {
        <p class="muted">You're all caught up!</p>
      }
    </div>
  `,
  styles: [`
    .notif-card { max-width: 780px; margin: 1.5rem auto; }
    .header-row { display: flex; justify-content: space-between; align-items: center; margin-bottom: 1.25rem; }
    .filter-check { display: flex; align-items: center; gap: 0.4rem; font-size: 0.9rem; cursor: pointer; }
    .notif-row { display: flex; justify-content: space-between; align-items: flex-start; gap: 1rem; padding: 1rem; border-bottom: 1px solid var(--border); }
    .notif-row.unread { background: #f0fdf4; border-radius: 8px; }
    .title-row { display: flex; gap: 0.5rem; align-items: center; }
  `]
})
export class NotificationsComponent implements OnInit {
  readonly notifService = inject(NotificationService);
  readonly items = signal<NotificationItem[]>([]);
  readonly unreadOnly = signal(false);

  ngOnInit(): void {
    this.load(true);
  }

  toggleUnreadOnly(): void {
    this.unreadOnly.update((v) => !v);
    this.load(false);
  }

  markRead(n: NotificationItem): void {
    this.notifService.markAsRead(n.id).subscribe((updated) => {
      this.items.update((list) => list.map((item) => (item.id === updated.id ? updated : item)));
    });
  }

  private load(markAllReadOnOpen: boolean): void {
    this.notifService.getNotifications(this.unreadOnly()).subscribe((res) => {
      this.items.set(res.items);

      if (markAllReadOnOpen && res.unreadCount > 0) {
        this.notifService.markAllAsRead().subscribe({
          next: () => {
            this.items.update((list) => list.map((item) => ({ ...item, isRead: true })));
          },
          error: () => {
            for (const unread of res.items.filter((i) => !i.isRead)) {
              this.markRead(unread);
            }
          }
        });
      }
    });
  }
}
