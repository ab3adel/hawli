import { HttpClient, HttpHeaders } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  ApprovedCharity,
  CharityDocument,
  DocumentUploadUrlResponse,
  MyProfile,
  PayoutOnboardingResponse,
  PublicProfile,
  SocialLink,
  UpdateProfileRequest
} from '../models/auth.models';

@Injectable({ providedIn: 'root' })
export class ProfileService {
  private readonly http = inject(HttpClient);
  private readonly api = environment.apiBaseUrl;

  getMyProfile(): Observable<MyProfile> {
    return this.http.get<MyProfile>(`${this.api}/users/me`);
  }

  getPublicProfile(userId: string): Observable<PublicProfile> {
    return this.http.get<PublicProfile>(`${this.api}/users/${userId}`);
  }

  updateMyProfile(payload: UpdateProfileRequest): Observable<MyProfile> {
    return this.http.put<MyProfile>(`${this.api}/users/me`, payload);
  }

  updateSocialLinks(socialLinks: SocialLink[]): Observable<SocialLink[]> {
    return this.http.put<SocialLink[]>(`${this.api}/users/me/socials`, { socialLinks });
  }

  initiatePayoutOnboarding(): Observable<PayoutOnboardingResponse> {
    return this.http.post<PayoutOnboardingResponse>(`${this.api}/users/me/payout-onboarding`, {});
  }

  getMyDocuments(): Observable<CharityDocument[]> {
    return this.http.get<CharityDocument[]>(`${this.api}/charities/me/documents`);
  }

  createDocumentUploadUrl(fileName: string, contentType: string): Observable<DocumentUploadUrlResponse> {
    return this.http.post<DocumentUploadUrlResponse>(`${this.api}/charities/me/documents/upload-url`, {
      fileName,
      contentType
    });
  }

  uploadToPresignedUrl(uploadUrl: string, file: File): Observable<unknown> {
    const headers = new HttpHeaders({ 'Content-Type': file.type });
    return this.http.put(uploadUrl, file, { headers });
  }

  submitDocument(documentType: CharityDocument['documentType'], storageKey: string): Observable<CharityDocument> {
    return this.http.post<CharityDocument>(`${this.api}/charities/me/documents`, {
      documentType,
      storageKey
    });
  }

  getFollowedCharities(): Observable<ApprovedCharity[]> {
    return this.http.get<ApprovedCharity[]>(`${this.api}/charities/following`);
  }

  followCharity(charityId: string): Observable<{ followed: boolean }> {
    return this.http.post<{ followed: boolean }>(`${this.api}/charities/${charityId}/follow`, {});
  }

  unfollowCharity(charityId: string): Observable<{ followed: boolean }> {
    return this.http.delete<{ followed: boolean }>(`${this.api}/charities/${charityId}/follow`);
  }
}
