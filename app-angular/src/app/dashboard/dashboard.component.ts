import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { KeycloakService } from 'keycloak-angular';
import { ApiService, BackendUserProfile } from '../services/api.service';

@Component({
  selector: 'app-dashboard',
  standalone: true,
  imports: [CommonModule],
  templateUrl: './dashboard.component.html',
  styleUrls: ['./dashboard.component.css']
})

export class DashboardComponent implements OnInit {
  // Data extracted from Keycloak's ID token (client-side, no API call needed)
  userName = '';
  userEmail = '';
  realmRoles: string[] = [];
  userGroups: string[] = [];

  // Data from the ASP.NET Core backend API
  backendProfile: BackendUserProfile | null = null;
  apiError: string | null = null;
  isLoadingApi = false;

  constructor(
    private keycloakService: KeycloakService,
    private apiService: ApiService
  ) {}

  ngOnInit(): void {
    this.loadUserDataFromToken();
  }

  /**
   * Extracts user information directly from the Keycloak ID token.
   * The ID token contains claims like name, email, roles, and groups.
   * This data is available immediately — no backend call required.
   */
  private loadUserDataFromToken(): void {
    const keycloak = this.keycloakService.getKeycloakInstance();
    const idTokenParsed = keycloak.idTokenParsed;

    if (idTokenParsed) {
      this.userName  = (idTokenParsed as any)['name']  || 'Unknown User';
      this.userEmail = (idTokenParsed as any)['email'] || 'No email configured';

      // Realm roles are nested under realm_access.roles
      this.realmRoles = (idTokenParsed as any)['realm_access']?.roles || [];

      // Groups require a custom mapper in Keycloak (configured in Step 8.3)
      this.userGroups = (idTokenParsed as any)['groups'] || [];
    }
  }

  /**
   * Calls the backend API to demonstrate that the Bearer token
   * is correctly transferred through Nginx → OAuth2-Proxy → ASP.NET Core.
   */
  callBackendApi(): void {
    this.isLoadingApi = true;
    this.apiError = null;
    this.backendProfile = null;

    this.apiService.getUserProfile().subscribe({
      next: (profile) => {
        this.backendProfile = profile;
        this.isLoadingApi = false;
      },
      error: (err) => {
        this.apiError = `API Error ${err.status}: ${err.statusText}`;
        this.isLoadingApi = false;
      }
    });
  }

  /**
   * Calls an admin-only endpoint.
   * Demonstrates role-based access control on the backend.
   */
  callAdminEndpoint(): void {
    this.apiService.getAdminData().subscribe({
      next: (data) => {
        alert(`Admin Access Granted!\n\n${data.message}`);
      },
      error: (err) => {
        if (err.status === 403) {
          alert('Access Denied\n\nYou do not have the "admin" role required for this endpoint.');
        } else {
          alert(`Error ${err.status}: ${err.statusText}`);
        }
      }
    });
  }

  /** Logs out by redirecting to Keycloak's logout endpoint */
  logout(): void {
    this.keycloakService.logout();
  }

  /** Returns the full decoded ID token as a formatted string (for debugging) */
  get rawTokenClaims(): string {
    const keycloak = this.keycloakService.getKeycloakInstance();
    return JSON.stringify(keycloak.idTokenParsed, null, 2);
  }
}