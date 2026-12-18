import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { environment } from '../../../environments/environment';
import { jwtAuthInterceptor } from './jwt-auth.interceptor';

function createJwt(expOffsetSeconds: number): string {
  const header = btoa(JSON.stringify({ alg: 'HS256', typ: 'JWT' }));
  const payload = btoa(JSON.stringify({ sub: 'user-1', exp: Math.floor(Date.now() / 1000) + expOffsetSeconds }));
  return `${header}.${payload}.sig`;
}

describe('jwtAuthInterceptor', () => {
  let http: HttpClient;
  let httpMock: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
  });

  afterEach(() => {
    httpMock.verify();
    localStorage.clear();
  });

  function setup(): void {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([jwtAuthInterceptor])),
        provideHttpClientTesting()
      ]
    });
    http = TestBed.inject(HttpClient);
    httpMock = TestBed.inject(HttpTestingController);
  }

  it('attaches valid access token without refreshing', () => {
    const validToken = createJwt(600);
    localStorage.setItem('hawli_access_token', validToken);
    localStorage.setItem('hawli_refresh_token', 'refresh-1');
    localStorage.setItem('hawli_user', JSON.stringify({ id: 'user-1', email: 'a@b.c', fullName: 'A', role: 'User', userType: 'Individual', isVerifiedCharity: false }));
    setup();

    http.post(`${environment.apiBaseUrl}/donations/checkout`, { postId: 'p1' }).subscribe();

    const req = httpMock.expectOne(`${environment.apiBaseUrl}/donations/checkout`);
    expect(req.request.headers.get('Authorization')).toBe(`Bearer ${validToken}`);
    req.flush({});
  });

  it('proactively refreshes expired access token before sending request', () => {
    const expiredToken = createJwt(-60);
    const freshToken = createJwt(900);
    localStorage.setItem('hawli_access_token', expiredToken);
    localStorage.setItem('hawli_refresh_token', 'refresh-1');
    localStorage.setItem('hawli_user', JSON.stringify({ id: 'user-1', email: 'a@b.c', fullName: 'A', role: 'User', userType: 'Individual', isVerifiedCharity: false }));
    setup();

    http.post(`${environment.apiBaseUrl}/donations/checkout`, { postId: 'p1' }).subscribe();

    const refreshReq = httpMock.expectOne(`${environment.apiBaseUrl}/auth/refresh`);
    expect(refreshReq.request.method).toBe('POST');
    refreshReq.flush({
      accessToken: freshToken,
      refreshToken: 'refresh-2',
      expiresAt: new Date(Date.now() + 900_000).toISOString(),
      user: { id: 'user-1', email: 'a@b.c', fullName: 'A', role: 'User', userType: 'Individual', isVerifiedCharity: false }
    });

    const checkoutReq = httpMock.expectOne(`${environment.apiBaseUrl}/donations/checkout`);
    expect(checkoutReq.request.headers.get('Authorization')).toBe(`Bearer ${freshToken}`);
    checkoutReq.flush({});
  });
});
