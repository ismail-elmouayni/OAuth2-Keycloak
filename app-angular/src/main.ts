import { bootstrapApplication } from '@angular/platform-browser';
import { provideRouter } from '@angular/router';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { KeycloakService } from 'keycloak-angular';

import { AppComponent } from './app/app.component';
import { routes } from './app/app.routes';
import { environment } from './environments/environment';
import { authInterceptor } from './app/interceptors/auth.interceptor';

/**
 * Keycloak must be initialized BEFORE Angular bootstraps.
 * This ensures the authentication state is known before any route loads.
 *
 * initOptions.onLoad = 'check-sso'  → Silently checks if the user is already logged in
 * initOptions.silentCheckSso = true → Does the check without a visible page reload
 * initOptions.checkLoginIframe = false → More reliable in modern browsers
 */

const keycloakService = new KeycloakService();

keycloakService
  .init({
    url: environment.keycloak.url,
    realm: environment.keycloak.realm,
    clientId: environment.keycloak.clientId,
    initOptions: {
      onLoad: 'check-sso',
      // @ts-ignore
      silentCheckSsoRedirectUri: typeof window !== 'undefined' ? window.location.origin + '/assets/silent-check-sso.html' : undefined,
      checkLoginIframe: false
    }
  })
  .then((authenticated) => {
    if (!authenticated) {
      console.log('User is not authenticated. Protected routes will trigger login.');
    } else {
      console.log('User is already authenticated.');
    }

    // Bootstrap Angular with Keycloak service available globally
    bootstrapApplication(AppComponent, {
      providers: [
        { provide: KeycloakService, useValue: keycloakService },
        provideRouter(routes),
        provideHttpClient(
          withInterceptors([authInterceptor])
        )
      ]
    }).catch((err) => console.error(err));
  })
  .catch((err) => {
    console.error('Keycloak initialization failed:', err);
  });