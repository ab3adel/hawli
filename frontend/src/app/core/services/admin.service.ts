import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';

export interface AdminDashboard {
  users: {
    totalIndividuals: number;
    verifiedCharities: number;
    pendingCharities: number;
    rejectedCharities: number;
    bannedUsers: number;
  };
  posts: {
    totalPosts: number;
    activePosts: number;
    completedPosts: number;
    closedPosts: number;
    deletedPosts: number;
    byCategory: { category: string; count: number }[];
  };
  donations: {
    totalSucceededCount: number;
    totalSucceededAmount: number;
    registeredDonorCount: number;
    registeredDonorAmount: number;
    guestDonorCount: number;
    guestDonorAmount: number;
    dailyVolume: { date: string; count: number; amount: number }[];
  };
  moderation: {
    openReports: number;
    resolvedReports: number;
    openIssues: number;
    resolvedIssues: number;
  };
}

export interface PendingCharity {
  charityId: string;
  email: string;
  organizationName: string;
  charityStatus: string;
  createdAt: string;
  documents: {
    id: string;
    documentType: string;
    status: string;
    viewUrl: string;
    createdAt: string;
  }[];
}

export interface AdminReport {
  id: string;
  reporterId: string;
  targetType: 'Post' | 'Comment' | 'User';
  targetId: string;
  reason: string;
  details?: string;
  status: string;
  resolvedByAdminId?: string;
  createdAt: string;
}

export interface AdminIssue {
  id: string;
  reporterId: string;
  subject: string;
  description: string;
  status: string;
  adminNotes?: string;
  createdAt: string;
}

export interface AuditLogItem {
  id: string;
  adminId: string;
  action: string;
  targetType: string;
  targetId: string;
  reason?: string;
  createdAt: string;
}

@Injectable({ providedIn: 'root' })
export class AdminService {
  private readonly http = inject(HttpClient);
  private readonly api = `${environment.apiBaseUrl}/admin`;

  getDashboard(days = 30): Observable<AdminDashboard> {
    return this.http.get<AdminDashboard>(`${this.api}/dashboard`, { params: new HttpParams().set('days', days) });
  }

  getPendingCharities(): Observable<PendingCharity[]> {
    return this.http.get<PendingCharity[]>(`${this.api}/charities/pending`);
  }

  approveCharity(id: string): Observable<unknown> {
    return this.http.post(`${this.api}/charities/${id}/approve`, {});
  }

  rejectCharity(id: string, reason: string): Observable<unknown> {
    return this.http.post(`${this.api}/charities/${id}/reject`, { reason });
  }

  getReports(status?: string): Observable<AdminReport[]> {
    let params = new HttpParams();
    if (status) params = params.set('status', status);
    return this.http.get<AdminReport[]>(`${this.api}/reports`, { params });
  }

  resolveReport(id: string, status: 'InReview' | 'Resolved' | 'Dismissed', resolutionNotes?: string): Observable<AdminReport> {
    return this.http.post<AdminReport>(`${this.api}/reports/${id}/resolve`, { status, resolutionNotes });
  }

  getIssues(status?: string): Observable<AdminIssue[]> {
    let params = new HttpParams();
    if (status) params = params.set('status', status);
    return this.http.get<AdminIssue[]>(`${this.api}/issues`, { params });
  }

  resolveIssue(id: string, status: 'InReview' | 'Resolved', adminNotes?: string): Observable<AdminIssue> {
    return this.http.post<AdminIssue>(`${this.api}/issues/${id}/resolve`, { status, adminNotes });
  }

  deletePost(id: string, reason: string): Observable<void> {
    return this.http.delete<void>(`${this.api}/posts/${id}`, { body: { reason } });
  }

  deleteComment(id: string, reason: string): Observable<void> {
    return this.http.delete<void>(`${this.api}/comments/${id}`, { body: { reason } });
  }

  banUser(id: string, reason: string): Observable<unknown> {
    return this.http.post(`${this.api}/users/${id}/ban`, { reason });
  }

  unbanUser(id: string, reason?: string): Observable<unknown> {
    return this.http.post(`${this.api}/users/${id}/unban`, { reason: reason || 'Unbanned by admin' });
  }

  getAuditLogs(take = 50): Observable<AuditLogItem[]> {
    return this.http.get<AuditLogItem[]>(`${this.api}/audit-logs`, { params: new HttpParams().set('take', take) });
  }
}
