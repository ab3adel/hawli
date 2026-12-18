import { provideHttpClient } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router, UrlTree } from '@angular/router';
import { describe, expect, it, beforeEach } from 'vitest';
import { AuthService } from '../services/auth.service';
import { adminGuard, authGuard } from './auth.guard';

describe('Auth & Admin Route Guards', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideRouter([])]
    });
  });

  it('authGuard redirects unauthenticated user to /auth/login', () => {
    const result = TestBed.runInInjectionContext(() =>
      authGuard({} as never, { url: '/profile' } as never)
    );
    expect(result instanceof UrlTree).toBe(true);
    const router = TestBed.inject(Router);
    expect(router.serializeUrl(result as UrlTree)).toContain('/auth/login');
  });

  it('adminGuard blocks non-admin authenticated users', () => {
    localStorage.setItem('hawli_access_token', 'token-123');
    localStorage.setItem('hawli_user', JSON.stringify({
      id: '1',
      email: 'u@test.com',
      fullName: 'User',
      role: 'User',
      userType: 'Individual',
      charityStatus: null,
      status: 'Active'
    }));

    const auth = TestBed.inject(AuthService);
    expect(auth.isAuthenticated()).toBe(true);
    expect(auth.isAdmin()).toBe(false);

    const result = TestBed.runInInjectionContext(() =>
      adminGuard({} as never, { url: '/admin' } as never)
    );
    expect(result instanceof UrlTree).toBe(true);
    const router = TestBed.inject(Router);
    expect(router.serializeUrl(result as UrlTree)).toBe('/explore');
  });

  it('adminGuard allows Admin role', () => {
    localStorage.setItem('hawli_access_token', 'token-admin');
    localStorage.setItem('hawli_user', JSON.stringify({
      id: '2',
      email: 'admin@test.com',
      fullName: 'Admin',
      role: 'Admin',
      userType: 'Individual',
      charityStatus: null,
      status: 'Active'
    }));

    const result = TestBed.runInInjectionContext(() =>
      adminGuard({} as never, { url: '/admin' } as never)
    );
    expect(result).toBe(true);
  });
});
