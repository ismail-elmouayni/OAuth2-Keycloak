import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { KeycloakService } from 'keycloak-angular';
import { from, switchMap } from 'rxjs';

/**
 * HTTP Interceptor that automatically adds the Bearer token
 * to every outgoing API request.
 *
 * Flow:
 *   1. Intercepts HTTP requests going to /api/*
 *   2. Refreshes the token if it expires within 30 seconds
 *   3. Clones the request with the Authorization header attached
 *   4. Sends the modified request
 *
 * This means your API service code doesn't need to manually
 * handle tokens — it's done transparently here.
 */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const keycloakService = inject(KeycloakService);

  // Only add the token for API requests
  if (req.url.startsWith('/api') || req.url.includes('localhost:5000')) {

    // updateToken(30) refreshes the token if it will expire within 30 seconds.
    // This prevents sending an expired token to the backend.
    // Note: getToken() returns a Promise, so we chain it with switchMap.
    return from(keycloakService.updateToken(30)).pipe(
      switchMap(() => from(keycloakService.getToken())),
      switchMap((token) => {
        const authReq = req.clone({
          setHeaders: {
            'Authorization': `Bearer ${token}`
          }
        });
        return next(authReq);
      })
    );
  }

  // Non-API requests pass through without modification
  return next(req);
};