import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { environment } from '../../../environments/environment';
import { CampaignService } from './campaign.service';

describe('CampaignService', () => {
  let service: CampaignService;
  let httpMock: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()]
    });
    service = TestBed.inject(CampaignService);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('submitPost sends story and goal without category and handles 202 response', () => {
    let submissionId = '';
    service.submitPost({ story: 'Urgent medical aid', goalAmount: 1500, currency: 'USD' }).subscribe((res) => {
      submissionId = res.submissionId;
    });

    const req = httpMock.expectOne(`${environment.apiBaseUrl}/posts`);
    expect(req.request.method).toBe('POST');
    expect('category' in req.request.body).toBe(false);
    req.flush({ submissionId: 'sub-123', status: 'Queued' }, { status: 202, statusText: 'Accepted' });

    expect(submissionId).toBe('sub-123');
  });

  it('getFollowingFeed calls /api/posts/following', () => {
    service.getFollowingFeed(1, 10).subscribe();
    const req = httpMock.expectOne(`${environment.apiBaseUrl}/posts/following?page=1&pageSize=10`);
    expect(req.request.method).toBe('GET');
    req.flush({ items: [], totalCount: 0, page: 1, pageSize: 10 });
  });
});
