import { CanActivateFn } from '@angular/router';
import { inject } from '@angular/core';
import { KeycloakService } from 'keycloak-angular';

/**
 * Route guard that protects pages requiring authentication.
 *
 * How it works:
 *   1. Checks if the user is logged in via Keycloak
 *   2. If NOT logged in → redirects to Keycloak's login page
 *   3. If logged in → allows navigation to the protected route
 *
 * Usage in routes:
 *   { path: 'dashboard', component: DashboardComponent, canActivate: [authGuard] }
 */
export const authGuard: CanActivateFn = (): boolean => {
  const keycloakService = inject(KeycloakService);

  if (!keycloakService.isLoggedIn()) {
    // Redirect to Keycloak login page
    // After successful login, Keycloak redirects back to this route
    keycloakService.login();
    return false;
  }

  return true;
};