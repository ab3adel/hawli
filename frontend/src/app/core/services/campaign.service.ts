import { HttpClient, HttpEvent, HttpHeaders, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  CampaignComment,
  MediaUploadUrlResponse,
  PagedPostsResponse,
  PostSummary,
  PublicDonation,
  SubmitPostRequest,
  SubmitPostResponse
} from '../models/campaign.models';

@Injectable({ providedIn: 'root' })
export class CampaignService {
  private readonly http = inject(HttpClient);
  private readonly api = environment.apiBaseUrl;

  getFeed(q?: string, sort: 'recent' | 'urgent' = 'recent', page = 1, pageSize = 12): Observable<PagedPostsResponse> {
    let params = new HttpParams().set('sort', sort).set('page', page).set('pageSize', pageSize);
    if (q?.trim()) {
      params = params.set('q', q.trim());
    }
    return this.http.get<PagedPostsResponse>(`${this.api}/posts`, { params });
  }

  getFollowingFeed(page = 1, pageSize = 12): Observable<PagedPostsResponse> {
    const params = new HttpParams().set('page', page).set('pageSize', pageSize);
    return this.http.get<PagedPostsResponse>(`${this.api}/posts/following`, { params });
  }

  getPostById(id: string): Observable<PostSummary> {
    return this.http.get<PostSummary>(`${this.api}/posts/${id}`);
  }

  getMediaUploadUrl(fileName: string, contentType: string, sizeBytes: number): Observable<MediaUploadUrlResponse> {
    return this.http.post<MediaUploadUrlResponse>(`${this.api}/posts/media/upload-url`, {
      fileName,
      contentType,
      sizeBytes
    });
  }

  uploadMediaToPresignedUrl(uploadUrl: string, file: File): Observable<HttpEvent<unknown>> {
    const headers = new HttpHeaders({ 'Content-Type': file.type });
    return this.http.put(uploadUrl, file, {
      headers,
      reportProgress: true,
      observe: 'events'
    });
  }

  submitPost(payload: SubmitPostRequest): Observable<SubmitPostResponse> {
    return this.http.post<SubmitPostResponse>(`${this.api}/posts`, payload);
  }

  getComments(postId: string): Observable<CampaignComment[]> {
    return this.http.get<CampaignComment[]>(`${this.api}/posts/${postId}/comments`);
  }

  addComment(postId: string, content: string): Observable<CampaignComment> {
    return this.http.post<CampaignComment>(`${this.api}/posts/${postId}/comments`, { content });
  }

  deleteComment(commentId: string): Observable<void> {
    return this.http.delete<void>(`${this.api}/comments/${commentId}`);
  }

  sharePost(postId: string, channel = 'Link'): Observable<{ postId: string; shareCount: number }> {
    return this.http.post<{ postId: string; shareCount: number }>(`${this.api}/posts/${postId}/share`, { channel });
  }

  getPublicDonations(postId: string): Observable<PublicDonation[]> {
    return this.http.get<PublicDonation[]>(`${this.api}/posts/${postId}/donations`);
  }

  reportTarget(targetType: 'Post' | 'Comment' | 'User', targetId: string, reason: string, details?: string): Observable<unknown> {
    return this.http.post(`${this.api}/reports`, { targetType, targetId, reason, details });
  }
}
