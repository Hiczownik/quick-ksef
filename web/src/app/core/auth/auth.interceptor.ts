import {
  HttpErrorResponse,
  HttpInterceptorFn,
  HttpRequest,
  HttpStatusCode,
} from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, from, switchMap, throwError } from 'rxjs';
import { AuthService, SKIP_AUTH } from './auth.service';

const API_PREFIX = '/api/';

function withToken<TBody>(request: HttpRequest<TBody>, token: string | null): HttpRequest<TBody> {
  return token ? request.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : request;
}

const isUnauthorized = (error: unknown): error is HttpErrorResponse =>
  error instanceof HttpErrorResponse && error.status === HttpStatusCode.Unauthorized;

/**
 * Adds the access token to API requests. When the API answers 401 (the 15-minute token expired),
 * refreshes the token once and repeats the request, so the user doesn't notice. If the refresh fails
 * too, the session is over and the user goes to the login page.
 *
 * Only our own API gets the token: sending it to any other host would leak it.
 */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  if (!request.url.startsWith(API_PREFIX) || request.context.get(SKIP_AUTH)) {
    return next(request);
  }

  const auth = inject(AuthService);
  const router = inject(Router);

  return next(withToken(request, auth.accessToken())).pipe(
    catchError((error: unknown) => {
      if (!isUnauthorized(error)) {
        return throwError(() => error);
      }

      return from(auth.refresh()).pipe(
        switchMap((refreshed) => {
          if (!refreshed) {
            void router.navigate(['/login'], { queryParams: { returnUrl: router.url } });
            return throwError(() => error);
          }
          return next(withToken(request, auth.accessToken()));
        }),
      );
    }),
  );
};
