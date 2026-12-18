import { HttpErrorResponse, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { Observable, catchError, finalize, map, shareReplay, switchMap, throwError } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthService } from '../services/auth.service';

let refreshInFlight$: Observable<string> | null = null;

function isTokenExpired(token: string, skewSeconds = 30): boolean {
  try {
    const parts = token.split('.');
    if (parts.length !== 3) return false;
    const base64 = parts[1].replace(/-/g, '+').replace(/_/g, '/');
    const padded = base64.padEnd(base64.length + ((4 - (base64.length % 4)) % 4), '=');
    const payload = JSON.parse(atob(padded)) as { exp?: number };
    if (typeof payload.exp !== 'number') return false;
    return payload.exp * 1000 <= Date.now() + skewSeconds * 1000;
  } catch {
    return false;
  }
}

function withBearer(req: HttpRequest<unknown>, token: string): HttpRequest<unknown> {
  return req.clone({
    setHeaders: {
      Authorization: `Bearer ${token}`
    }
  });
}

function refreshAccessToken(auth: AuthService): Observable<string> {
  if (!refreshInFlight$) {
    refreshInFlight$ = auth.refresh().pipe(
      map((res) => res.accessToken),
      finalize(() => {
        refreshInFlight$ = null;
      }),
      shareReplay(1)
    );
  }
  return refreshInFlight$;
}

export const jwtAuthInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const isApiRequest = req.url.startsWith(environment.apiBaseUrl);
  const isAuthEndpoint = req.url.includes('/auth/login') || req.url.includes('/auth/register') || req.url.includes('/auth/refresh');

  const token = auth.accessToken();
  if (isApiRequest && !isAuthEndpoint && token && isTokenExpired(token)) {
    if (auth.getRefreshToken()) {
      return refreshAccessToken(auth).pipe(
        switchMap((newToken) => next(withBearer(req, newToken))),
        catchError((refreshErr) => {
          auth.logout(true);
          return throwError(() => refreshErr);
        })
      );
    }
    auth.logout(false);
    return next(req);
  }

  const cloned = isApiRequest && !isAuthEndpoint && token ? withBearer(req, token) : req;

  return next(cloned).pipe(
    catchError((err: unknown) => {
      if (
        err instanceof HttpErrorResponse &&
        err.status === 401 &&
        isApiRequest &&
        !isAuthEndpoint &&
        auth.getRefreshToken()
      ) {
        return refreshAccessToken(auth).pipe(
          switchMap((newToken) => next(withBearer(req, newToken))),
          catchError((refreshErr) => {
            auth.logout(true);
            return throwError(() => refreshErr);
          })
        );
      }
      return throwError(() => err);
    })
  );
};
