import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { Observable, tap } from 'rxjs';
import { environment } from '../../../environments/environment';

export interface NotificationItem {
  id: string;
  type: string;
  title: string;
  body: string;
  isRead: boolean;
  createdAt: string;
}

export interface NotificationsPage {
  items: NotificationItem[];
  unreadCount: number;
  totalCount: number;
}

@Injectable({ providedIn: 'root' })
export class NotificationService {
  private readonly http = inject(HttpClient);
  private readonly api = `${environment.apiBaseUrl}/notifications`;

  readonly unreadCount = signal(0);

  getNotifications(unreadOnly = false, page = 1, pageSize = 20): Observable<NotificationsPage> {
    const params = new HttpParams()
      .set('unreadOnly', unreadOnly)
      .set('page', page)
      .set('pageSize', pageSize);

    return this.http.get<NotificationsPage>(this.api, { params }).pipe(
      tap((res) => this.unreadCount.set(res.unreadCount))
    );
  }

  markAsRead(id: string): Observable<NotificationItem> {
    return this.http.patch<NotificationItem>(`${this.api}/${id}/read`, {}).pipe(
      tap(() => this.unreadCount.update((c) => Math.max(0, c - 1)))
    );
  }

  markAllAsRead(): Observable<{ markedCount: number }> {
    return this.http.patch<{ markedCount: number }>(`${this.api}/read-all`, {}).pipe(
      tap(() => this.unreadCount.set(0))
    );
  }

  refreshUnreadCount(): void {
    this.getNotifications(true, 1, 1).subscribe({
      error: () => {}
    });
  }

  resetUnreadCount(): void {
    this.unreadCount.set(0);
  }
}
