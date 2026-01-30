# Full-Stack Authentication Tutorial

## Angular 19 + OAuth2-Proxy + Keycloak 26 + ASP.NET Core 9

---

## Table of Contents

1. [Introduction](#1-introduction)
2. [Architecture Overview](#2-architecture-overview)
3. [Prerequisites](#3-prerequisites)
4. [Project Structure](#4-project-structure)
5. [Step 1 — Create the Angular Project](#5-step-1--create-the-angular-project)
6. [Step 2 — Keycloak: Identity Provider](#6-step-2--keycloak-identity-provider)
   - [Realm Configuration (JSON Import)](#61-realm-configuration-json-import)
   - [Custom Login Theme](#62-custom-login-theme)
   - [Groups and Organizations](#63-groups-and-organizations)
7. [Step 3 — Angular Application Code](#7-step-3--angular-application-code)
   - [Environment Configuration](#71-environment-configuration)
   - [Keycloak Initialization (main.ts)](#72-keycloak-initialization-maints)
   - [Authentication Guard](#73-authentication-guard)
   - [HTTP Interceptor (Auto-attach Bearer Token)](#74-http-interceptor-auto-attach-bearer-token)
   - [API Service](#75-api-service)
   - [Dashboard Component](#76-dashboard-component)
8. [Step 4 — ASP.NET Core Backend API](#8-step-4--aspnet-core-backend-api)
   - [Project Setup](#81-project-setup)
   - [JWT Authentication Configuration](#82-jwt-authentication-configuration)
   - [User Controller (Protected Endpoints)](#83-user-controller-protected-endpoints)
   - [Dockerfile](#84-dockerfile)
9. [Step 5 — OAuth2-Proxy Configuration](#9-step-5--oauth2-proxy-configuration)
10. [Step 6 — Nginx Reverse Proxy](#10-step-6--nginx-reverse-proxy)
11. [Step 7 — Docker Compose (Orchestration)](#11-step-7--docker-compose-orchestration)
12. [Step 8 — Build, Configure and Run](#12-step-8--build-configure-and-run)
    - [Build Angular for Production](#121-build-angular-for-production)
    - [Start All Services](#122-start-all-services)
    - [Configure Keycloak (Groups Mapper + Organization)](#123-configure-keycloak-groups-mapper--organization)
    - [Test the Complete Flow](#124-test-the-complete-flow)
13. [Troubleshooting Guide](#13-troubleshooting-guide)
    - [Configuration Updates & Fixes (Angular 19 / Keycloak 26)](#131-configuration-updates--fixes-angular-19--keycloak-26)
14. [Production Considerations](#14-production-considerations)

---

## 1. Introduction

This tutorial walks you through building a complete authentication and authorization system from scratch. You will connect five technologies together so that users can securely log in, and both the frontend and backend can trust and verify their identity.

**What you will build:**

| Component | Role |
|---|---|
| **Keycloak 26** | Identity Provider — stores users, issues tokens, manages roles, groups, and organizations |
| **Angular 19** | Frontend SPA — redirects users to Keycloak for login, then displays their profile |
| **OAuth2-Proxy** | Token Validator — sits between Nginx and the backend, validates every API request's Bearer token |
| **Nginx** | Reverse Proxy — single entry point for all HTTP traffic, routes requests to the right service |
| **ASP.NET Core 9** | Backend API — protected endpoints that read user info from the validated JWT token |

**What you will achieve by the end:**

- A branded login page hosted by Keycloak (fully custom HTML/CSS)
- After login, a dashboard showing the user's **name**, **email**, **roles**, and **groups**
- Users assigned to a **Keycloak Organization** and a **Group**
- An ASP.NET Core API that receives and validates the Bearer token forwarded through OAuth2-Proxy
- Everything running locally with a single `docker compose up` command

> **⚠️ Important:** If you're using Angular 19 and Keycloak 26, please review [Section 13.1: Configuration Updates & Fixes](#131-configuration-updates--fixes-angular-19--keycloak-26) after completing the tutorial. This section documents critical configuration changes needed for the latest versions.

---

## 2. Architecture Overview

**Before diving into implementation:** Understanding how all components work together is crucial. This section explains the complete authentication flow and data flow through the system.

### System Diagram

```
┌────────────────────────────────────────────────────────────────────┐
│                          Browser                                   │
│           (User visits http://localhost)                            │
└─────────────────────────┬──────────────────────────────────────────┘
                          │  HTTP Request
                          ▼
┌────────────────────────────────────────────────────────────────────┐
│                      Nginx (Port 80)                               │
│                      Reverse Proxy                                 │
│                                                                    │
│  ┌──────────────────┐      ┌─────────────────────────────────┐    │
│  │  GET /           │      │  GET /api/*                      │    │
│  │  Serve Angular   │      │  Forward directly to backend     │    │
│  │  static files    │      │  (Backend validates JWT token)   │    │
│  └──────────────────┘      └─────────────────────────────────┘    │
└────────┬────────────────────────────┬───────────────────────────────┘
         │                            │
         ▼                            ▼
┌─────────────────┐     ┌──────────────────────┐
│  Angular SPA    │     │   OAuth2-Proxy       │
│                 │     │   (Port 4180)        │
│  - OIDC login   │     │                      │
│  - Display info │     │   Validates Bearer   │
│  - API calls    │     │   token against      │
│  with Bearer    │     │   Keycloak JWKS      │
└────────┬────────┘     └──────────┬───────────┘
         │                         │ Token valid
         │ OIDC Flow               ▼
         │              ┌──────────────────────┐
         │              │  ASP.NET Core API    │
         │              │  (Port 5000)         │
         │              │                      │
         │              │  - JWT validation    │
         │              │  - Extracts claims   │
         │              │  - Returns user data │
         │              └──────────────────────┘
         ▼
┌─────────────────────┐
│  Keycloak (8080)    │
│  Identity Provider  │
│                     │
│  - Custom login UI  │
│  - Users & Roles    │
│  - Groups           │
│  - Organizations    │
│  - Issues JWT tokens│
└─────────────────────┘
```

### Complete Authentication Flow (Step by Step)

This is the complete flow from first visit to successful API call. Understanding this is key to debugging issues.

#### Phase 1: Initial Visit & SSO Check

**1. User visits `http://localhost`**
```
Browser → Nginx (port 80)
- Nginx serves index.html + JS bundles from /usr/share/nginx/html
- Browser loads Angular application
```

**2. Angular's `main.ts` executes BEFORE any components load**
```typescript
keycloakService.init({
  config: { url: 'http://localhost:8080', realm: 'tutorial-realm', ... },
  initOptions: { onLoad: 'check-sso', checkLoginIframe: false }
})
```

**What `check-sso` does:**
- Angular makes a silent CORS request to Keycloak: `GET http://localhost:8080/realms/tutorial-realm/protocol/openid-connect/auth?...`
- Keycloak checks if a session cookie exists (`KC_RESTART`, `AUTH_SESSION_ID`)
- **If session exists:** Keycloak issues tokens immediately, redirects back with tokens in URL fragment
- **If no session:** Returns "not authenticated" without redirecting — app loads normally

**3. User navigates to `/dashboard`**
```typescript
// In app.routes.ts
{ path: 'dashboard', component: DashboardComponent, canActivate: [authGuard] }
```

- Angular calls `authGuard()` before rendering the component
- `authGuard()` checks `keycloakService.isLoggedIn()`
- **If false:** Calls `keycloakService.login()` → redirects to Keycloak

#### Phase 2: Login Process

**4. User redirected to Keycloak's login page**
```
Browser → http://localhost:8080/realms/tutorial-realm/protocol/openid-connect/auth?
  client_id=angular-app&
  redirect_uri=http://localhost/dashboard&
  response_type=code&
  scope=openid profile email
```

- Keycloak shows custom login theme (my-custom-theme)
- User enters credentials: `testuser` / `Password123!`

**5. Keycloak validates credentials**
```
Keycloak checks:
1. Does user 'testuser' exist? ✓
2. Is password correct? ✓
3. Is user enabled? ✓
4. Does user belong to any groups? ✓ (Developers)
5. What roles does user have? ✓ (developer, viewer)
```

**6. Keycloak issues tokens**

Keycloak generates three tokens:
- **Access Token** (JWT, ~2KB) — Used for API calls, contains roles/groups, expires in 5 minutes
- **ID Token** (JWT, ~1KB) — Contains user profile info (name, email), used by frontend
- **Refresh Token** (opaque string) — Used to get new access tokens without re-login, expires in 30 minutes

**7. Redirect back to Angular**
```
Browser redirected to:
http://localhost/dashboard#
  state=abc123&
  session_state=xyz789&
  code=eyJhbGc...

Angular's Keycloak adapter:
1. Extracts authorization code from URL fragment
2. Exchanges code for tokens via POST to Keycloak's token endpoint
3. Stores tokens in memory (NOT localStorage — security best practice)
4. Removes code from URL (clean URL: http://localhost/dashboard)
5. Marks user as authenticated
```

#### Phase 3: API Call with Token Validation

**8. User clicks button to fetch backend data**
```typescript
// In dashboard.component.ts
this.apiService.getUserProfile().subscribe(...)

// apiService makes the call
this.http.get<BackendUserProfile>('/api/user/profile')
```

**9. HTTP Interceptor automatically adds token**
```typescript
// authInterceptor runs BEFORE the request is sent
keycloakService.updateToken(30)  // Refresh if expiring within 30 seconds
  .then(() => {
    const token = keycloakService.getToken()  // Get current access token
    // Clone request and add Authorization header
    req.clone({ setHeaders: { 'Authorization': `Bearer ${token}` } })
  })
```

**10. Request reaches Nginx**
```nginx
# Nginx receives:
GET /api/user/profile HTTP/1.1
Host: localhost
Authorization: Bearer eyJhbGciOiJSUzI1NiIsInR5cCIgOi...

# Nginx config triggers:
location /api/ {
    auth_request /_oauth2_auth;  # ← Security checkpoint
    ...
}
```

**11. Nginx makes internal sub-request to OAuth2-Proxy**
```nginx
# Internal request (not visible to client):
GET /_oauth2_auth HTTP/1.1
Authorization: Bearer eyJhbGciOiJSUzI1NiIsInR5cCIgOi...

# Routes to:
http://oauth2-proxy:4180/oauth2/auth
```

**12. OAuth2-Proxy validates the token**
```
OAuth2-Proxy performs these checks:

1. Extract token from Authorization header
2. Check token format (must be valid JWT)
3. Fetch Keycloak's public keys:
   GET http://keycloak:8080/realms/tutorial-realm/protocol/openid-connect/certs
4. Verify token signature using RSA256 + public key
5. Check token expiration (exp claim)
6. Verify issuer matches: http://localhost:8080/realms/tutorial-realm
7. Verify audience (aud claim) includes our client

Result: ✓ Token valid → Return HTTP 200 to Nginx
```

**13. Nginx forwards request to backend**
```nginx
# OAuth2-Proxy returned 200, so continue with proxy_pass:
proxy_pass http://dotnet-backend:5000;
proxy_set_header Authorization $http_authorization;  # Forward original token
proxy_set_header Host $host;
proxy_set_header X-Real-IP $remote_addr;
```

**14. ASP.NET Core validates token again (defense-in-depth)**
```csharp
// Program.cs configured JWT validation:
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options => {
        options.Authority = "http://keycloak:8080/realms/tutorial-realm";
        // ASP.NET fetches JWKS and validates signature independently
    });

// UserController.cs has [Authorize] attribute:
[HttpGet("profile")]
[Authorize]  // ← Triggers JWT validation
public IActionResult GetProfile()
{
    var name = User.FindFirst(ClaimTypes.Name)?.Value;
    var email = User.FindFirst(ClaimTypes.Email)?.Value;
    var roles = User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();
    // ...
}
```

**15. Backend returns response**
```json
HTTP/1.1 200 OK
Content-Type: application/json

{
  "name": "John Doe",
  "email": "testuser@tutorial.com",
  "roles": ["developer", "viewer"],
  "groups": ["Developers"],
  "claims": [...]
}
```

**16. Response travels back through the stack**
```
ASP.NET Core → Nginx → Angular HTTP Client → Dashboard Component → UI Update
```

**17. Angular displays the data**
```typescript
this.apiService.getUserProfile().subscribe(profile => {
  this.backendProfile = profile;  // Component displays: "Backend says your name is: John Doe"
});
```

### Token Lifecycle & Refresh

**What happens when the access token expires?**

Access tokens typically expire in 5-15 minutes. Here's how automatic refresh works:

```typescript
// In authInterceptor, BEFORE every API call:
keycloakService.updateToken(30)  // "Refresh if expiring within 30 seconds"

// Keycloak library checks:
if (tokenExpiresIn < 30 seconds) {
  // Make background request to Keycloak:
  POST http://localhost:8080/realms/tutorial-realm/protocol/openid-connect/token
  Body: grant_type=refresh_token&refresh_token=xxx

  // Keycloak validates refresh token and issues new tokens
  // New access token replaces the old one in memory
}

// Then the API call proceeds with the fresh token
```

**Important:** The user NEVER sees this happening — it's completely transparent. The only time they need to log in again is if the refresh token expires (typically 30 minutes of inactivity).

---

## 3. Prerequisites

Install the following tools before starting. Each link points to the official download page.

| Tool | Minimum Version | Why It's Needed |
|---|---|---|
| [Docker Desktop](https://docs.docker.com/get-docker/) | Latest | Runs Keycloak, Nginx, OAuth2-Proxy, and the backend |
| [Node.js](https://nodejs.org/) | 22+ | Runs Angular CLI and builds the frontend |
| [.NET SDK](https://dotnet.microsoft.com/download/dotnet/9.0) | 9.0 | Builds the ASP.NET Core backend |
| Terminal | — | PowerShell (Windows), bash (Mac/Linux) |

**Verify your installations:**

```bash
docker --version      # Docker version 27.x.x or similar
node --version        # v22.x.x or higher
npm --version         # 10.x.x or higher
dotnet --version      # 9.0.x
```

---

## 4. Project Structure

Here is the complete file structure you will create. Each file's purpose is explained in the relevant step.

```
tutorial-auth/
├── angular-app/                        # Angular 19 Frontend
│   ├── src/
│   │   ├── app/
│   │   │   ├── app.component.ts        # Root component (minimal shell)
│   │   │   ├── app.routes.ts           # Route definitions
│   │   │   ├── dashboard/
│   │   │   │   ├── dashboard.component.ts   # Main authenticated page
│   │   │   │   ├── dashboard.component.html # Dashboard template
│   │   │   │   └── dashboard.component.css  # Dashboard styles
│   │   │   ├── services/
│   │   │   │   └── api.service.ts      # HTTP calls to ASP.NET Core
│   │   │   ├── guards/
│   │   │   │   └── auth.guard.ts       # Protects routes (redirects to Keycloak)
│   │   │   └── interceptors/
│   │   │       └── auth.interceptor.ts # Auto-attaches Bearer token to API calls
│   │   ├── environments/
│   │   │   ├── environment.ts          # Development config
│   │   │   └── environment.prod.ts     # Production config
│   │   ├── main.ts                     # App bootstrap + Keycloak init
│   │   ├── index.html                  # HTML shell
│   │   └── styles.css                  # Global styles
│   ├── proxy.conf.json                 # Dev-server proxy to backend
│   ├── package.json                    # NPM dependencies
│   └── angular.json                    # Angular CLI config (auto-generated)
│
├── dotnet-backend/                     # ASP.NET Core 9 Backend
│   └── MyApi/                          # Created by "dotnet new webapi --name MyApi"
│       ├── Controllers/
│       │   └── UserController.cs       # Protected API endpoints
│       ├── MyApi.csproj                # Project file with dependencies
│       ├── Program.cs                  # App setup + JWT auth configuration
│       ├── appsettings.json            # Config (Keycloak URL)
│       ├── appsettings.Development.json# Dev-specific config
│       └── Dockerfile                  # Container build instructions
│
├── keycloak/                           # Keycloak Configuration
│   ├── realm-config.json               # Realm auto-imported on startup
│   └── themes/
│       └── my-custom-theme/            # Fully custom login theme
│           ├── theme.properties
│           ├── login/
│           │   ├── theme.properties
│           │   ├── login.ftl           # Custom login page (Freemarker template)
│           │   ├── messages/
│           │   │   └── messages.properties  # Custom text strings
│           │   └── resources/
│           │       └── css/
│           │           └── custom.css  # All custom styles
│           └── account/
│               └── theme.properties    # Account pages inherit theme
│
├── oauth2-proxy/                       # OAuth2-Proxy Configuration
│   └── oauth2-proxy.cfg                # Token validation settings
│
├── nginx/                              # Nginx Configuration
│   └── nginx.conf                      # Reverse proxy rules
│
├── docker-compose.yml                  # Orchestrates all 5 services
└── .env                                # Environment variables (secrets)
```

---

## 5. Step 1 — Create the Angular Project

Open your terminal and create the Angular project:

```bash
# Create a new Angular 19 project with routing enabled
# Note: we name it "angular-app" to match the directory structure in this tutorial
ng new angular-app --routing

# Navigate into the project
cd angular-app

# Install Keycloak libraries
npm install keycloak-angular@^4.1.0 keycloak-js@^26.0.0
```

> **What `keycloak-angular` does:** It wraps the official `keycloak-js` adapter and provides an Angular-friendly service (`KeycloakService`) that handles login, logout, token refresh, and user profile loading.

After installation, your `package.json` dependencies section will include:

```json
"dependencies": {
  "@angular/core": "^19.0.0",
  "@angular/common": "^19.0.0",
  "@angular/router": "^19.0.0",
  "@angular/platform-browser": "^19.0.0",
  "@angular/platform-browser-dynamic": "^19.0.0",
  "keycloak-angular": "^4.1.0",
  "keycloak-js": "^26.0.0"
}
```

---

## 6. Step 2 — Keycloak: Identity Provider

### 6.1 Realm Configuration (JSON Import)

Keycloak uses **realms** to organize users, applications, and settings. A realm is like an isolated tenant. We define our realm configuration as a JSON file that Keycloak automatically imports on first startup.

Create the file `keycloak/realm-config.json`:

```json
{
    "realm": "tutorial-realm",
    "enabled": true,
    "displayName": "Tutorial Realm",
    "displayNameHtml": "<b>Tutorial</b> Realm",
    "loginTheme": "my-custom-theme",
    "accountTheme": "my-custom-theme",

    "accessTokenLifespan": 300,
    "ssoSessionIdleTimeout": 3600,
    "ssoSessionMaxLifespan": 86400,

    "registrationAllowed": true,
    "resetPasswordAllowed": true,
    "rememberMeAllowed": true,

    "bruteForceDetectionEnabled": true,
    "loginMaximumDuration": 3600,
    "maxLoginAttempts": 5,
    "minimumInterval": 60,
    "waitIncrementSeconds": 120,
    "maxTimeIncrementSeconds": 900,

    "clients": [
        {
            "clientId": "angular-app",
            "name": "Angular Tutorial App",
            "description": "The Angular frontend application",
            "enabled": true,
            "clientType": "public",
            "standardFlowEnabled": true,
            "implicitFlowEnabled": false,
            "directAccessGrantsEnabled": false,
            "serviceAccountsEnabled": false,
            "redirectUris": [
                "http://localhost/*",
                "http://localhost:4200/*"
            ],
            "webOrigins": [
                "http://localhost",
                "http://localhost:4200"
            ],
            "protocolMappers": [
                {
                    "name": "realm-roles",
                    "protocol": "openid-connect",
                    "protocolMapper": "oidc-usermodel-realm-role-mapper",
                    "consentRequired": false,
                    "config": {
                        "multivalued": "true",
                        "userinfo.token.claim": "true",
                        "id.token.claim": "true",
                        "access.token.claim": "true",
                        "claim.name": "realm_access.roles",
                        "jsonType.label": "String"
                    }
                },
                {
                    "name": "groups",
                    "protocol": "openid-connect",
                    "protocolMapper": "oidc-group-membership-mapper",
                    "consentRequired": false,
                    "config": {
                        "full.path": "false",
                        "userinfo.token.claim": "true",
                        "id.token.claim": "true",
                        "access.token.claim": "true",
                        "claim.name": "groups"
                    }
                }
            ]
        },
        {
            "clientId": "dotnet-api",
            "name": "ASP.NET Core API",
            "description": "The backend API service",
            "enabled": true,
            "clientType": "confidential",
            "standardFlowEnabled": false,
            "serviceAccountsEnabled": true,
            "secret": "dotnet-api-secret-change-in-production"
        },
        {
            "clientId": "oauth2-proxy-client",
            "name": "OAuth2 Proxy",
            "description": "Token validation proxy service",
            "enabled": true,
            "clientType": "confidential",
            "standardFlowEnabled": true,
            "redirectUris": [
                "http://localhost:4180/oauth2/callback",
                "http://localhost/oauth2/callback"
            ],
            "webOrigins": [
                "http://localhost:4180",
                "http://localhost"
            ],
            "secret": "oauth2-proxy-secret-change-in-production"
        }
    ],

    "roles": {
        "realm": [
            {
                "name": "admin",
                "description": "Full system administrator with all permissions"
            },
            {
                "name": "developer",
                "description": "Software developer with read/write access"
            },
            {
                "name": "manager",
                "description": "Project manager who can manage teams"
            },
            {
                "name": "viewer",
                "description": "Read-only access to resources"
            }
        ]
    },

    "groups": [
        {
            "name": "Developers",
            "realmRoles": ["developer", "viewer"]
        },
        {
            "name": "Managers",
            "realmRoles": ["manager"]
        },
        {
            "name": "QA-Team",
            "realmRoles": ["viewer"]
        }
    ],

    "users": [
        {
            "username": "testuser",
            "email": "testuser@tutorial.com",
            "emailVerified": true,
            "enabled": true,
            "firstName": "John",
            "lastName": "Doe",
            "credentials": [
                {
                    "type": "password",
                    "value": "Password123!",
                    "temporary": false
                }
            ],
            "realmRoles": ["developer", "viewer"],
            "groups": ["Developers"]
        },
        {
            "username": "adminuser",
            "email": "admin@tutorial.com",
            "emailVerified": true,
            "enabled": true,
            "firstName": "Jane",
            "lastName": "Smith",
            "credentials": [
                {
                    "type": "password",
                    "value": "Password123!",
                    "temporary": false
                }
            ],
            "realmRoles": ["admin", "manager", "developer"],
            "groups": ["Developers", "Managers"]
        }
    ]
}
```

> **Key concepts in this file:**
> - **`clients`** — The applications allowed to use this realm. `angular-app` is `public` (no secret needed, runs in the browser). `oauth2-proxy-client` is `confidential` (has a secret, runs server-side).
> - **`roles`** — Permissions that can be assigned to users. Roles like `admin` or `developer` control what users can do.
> - **`groups`** — Logical collections of users. When a user joins the "Developers" group, they automatically receive the `developer` and `viewer` roles.
> - **`users`** — Pre-configured test accounts. The password `Password123!` is set for both.

---

### 6.2 Custom Login Theme

Keycloak supports fully custom login pages using its **theme system**. We will create a complete custom theme with our own HTML, CSS, and messages.

#### Theme Properties

Create `keycloak/themes/my-custom-theme/theme.properties`:

```properties
parent=base
```

Create `keycloak/themes/my-custom-theme/login/theme.properties`:

```properties
parent=base
```

> **Why `parent=base`?** The `base` theme is Keycloak's minimal skeleton. By inheriting from `base` instead of `keycloak`, we avoid loading Keycloak's default CSS, giving us full visual control.

Create `keycloak/themes/my-custom-theme/account/theme.properties`:

```properties
parent=keycloak
```

> The account pages (password change, etc.) inherit from `keycloak` so they work out of the box. Only the login page is fully customized.

#### Login Page Template

Create `keycloak/themes/my-custom-theme/login/login.ftl`:

This file uses **Freemarker** (a Java templating engine). Variables like `${url.loginUrl}` and `${msg("key")}` are replaced by Keycloak with real values.

```freemarker
<!DOCTYPE html>
<html lang="en">
<head>
    <meta charset="UTF-8">
    <meta name="viewport" content="width=device-width, initial-scale=1.0">
    <title>${msg("loginPageTitle")}</title>
    <link rel="stylesheet" href="${url.resourcesPath}/css/custom.css">
</head>
<body class="login-body">

<div class="page-wrapper">
    <div class="login-card">

        <!-- Branding Section -->
        <div class="brand-section">
            <div class="brand-logo">
                <svg width="52" height="52" viewBox="0 0 52 52" fill="none">
                    <circle cx="26" cy="26" r="26" fill="#4F46E5"/>
                    <path d="M26 14L16 20V32L26 38L36 32V20L26 14Z" fill="white" opacity="0.9"/>
                    <circle cx="26" cy="26" r="6" fill="#4F46E5"/>
                </svg>
            </div>
            <h1 class="brand-name">${msg("appName")}</h1>
            <p class="brand-subtitle">${msg("loginSubtitle")}</p>
        </div>

        <!-- Error or Warning Messages -->
        <#if message?? && (message.type == "error" || message.type == "warning")>
        <div class="alert alert-${message.type}">
            <div class="alert-content">
                <span class="alert-icon">
                    <svg width="20" height="20" viewBox="0 0 20 20" fill="currentColor">
                        <path fill-rule="evenodd" d="M18 10a8 8 0 11-16 0 8 8 0 0116 0zm-7 4a1 1 0 11-2 0 1 1 0 012 0zm-1-9a1 1 0 00-1 1v4a1 1 0 102 0V6a1 1 0 00-1-1z" clip-rule="evenodd"/>
                    </svg>
                </span>
                <p class="alert-message">${kcMessage(message.summary)}</p>
            </div>
        </div>
        </#if>

        <!-- Login Form -->
        <form id="login-form" action="${url.loginUrl}" method="post" class="login-form" novalidate>

            <div class="form-group">
                <label for="username" class="form-label">${msg("usernameOrEmail")}</label>
                <div class="input-container">
                    <span class="input-icon">
                        <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                            <path d="M20 21v-2a4 4 0 00-4-4H8a4 4 0 00-4 4v2"/>
                            <circle cx="12" cy="7" r="4"/>
                        </svg>
                    </span>
                    <input type="text"
                           id="username"
                           name="username"
                           value="${username!''}"
                           autocomplete="username"
                           placeholder="${msg("usernamePlaceholder")}"
                           required
                           tabindex="1">
                </div>
            </div>

            <div class="form-group">
                <label for="password" class="form-label">${msg("password")}</label>
                <div class="input-container">
                    <span class="input-icon">
                        <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                            <rect x="3" y="11" width="18" height="11" rx="2" ry="2"/>
                            <path d="M7 11V7a5 5 0 0110 0v4"/>
                        </svg>
                    </span>
                    <input type="password"
                           id="password"
                           name="password"
                           autocomplete="current-password"
                           placeholder="${msg("passwordPlaceholder")}"
                           required
                           tabindex="2">
                </div>
            </div>

            <!-- Remember Me and Forgot Password -->
            <div class="form-options">
                <#if realm.rememberMeAllowed>
                <label class="remember-me">
                    <input type="checkbox" name="rememberMe" <#if rememberMe?? && rememberMe>checked</#if>>
                    <span class="checkbox-label">${msg("rememberMe")}</span>
                </label>
                </#if>

                <#if realm.resetPasswordAllowed>
                <a href="${url.loginResetCredentialsUrl}" class="forgot-link" tabindex="3">
                    ${msg("loginForgotPassword")}
                </a>
                </#if>
            </div>

            <!-- Submit Button -->
            <button class="btn-login" type="submit" tabindex="4">
                ${msg("loginSubmitButton")}
            </button>
        </form>

        <!-- Social/Identity Provider Login (if configured) -->
        <#if socials??>
        <div class="divider">
            <span class="divider-text">${msg("orContinueWith")}</span>
        </div>
        <div class="social-buttons">
            <#list socials as social>
            <a href="${social.loginUrl}" class="btn-social" type="button" tabindex="5">
                <span class="social-icon">${social.providerLabel?substring(0,1)?upper_case}</span>
                <span>${social.providerLabel}</span>
            </a>
            </#list>
        </div>
        </#if>

        <!-- Registration Link -->
        <#if realm.registrationAllowed>
        <div class="register-section">
            <p>${msg("noAccount")} <a href="${url.registrationUrl}" class="register-link" tabindex="6">${msg("registerTitle")}</a></p>
        </div>
        </#if>

    </div>

    <!-- Footer -->
    <footer class="login-footer">
        <p>${msg("footerText")}</p>
    </footer>
</div>

</body>
</html>
```

#### Custom Messages

Create `keycloak/themes/my-custom-theme/login/messages/messages.properties`:

```properties
appName=Tutorial Auth
loginPageTitle=Sign In - Tutorial Auth
loginSubtitle=Welcome back. Sign in to your account.
usernamePlaceholder=Enter your username
passwordPlaceholder=Enter your password
noAccount=Don\u2019t have an account?
orContinueWith=or continue with
footerText=Tutorial Auth Application - Built for educational purposes
```

> **Note on encoding:** The `\u2019` is the Unicode for a curly apostrophe. Use standard ASCII apostrophes if you prefer.

#### Custom CSS

Create `keycloak/themes/my-custom-theme/login/resources/css/custom.css`:

```css
/* ====================================================
   Custom Login Theme Styles
   Fully custom design - no Keycloak default CSS loaded
   ==================================================== */

*, *::before, *::after {
    box-sizing: border-box;
    margin: 0;
    padding: 0;
}

:root {
    --primary: #4F46E5;
    --primary-hover: #4338CA;
    --primary-light: #E0E7FF;
    --text-primary: #1F2937;
    --text-secondary: #6B7280;
    --bg-primary: #FFFFFF;
    --bg-secondary: #F9FAFB;
    --bg-page: #EEF2FF;
    --border: #E5E7EB;
    --border-focus: #4F46E5;
    --error-bg: #FEF2F2;
    --error-border: #FCA5A5;
    --error-text: #DC2626;
    --warning-bg: #FFFBEB;
    --warning-border: #FCD34D;
    --warning-text: #D97706;
    --shadow-card: 0 25px 50px -12px rgba(0, 0, 0, 0.25);
    --radius: 16px;
    --radius-input: 10px;
    --font: 'Inter', -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, sans-serif;
}

/* --- Page Background --- */
body.login-body {
    font-family: var(--font);
    background: var(--bg-page);
    background-image:
        radial-gradient(ellipse at top left, #C7D2FE 0%, transparent 50%),
        radial-gradient(ellipse at bottom right, #A5B4FC 0%, transparent 50%);
    min-height: 100vh;
    display: flex;
    align-items: center;
    justify-content: center;
    padding: 24px;
    color: var(--text-primary);
}

/* --- Layout --- */
.page-wrapper {
    display: flex;
    flex-direction: column;
    align-items: center;
    width: 100%;
    max-width: 440px;
}

.login-card {
    background: var(--bg-primary);
    border-radius: var(--radius);
    box-shadow: var(--shadow-card);
    padding: 44px 40px 36px;
    width: 100%;
    position: relative;
}

/* --- Brand Section --- */
.brand-section {
    text-align: center;
    margin-bottom: 36px;
}

.brand-logo {
    margin-bottom: 20px;
    display: flex;
    justify-content: center;
}

.brand-name {
    font-size: 1.75rem;
    font-weight: 800;
    color: var(--text-primary);
    margin-bottom: 8px;
    letter-spacing: -0.5px;
}

.brand-subtitle {
    font-size: 0.9rem;
    color: var(--text-secondary);
    line-height: 1.5;
}

/* --- Alerts (Errors / Warnings) --- */
.alert {
    border-radius: 10px;
    padding: 14px 16px;
    margin-bottom: 24px;
    animation: slideDown 0.3s ease;
}

@keyframes slideDown {
    from { opacity: 0; transform: translateY(-8px); }
    to   { opacity: 1; transform: translateY(0); }
}

.alert-error {
    background: var(--error-bg);
    border: 1px solid var(--error-border);
    color: var(--error-text);
}

.alert-warning {
    background: var(--warning-bg);
    border: 1px solid var(--warning-border);
    color: var(--warning-text);
}

.alert-content {
    display: flex;
    align-items: flex-start;
    gap: 10px;
}

.alert-icon {
    flex-shrink: 0;
    margin-top: 1px;
}

.alert-message {
    font-size: 0.875rem;
    line-height: 1.5;
}

/* --- Login Form --- */
.login-form {
    display: flex;
    flex-direction: column;
    gap: 22px;
}

.form-group {
    display: flex;
    flex-direction: column;
    gap: 8px;
}

.form-label {
    font-size: 0.875rem;
    font-weight: 600;
    color: var(--text-primary);
}

.input-container {
    position: relative;
}

.input-icon {
    position: absolute;
    left: 14px;
    top: 50%;
    transform: translateY(-50%);
    color: #9CA3AF;
    display: flex;
    align-items: center;
    pointer-events: none;
}

.input-container input {
    width: 100%;
    padding: 13px 16px 13px 46px;
    border: 2px solid var(--border);
    border-radius: var(--radius-input);
    font-size: 0.95rem;
    font-family: var(--font);
    background: var(--bg-secondary);
    color: var(--text-primary);
    transition: all 0.2s ease;
    outline: none;
}

.input-container input:focus {
    border-color: var(--border-focus);
    background: var(--bg-primary);
    box-shadow: 0 0 0 4px var(--primary-light);
}

.input-container input:focus + .input-icon,
.input-container input:focus ~ .input-icon {
    color: var(--primary);
}

.input-container input::placeholder {
    color: #9CA3AF;
}

/* --- Form Options (Remember Me + Forgot Password) --- */
.form-options {
    display: flex;
    justify-content: space-between;
    align-items: center;
    margin-top: -10px;
}

.remember-me {
    display: flex;
    align-items: center;
    gap: 8px;
    cursor: pointer;
    user-select: none;
}

.remember-me input[type="checkbox"] {
    accent-color: var(--primary);
    width: 16px;
    height: 16px;
    cursor: pointer;
}

.checkbox-label {
    font-size: 0.8125rem;
    color: var(--text-secondary);
}

.forgot-link {
    font-size: 0.8125rem;
    color: var(--primary);
    text-decoration: none;
    font-weight: 600;
    transition: color 0.2s;
}

.forgot-link:hover {
    color: var(--primary-hover);
    text-decoration: underline;
}

/* --- Login Button --- */
.btn-login {
    width: 100%;
    padding: 14px;
    background: linear-gradient(135deg, var(--primary), #7C3AED);
    color: white;
    border: none;
    border-radius: var(--radius-input);
    font-size: 1rem;
    font-weight: 700;
    font-family: var(--font);
    cursor: pointer;
    transition: opacity 0.2s, transform 0.1s;
    box-shadow: 0 4px 14px rgba(79, 70, 229, 0.4);
    margin-top: 4px;
    letter-spacing: 0.3px;
}

.btn-login:hover {
    opacity: 0.92;
}

.btn-login:active {
    transform: scale(0.98);
}

/* --- Divider --- */
.divider {
    display: flex;
    align-items: center;
    margin: 28px 0;
    gap: 14px;
}

.divider::before,
.divider::after {
    content: '';
    flex: 1;
    height: 1px;
    background: var(--border);
}

.divider-text {
    font-size: 0.8125rem;
    color: var(--text-secondary);
    white-space: nowrap;
    font-weight: 500;
}

/* --- Social Buttons --- */
.social-buttons {
    display: flex;
    flex-direction: column;
    gap: 10px;
}

.btn-social {
    display: flex;
    align-items: center;
    justify-content: center;
    gap: 10px;
    padding: 12px;
    border: 2px solid var(--border);
    border-radius: var(--radius-input);
    background: var(--bg-primary);
    color: var(--text-primary);
    text-decoration: none;
    font-size: 0.875rem;
    font-weight: 600;
    transition: all 0.2s;
}

.btn-social:hover {
    border-color: var(--primary);
    background: var(--primary-light);
    color: var(--primary);
}

.social-icon {
    width: 30px;
    height: 30px;
    border-radius: 50%;
    background: linear-gradient(135deg, var(--primary), #7C3AED);
    color: white;
    display: flex;
    align-items: center;
    justify-content: center;
    font-size: 0.8125rem;
    font-weight: 700;
}

/* --- Register Section --- */
.register-section {
    text-align: center;
    margin-top: 28px;
    padding-top: 20px;
    border-top: 1px solid var(--border);
}

.register-section p {
    font-size: 0.8125rem;
    color: var(--text-secondary);
}

.register-link {
    color: var(--primary);
    text-decoration: none;
    font-weight: 700;
    transition: color 0.2s;
}

.register-link:hover {
    color: var(--primary-hover);
    text-decoration: underline;
}

/* --- Footer --- */
.login-footer {
    margin-top: 28px;
    text-align: center;
}

.login-footer p {
    font-size: 0.75rem;
    color: var(--text-secondary);
}

/* --- Responsive --- */
@media (max-width: 500px) {
    body.login-body {
        padding: 16px;
        align-items: flex-start;
        padding-top: 40px;
    }

    .login-card {
        padding: 36px 24px 28px;
    }

    .form-options {
        flex-direction: column;
        align-items: flex-start;
        gap: 10px;
    }
}
```

---

### 6.3 Groups and Organizations

Groups and organizations are configured **after** Keycloak starts. The realm import handles roles and group definitions, but the **groups token mapper** and **organization membership** require manual setup through the Keycloak admin console.

> These steps are performed in [Step 8.3](#123-configure-keycloak-groups-mapper--organization) after all services are running.

---

## 7. Step 3 — Angular Application Code

> **Understanding Angular's Role:** Angular is a TypeScript-based frontend framework that runs entirely in the browser. In this tutorial, Angular handles three critical tasks:
> 1. **Authentication Flow** - Redirects users to Keycloak for login, receives tokens, and stores them
> 2. **Protected Routing** - Uses guards to prevent unauthorized access to certain pages
> 3. **API Communication** - Automatically attaches Bearer tokens to HTTP requests to the backend

### 7.1 Environment Configuration

**What are environment files?** Angular uses environment files to separate configuration for different deployment stages (development vs. production). This allows you to use `localhost:8080` for Keycloak during development but switch to `https://auth.yourdomain.com` in production without changing your code.

Create `angular-app/src/environments/environment.ts`:

```typescript
export const environment = {
  production: false,

  // Empty string means "same origin" — Nginx handles /api/* routing
  apiUrl: '',

  keycloak: {
    url: 'http://localhost:8080',       // Keycloak server URL
    realm: 'tutorial-realm',            // Realm name (must match realm-config.json)
    clientId: 'angular-app'             // Client ID (must match realm-config.json)
  }
};
```

Create `angular-app/src/environments/environment.prod.ts`:

```typescript
export const environment = {
  production: true,
  apiUrl: '',

  keycloak: {
    url: 'https://auth.yourdomain.com',   // Update with your production Keycloak URL
    realm: 'tutorial-realm',
    clientId: 'angular-app'
  }
};
```

---

### 7.2 Keycloak Initialization (main.ts)

**Why initialize Keycloak before Angular?** We need to know the user's authentication status BEFORE Angular loads any components or routes. If we initialized Keycloak after Angular started, protected routes might briefly show "Access Denied" or flicker during the SSO check.

**The initialization flow:**
1. **`main.ts` runs first** (before any Angular components load)
2. **Keycloak checks if user is logged in** (`check-sso` option)
   - Looks for an existing Keycloak session via cookies
   - If found → silently logs the user in (no redirect)
   - If not found → continues without authentication (login happens when accessing protected routes)
3. **Only after Keycloak is ready** → Angular bootstraps and renders the app

Replace the contents of `angular-app/src/main.ts`:

```typescript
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
      silentCheckSso: true,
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
```

---

### 7.3 Authentication Guard

**What is a Route Guard?** In Angular, a route guard is a function that determines whether navigation to a route should be allowed. Think of it as a bouncer at a nightclub door — it checks if you're authorized before letting you in.

**How the auth guard works:**
1. **User tries to navigate** to a protected route (e.g., `/dashboard`)
2. **Angular calls `authGuard()`** before rendering the component
3. **If logged in** → returns `true` → user sees the dashboard
4. **If NOT logged in** → calls `keycloakService.login()` → redirects to Keycloak's login page
5. **After successful login** → Keycloak redirects back to the original route (e.g., `/dashboard`)

**Key benefit:** Your component code stays clean — you don't need to check authentication status in every component. The guard handles it automatically.

Create `angular-app/src/app/guards/auth.guard.ts`:

```typescript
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
```

---

### 7.4 HTTP Interceptor (Auto-attach Bearer Token)

**What is an HTTP Interceptor?** An interceptor sits between your code making HTTP requests and the actual network call. It can modify requests before they're sent and responses before your code receives them. Think of it as middleware for HTTP calls.

**Why use an interceptor for authentication?**
Without an interceptor, every API call would need this code:
```typescript
// WITHOUT interceptor (repetitive, error-prone)
this.http.get('/api/user/profile', {
  headers: { 'Authorization': `Bearer ${token}` }
});
```

With an interceptor, you just write:
```typescript
// WITH interceptor (clean, automatic)
this.http.get('/api/user/profile');  // Token added automatically!
```

**Token refresh logic:**
- JWT tokens expire (typically 5-15 minutes)
- The interceptor calls `updateToken(30)` before each API request
- This checks: "Will the token expire in the next 30 seconds?"
- If yes → automatically refreshes the token using Keycloak's refresh token
- If no → uses the existing token
- **Result:** Your API calls never fail due to expired tokens

Create `angular-app/src/app/interceptors/auth.interceptor.ts`:

```typescript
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
```

---

### 7.5 API Service

Create `angular-app/src/app/services/api.service.ts`:

```typescript
import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';

/** Matches the response shape from UserController.cs */
export interface BackendUserProfile {
  name: string;
  email: string;
  roles: string[];
  groups: string[];
  organization: string | null;
}

@Injectable({
  providedIn: 'root'
})
export class ApiService {
  private readonly apiUrl = environment.apiUrl;

  constructor(private http: HttpClient) {}

  /**
   * GET /api/user/profile
   * Returns the authenticated user's profile as decoded from the JWT token.
   * The Bearer token is automatically added by authInterceptor.
   */
  getUserProfile(): Observable<BackendUserProfile> {
    return this.http.get<BackendUserProfile>(`${this.apiUrl}/api/user/profile`);
  }

  /**
   * GET /api/user/admin-data
   * A protected endpoint that requires the 'admin' role.
   * Returns 403 Forbidden if the user lacks the role.
   */
  getAdminData(): Observable<{ message: string }> {
    return this.http.get<{ message: string }>(`${this.apiUrl}/api/user/admin-data`);
  }
}
```

---

### 7.6 Dashboard Component

Replace `angular-app/src/app/app.component.ts`:

```typescript
import { Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [RouterOutlet],
  template: '<router-outlet></router-outlet>'
})
export class AppComponent {}
```

Replace `angular-app/src/app/app.routes.ts`:

```typescript
import { Routes } from '@angular/router';
import { DashboardComponent } from './dashboard/dashboard.component';
import { authGuard } from './guards/auth.guard';

export const routes: Routes = [
  {
    path: '',
    redirectTo: 'dashboard',
    pathMatch: 'full'
  },
  {
    path: 'dashboard',
    component: DashboardComponent,
    canActivate: [authGuard]     // Protected — triggers Keycloak login if not authenticated
  }
];
```

Create `angular-app/src/app/dashboard/dashboard.component.ts`:

```typescript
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
      this.userName  = idTokenParsed['name']  || 'Unknown User';
      this.userEmail = idTokenParsed['email'] || 'No email configured';

      // Realm roles are nested under realm_access.roles
      this.realmRoles = idTokenParsed['realm_access']?.roles || [];

      // Groups require a custom mapper in Keycloak (configured in Step 8.3)
      this.userGroups = idTokenParsed['groups'] || [];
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
```

Create `angular-app/src/app/dashboard/dashboard.component.html`:

```html
<div class="dashboard-container">

  <!-- Header -->
  <header class="dashboard-header">
    <div class="header-content">
      <div class="header-left">
        <h1 class="app-title">Tutorial Auth</h1>
        <span class="app-subtitle">Secured with Keycloak + OAuth2-Proxy</span>
      </div>
      <button class="btn-logout" (click)="logout()">
        <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
          <path d="M9 21H5a2 2 0 01-2-2V5a2 2 0 012-2h4"/>
          <path d="M16 17l5-5-5-5M21 12H9"/>
        </svg>
        Logout
      </button>
    </div>
  </header>

  <!-- Main Content -->
  <main class="dashboard-main">

    <!-- Card 1: User Profile (from Keycloak Token) -->
    <section class="card">
      <div class="card-header">
        <h2>User Profile</h2>
        <span class="badge badge-keycloak">From ID Token</span>
      </div>

      <div class="profile-section">
        <div class="avatar">{{ userName.charAt(0).toUpperCase() }}</div>
        <div class="profile-details">
          <div class="detail-row">
            <span class="detail-label">Name</span>
            <span class="detail-value">{{ userName }}</span>
          </div>
          <div class="detail-row">
            <span class="detail-label">Email</span>
            <span class="detail-value">{{ userEmail }}</span>
          </div>
        </div>
      </div>

      <!-- Roles -->
      <div class="divider"></div>
      <div class="tag-section">
        <h3 class="section-title">Roles</h3>
        <div class="tags" *ngIf="realmRoles.length > 0">
          <span class="tag tag-role" *ngFor="let role of realmRoles">{{ role }}</span>
        </div>
        <p class="empty-state" *ngIf="realmRoles.length === 0">No roles assigned</p>
      </div>

      <!-- Groups -->
      <div class="divider"></div>
      <div class="tag-section">
        <h3 class="section-title">Groups</h3>
        <div class="tags" *ngIf="userGroups.length > 0">
          <span class="tag tag-group" *ngFor="let group of userGroups">{{ group }}</span>
        </div>
        <p class="empty-state" *ngIf="userGroups.length === 0">
          No groups in token — see Step 8.3 to configure the groups mapper in Keycloak.
        </p>
      </div>
    </section>

    <!-- Card 2: Backend API Call -->
    <section class="card">
      <div class="card-header">
        <h2>Backend API</h2>
        <span class="badge badge-backend">ASP.NET Core 9</span>
      </div>

      <p class="card-description">
        Click the button below to call the backend API. This demonstrates that the Bearer token
        is correctly forwarded through Nginx and OAuth2-Proxy to the ASP.NET Core service,
        where it is validated and decoded.
      </p>

      <div class="btn-group">
        <button class="btn btn-primary" (click)="callBackendApi()" [disabled]="isLoadingApi">
          {{ isLoadingApi ? 'Loading...' : 'Get Profile from Backend' }}
        </button>
        <button class="btn btn-secondary" (click)="callAdminEndpoint()">
          Test Admin Endpoint
        </button>
      </div>

      <!-- Success Response -->
      <div class="api-response" *ngIf="backendProfile">
        <h4>Backend confirmed your identity:</h4>
        <div class="detail-row"><span class="detail-label">Name</span><span class="detail-value">{{ backendProfile.name }}</span></div>
        <div class="detail-row"><span class="detail-label">Email</span><span class="detail-value">{{ backendProfile.email }}</span></div>
        <div class="detail-row"><span class="detail-label">Roles</span><span class="detail-value">{{ backendProfile.roles.join(', ') || 'None' }}</span></div>
        <div class="detail-row"><span class="detail-label">Groups</span><span class="detail-value">{{ backendProfile.groups.join(', ') || 'None' }}</span></div>
      </div>

      <!-- Error -->
      <div class="api-error" *ngIf="apiError">
        <p>{{ apiError }}</p>
      </div>
    </section>

    <!-- Card 3: Raw Token (Debug) -->
    <section class="card">
      <div class="card-header">
        <h2>Raw ID Token Claims</h2>
        <span class="badge badge-debug">Debug</span>
      </div>
      <p class="card-description">
        The complete decoded ID token from Keycloak. Every claim is visible here,
        including roles, groups, and metadata.
      </p>
      <pre class="token-display">{{ rawTokenClaims }}</pre>
    </section>

  </main>
</div>
```

Create `angular-app/src/app/dashboard/dashboard.component.css`:

```css
/* === Dashboard Layout === */
.dashboard-container {
  min-height: 100vh;
  background: #F0F4FF;
  display: flex;
  flex-direction: column;
}

/* === Header === */
.dashboard-header {
  background: linear-gradient(135deg, #4F46E5 0%, #7C3AED 100%);
  padding: 18px 32px;
  box-shadow: 0 2px 12px rgba(79, 70, 229, 0.35);
}

.header-content {
  max-width: 1100px;
  margin: 0 auto;
  display: flex;
  justify-content: space-between;
  align-items: center;
}

.app-title {
  color: white;
  font-size: 1.25rem;
  font-weight: 800;
  margin: 0;
  letter-spacing: -0.3px;
}

.app-subtitle {
  color: rgba(255, 255, 255, 0.65);
  font-size: 0.78rem;
  display: block;
  margin-top: 3px;
}

.btn-logout {
  display: flex;
  align-items: center;
  gap: 8px;
  background: rgba(255, 255, 255, 0.12);
  color: white;
  border: 1px solid rgba(255, 255, 255, 0.25);
  padding: 9px 18px;
  border-radius: 8px;
  font-size: 0.875rem;
  font-weight: 600;
  cursor: pointer;
  transition: background 0.2s;
  font-family: inherit;
}

.btn-logout:hover {
  background: rgba(255, 255, 255, 0.22);
}

/* === Main Content === */
.dashboard-main {
  flex: 1;
  padding: 28px 32px;
  max-width: 1100px;
  margin: 0 auto;
  width: 100%;
  display: flex;
  flex-direction: column;
  gap: 24px;
}

/* === Cards === */
.card {
  background: white;
  border-radius: 14px;
  box-shadow: 0 1px 4px rgba(0, 0, 0, 0.08);
  overflow: hidden;
  border: 1px solid #E5E7EB;
}

.card-header {
  display: flex;
  justify-content: space-between;
  align-items: center;
  padding: 22px 26px 18px;
  border-bottom: 1px solid #F3F4F6;
}

.card-header h2 {
  font-size: 1.1rem;
  font-weight: 700;
  color: #1F2937;
  margin: 0;
}

.card-description {
  font-size: 0.875rem;
  color: #6B7280;
  line-height: 1.6;
  padding: 18px 26px 0;
}

/* === Badges === */
.badge {
  font-size: 0.7rem;
  font-weight: 700;
  padding: 4px 10px;
  border-radius: 20px;
  text-transform: uppercase;
  letter-spacing: 0.6px;
}

.badge-keycloak { background: #EEF2FF; color: #4F46E5; }
.badge-backend  { background: #F0FDF4; color: #16A34A; }
.badge-debug    { background: #FEF3C7; color: #D97706; }

/* === Profile Section === */
.profile-section {
  padding: 24px 26px;
  display: flex;
  align-items: center;
  gap: 22px;
}

.avatar {
  width: 60px;
  height: 60px;
  background: linear-gradient(135deg, #4F46E5, #7C3AED);
  color: white;
  border-radius: 50%;
  display: flex;
  align-items: center;
  justify-content: center;
  font-size: 1.6rem;
  font-weight: 800;
  flex-shrink: 0;
}

.profile-details {
  display: flex;
  flex-direction: column;
  gap: 6px;
}

/* === Detail Rows === */
.detail-row {
  display: flex;
  gap: 14px;
  align-items: baseline;
}

.detail-label {
  font-size: 0.78rem;
  color: #6B7280;
  font-weight: 700;
  min-width: 50px;
  text-transform: uppercase;
  letter-spacing: 0.4px;
}

.detail-value {
  font-size: 0.95rem;
  color: #1F2937;
  font-weight: 500;
}

/* === Divider === */
.divider {
  height: 1px;
  background: #F3F4F6;
  margin: 0 26px;
}

/* === Tag Sections (Roles, Groups) === */
.tag-section {
  padding: 18px 26px;
}

.section-title {
  font-size: 0.78rem;
  font-weight: 700;
  color: #6B7280;
  text-transform: uppercase;
  letter-spacing: 0.6px;
  margin-bottom: 12px;
}

.tags {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}

.tag {
  font-size: 0.8rem;
  font-weight: 600;
  padding: 6px 14px;
  border-radius: 20px;
}

.tag-role  { background: #EEF2FF; color: #4F46E5; }
.tag-group { background: #F0FDF4; color: #16A34A; }

.empty-state {
  font-size: 0.85rem;
  color: #9CA3AF;
  font-style: italic;
}

/* === API Buttons === */
.btn-group {
  display: flex;
  gap: 12px;
  padding: 18px 26px;
  flex-wrap: wrap;
}

.btn {
  padding: 11px 22px;
  border-radius: 8px;
  font-size: 0.875rem;
  font-weight: 600;
  cursor: pointer;
  border: none;
  transition: all 0.2s;
  font-family: inherit;
}

.btn:disabled {
  opacity: 0.55;
  cursor: not-allowed;
}

.btn-primary {
  background: #4F46E5;
  color: white;
  box-shadow: 0 2px 8px rgba(79, 70, 229, 0.35);
}

.btn-primary:hover:not(:disabled) { background: #4338CA; }

.btn-secondary {
  background: #E5E7EB;
  color: #374151;
}

.btn-secondary:hover { background: #D1D5DB; }

/* === API Response === */
.api-response {
  padding: 18px 26px;
  border-top: 1px solid #F3F4F6;
  margin-top: 8px;
}

.api-response h4 {
  font-size: 0.85rem;
  font-weight: 700;
  color: #16A34A;
  margin-bottom: 12px;
}

.api-response .detail-row { margin-bottom: 6px; }

/* === API Error === */
.api-error {
  margin: 12px 26px 18px;
  padding: 12px 16px;
  background: #FEF2F2;
  border-radius: 8px;
  border: 1px solid #FCA5A5;
}

.api-error p {
  color: #DC2626;
  font-size: 0.875rem;
}

/* === Token Debug Display === */
.token-display {
  background: #1E1B4B;
  color: #A5B4FC;
  padding: 18px 26px;
  font-size: 0.72rem;
  line-height: 1.7;
  overflow-x: auto;
  max-height: 280px;
  overflow-y: auto;
  margin: 16px;
  border-radius: 10px;
  font-family: 'Fira Code', 'Consolas', 'Monaco', monospace;
}

/* === Responsive === */
@media (max-width: 768px) {
  .dashboard-header { padding: 14px 18px; }
  .dashboard-main   { padding: 18px; }
  .btn-group        { flex-direction: column; }
  .profile-section  { flex-direction: column; text-align: center; }
  .profile-details  { align-items: center; }
}
```

Create `angular-app/src/styles.css` (global styles):

```css
* {
  box-sizing: border-box;
  margin: 0;
  padding: 0;
}

body {
  font-family: 'Inter', -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, sans-serif;
  -webkit-font-smoothing: antialiased;
  -moz-osx-font-smoothing: grayscale;
}
```

Create `angular-app/proxy.conf.json` (for local development without Nginx):

```json
{
  "/api/*": {
    "target": "http://localhost:5000",
    "secure": false,
    "changeOrigin": true,
    "logLevel": "debug"
  }
}
```

> **When to use the proxy:** During development, run Angular with `ng serve --proxy-config proxy.conf.json` to forward `/api/*` requests directly to the backend, bypassing Nginx and OAuth2-Proxy.

---

## 8. Step 4 — ASP.NET Core Backend API

### 8.1 Project Setup

```bash
# Create a new directory for the backend
mkdir -p dotnet-backend
cd dotnet-backend

# Create a new Web API project
dotnet new webapi --name MyApi --force

# Navigate into the generated project
cd MyApi
```

> **Note:** The `dotnet new webapi` command creates a project with a default `Program.cs` and a sample `WeatherForecastController`. You will replace both.

Install the JWT authentication package:

```bash
dotnet add package Microsoft.AspNetCore.Authentication.JwtBearer --version 9.0.0
```

Replace `MyApi.csproj` with:

```xml
<Project Sdk="Microsoft.NET.Sdk.Web">

  <PropertyGroup>
    <TargetFramework>net9.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Microsoft.AspNetCore.Authentication.JwtBearer" Version="9.0.0" />
  </ItemGroup>

</Project>
```

---

### 8.2 JWT Authentication Configuration

Replace `Program.cs`:

```csharp
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------
// JWT Bearer Authentication
//
// Challenge: Keycloak advertises "localhost:8080" as its issuer (for browser access),
// but this backend runs inside Docker and must reach Keycloak via "keycloak:8080".
//
// Solution: Manually configure the OIDC metadata retrieval to use the internal
// Docker hostname, while still accepting tokens with the localhost issuer.
// ---------------------------------------------------------------

// Internal URL for fetching OIDC config (reachable from inside Docker)
var keycloakInternalAuthority = builder.Configuration["Keycloak:Authority"]
    ?? "http://keycloak:8080/realms/tutorial-realm";

// External issuer URL that appears in tokens (what the browser sees)
const string keycloakExternalIssuer = "http://localhost:8080/realms/tutorial-realm";

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        // Don't set Authority - we'll configure metadata manually
        options.RequireHttpsMetadata = false;

        // Explicitly set the metadata address to the internal Docker URL
        options.MetadataAddress = $"{keycloakInternalAuthority}/.well-known/openid-configuration";

        // Use a custom backchannel handler that rewrites localhost URLs to internal Docker URLs
        options.BackchannelHttpHandler = new RewriteJwksHandler(keycloakInternalAuthority);

        options.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
        {
            ValidateIssuer = true,
            // Accept tokens from the external issuer (localhost) that browsers see
            ValidIssuers = new[] { keycloakExternalIssuer, keycloakInternalAuthority },
            ValidateAudience = false,
            ValidateIssuerSigningKey = true,
        };

        // ---------------------------------------------------------------
        // Map Keycloak's nested role structure to ASP.NET's flat role claims.
        //
        // Keycloak token:  { "realm_access": { "roles": ["admin", "developer"] } }
        // ASP.NET expects: Claim(ClaimTypes.Role, "admin"), Claim(ClaimTypes.Role, "developer")
        //
        // This mapping enables [Authorize(Roles = "admin")] to work correctly.
        // ---------------------------------------------------------------
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = context =>
            {
                var claims = context.Principal!.Identities.First().Claims.ToList();

                var realmAccessClaim = claims.FirstOrDefault(c => c.Type == "realm_access");
                if (realmAccessClaim != null)
                {
                    var realmRoles = System.Text.Json.JsonSerializer
                        .Deserialize<Dictionary<string, List<string>>>(realmAccessClaim.Value);

                    if (realmRoles != null && realmRoles.ContainsKey("roles"))
                    {
                        foreach (var role in realmRoles["roles"])
                        {
                            claims.Add(new System.Security.Claims.Claim(
                                System.Security.Claims.ClaimTypes.Role, role));
                        }
                    }
                }

                context.Principal = new System.Security.Claims.ClaimsPrincipal(
                    new System.Security.Claims.ClaimsIdentity(claims, "Bearer"));

                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

// Allow Angular (running on different ports during development) to call this API
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAngular", policy =>
    {
        policy
            .WithOrigins("http://localhost", "http://localhost:4200")
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

builder.Services.AddControllers();

var app = builder.Build();

app.UseCors("AllowAngular");
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();

// ---------------------------------------------------------------
// Custom HTTP handler that rewrites localhost URLs to internal Docker URLs
// when fetching JWKS (signing keys) from Keycloak.
//
// Why is this needed?
// - Keycloak's OIDC discovery returns URLs with "localhost:8080" (for browser access)
// - But this backend runs inside Docker where "localhost" doesn't reach Keycloak
// - This handler intercepts JWKS fetch requests and rewrites them to use the
//   internal Docker hostname "keycloak:8080"
// ---------------------------------------------------------------
public class RewriteJwksHandler : HttpClientHandler
{
    private readonly string _internalAuthority;

    public RewriteJwksHandler(string internalAuthority)
    {
        _internalAuthority = internalAuthority;
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        // Rewrite localhost URLs to internal Docker URLs
        if (request.RequestUri != null &&
            request.RequestUri.Host == "localhost" &&
            request.RequestUri.Port == 8080)
        {
            var internalUri = new Uri(_internalAuthority);
            var newUri = new UriBuilder(request.RequestUri)
            {
                Host = internalUri.Host,
                Port = internalUri.Port
            }.Uri;
            request.RequestUri = newUri;
        }

        return base.SendAsync(request, cancellationToken);
    }
}
```

---

### 8.3 User Controller (Protected Endpoints)

Delete the default `WeatherForecastController.cs` and create `Controllers/UserController.cs`:

```csharp
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using System.Text.Json;

namespace MyApi.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]   // Every endpoint in this controller requires a valid Bearer token
public class UserController : ControllerBase
{
    /// <summary>
    /// Returns the authenticated user's profile.
    /// Extracts name, email, roles, and groups from the JWT token claims.
    /// </summary>
    [HttpGet("profile")]
    public ActionResult<UserProfileResponse> GetProfile()
    {
        var claims = HttpContext.User.Claims;

        // Keycloak sets "name" as the full name claim
        var name = claims.FirstOrDefault(c => c.Type == "name")?.Value
                ?? claims.FirstOrDefault(c => c.Type == ClaimTypes.Name)?.Value
                ?? "Unknown";

        var email = claims.FirstOrDefault(c => c.Type == ClaimTypes.Email)?.Value
                 ?? "Not provided";

        var roles  = ExtractRealmRoles(claims);
        var groups = claims.Where(c => c.Type == "groups").Select(c => c.Value).ToList();
        var organization = claims.FirstOrDefault(c => c.Type == "organization")?.Value;

        return new UserProfileResponse(
            Name: name,
            Email: email,
            Roles: roles,
            Groups: groups,
            Organization: organization
        );
    }

    /// <summary>
    /// Admin-only endpoint. Demonstrates role-based authorization.
    /// Only users with the "admin" role can access this.
    /// </summary>
    [HttpGet("admin-data")]
    [Authorize(Roles = "admin")]
    public ActionResult<MessageResponse> GetAdminData()
    {
        var userName = HttpContext.User.Claims
            .FirstOrDefault(c => c.Type == "name")?.Value ?? "Admin";

        return new MessageResponse(
            Message: $"Welcome, {userName}! This endpoint is restricted to administrators only. " +
                     $"Your token has been validated through OAuth2-Proxy and ASP.NET Core."
        );
    }

    /// <summary>
    /// Returns all claims in the current token. Useful for debugging.
    /// </summary>
    [HttpGet("claims")]
    public ActionResult<ClaimsResponse> GetAllClaims()
    {
        var claims = HttpContext.User.Claims
            .Select(c => new ClaimDetail(Type: c.Type, Value: c.Value))
            .ToList();

        return new ClaimsResponse(Claims: claims);
    }

    // --- Helper: Extract roles from Keycloak's nested realm_access claim ---
    private static List<string> ExtractRealmRoles(IEnumerable<Claim> claims)
    {
        var roles = new List<string>();

        var realmAccessClaim = claims.FirstOrDefault(c => c.Type == "realm_access");
        if (realmAccessClaim == null) return roles;

        try
        {
            var realmAccess = JsonSerializer
                .Deserialize<Dictionary<string, List<string>>>(realmAccessClaim.Value);

            if (realmAccess != null && realmAccess.ContainsKey("roles"))
            {
                roles.AddRange(realmAccess["roles"]);
            }
        }
        catch (JsonException)
        {
            // Gracefully handle malformed realm_access claim
        }

        return roles;
    }
}

// --- Response Models ---

public record UserProfileResponse(
    string Name,
    string Email,
    List<string> Roles,
    List<string> Groups,
    string? Organization
);

public record MessageResponse(string Message);

public record ClaimsResponse(List<ClaimDetail> Claims);

public record ClaimDetail(string Type, string Value);
```

Create `appsettings.json`:

```json
{
  "Keycloak": {
    "Authority": "http://keycloak:8080/realms/tutorial-realm"
  },
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "AllowedHosts": "*"
}
```

Create `appsettings.Development.json`:

```json
{
  "Keycloak": {
    "Authority": "http://localhost:8080/realms/tutorial-realm"
  },
  "Logging": {
    "LogLevel": {
      "Default": "Debug",
      "Microsoft.AspNetCore": "Information"
    }
  }
}
```

---

### 8.4 Dockerfile

Create `dotnet-backend/Dockerfile`:

```dockerfile
# Stage 1: Build the application
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /app

# Copy project file and restore dependencies first (layer caching optimization)
COPY MyApi.csproj .
RUN dotnet restore

# Copy all source files and build for release
COPY . .
RUN dotnet publish -c Release -o /out

# Stage 2: Create the runtime image (smaller, faster)
FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app

# Copy only the published output
COPY --from=build /out .

# Expose the port the app listens on
EXPOSE 5000

# Start the application
ENTRYPOINT ["dotnet", "MyApi.dll"]
```

---

## 9. Step 5 — OAuth2-Proxy Configuration

**What is OAuth2-Proxy?** OAuth2-Proxy is a reverse proxy that can validate OAuth2/OIDC tokens and handle browser-based OAuth flows.

**Architecture Note: Why we bypass OAuth2-Proxy for API calls**

In this tutorial, API token validation is handled directly by the ASP.NET Core backend instead of OAuth2-Proxy. Here's why:

1. **Hostname mismatch problem**: Keycloak advertises `localhost:8080` as its issuer (for browser access), but OAuth2-Proxy runs inside Docker where `localhost` doesn't reach Keycloak. When OAuth2-Proxy tries to fetch JWKS keys to verify tokens, it fails with "connection refused".

2. **Backend solves this**: The ASP.NET Core backend uses a custom `RewriteJwksHandler` that intercepts JWKS fetch requests and rewrites `localhost:8080` URLs to `keycloak:8080` (the internal Docker hostname).

3. **Still secure**: JWT tokens are cryptographically verified using Keycloak's public keys. The backend validates the signature, issuer, and expiration before accepting any request.

**When to use OAuth2-Proxy:**
- Browser-based OAuth login flows (not used in this tutorial since Angular handles login via keycloak-js)
- Server-side applications that need OAuth2-Proxy's session management
- Environments where all services use consistent hostnames

**Configuration:**

Create `oauth2-proxy/oauth2-proxy.cfg`:

```ini
# ============================================================
# OAuth2-Proxy Configuration
#
# Note: In this tutorial, API token validation is handled by
# the ASP.NET Core backend directly. OAuth2-Proxy is included
# for completeness and can be used for browser-based OAuth flows.
# ============================================================

# Identity provider type
provider = "oidc"

# Client credentials (must match the oauth2-proxy-client in Keycloak)
client_id     = "oauth2-proxy-client"
client_secret = "oauth2-proxy-secret-change-in-production"

# Keycloak realm URL — OAuth2-Proxy fetches OIDC config from here
oidc_issuer_url = "http://keycloak:8080/realms/tutorial-realm"

# Skip issuer verification (Keycloak advertises localhost but we access via Docker hostname)
insecure_oidc_skip_issuer_verification = true

# Cookie secret for session encryption.
# Must be exactly 16, 24, or 32 bytes.
# CHANGE THIS for production!
cookie_secret = "this-is-a-32-char-secret-key!!!!"

# Port to listen on
http_address = ":4180"

# Accept users from any email domain.
# In production, restrict this to your organization's domain.
email_domains = ["*"]

# Forward authentication headers to upstream
set_authorization_header = true

# ============================================================
# JWT Bearer Token Settings (if using OAuth2-Proxy for API validation)
#
# These settings would enable direct JWT validation, but due to
# the localhost/Docker hostname mismatch, we let the backend
# handle API token validation instead.
# ============================================================
# skip_jwt_bearer_tokens = true
# oidc_email_claim = "email"
# oidc_groups_claim = "groups"
```

**Line-by-line breakdown:**

| Configuration | Purpose | Notes |
|--------------|---------|-------|
| `provider = "openid-connect"` | Tells OAuth2-Proxy we're using OpenID Connect (OIDC) protocol | Keycloak supports OIDC, which extends OAuth2 with user identity info |
| `client_id = "oauth2-proxy-client"` | The client ID registered in Keycloak | Must exactly match the client created in `realm-config.json` |
| `client_secret = "..."` | Secret key for this client | Like a password — Keycloak uses this to verify OAuth2-Proxy's identity |
| `oidc_issuer_url = "http://keycloak:8080/..."` | Base URL for Keycloak's realm | OAuth2-Proxy fetches the JWKS (public keys) from `{issuer}/.well-known/openid-configuration` |
| `cookie_secret = "..."` | Encryption key for session cookies | Must be 16, 24, or 32 bytes. Change this in production! |
| `http_bind_address = ":4180"` | Port OAuth2-Proxy listens on | Nginx will make internal requests to this port |
| `email_domain = ["*"]` | Allow users from any email domain | In production, restrict to your org: `["yourcompany.com"]` |
| `set_authorization_header = true` | Forward the Authorization header to backend | The backend receives the original Bearer token for its own validation |

**Security note:** The `client_secret` here authenticates OAuth2-Proxy itself to Keycloak. It's different from the Bearer tokens that users send — those are validated using public key cryptography (JWKS).

---

## 10. Step 6 — Nginx Reverse Proxy

**What is a Reverse Proxy?** A reverse proxy sits in front of your backend servers and forwards client requests to them. Unlike a forward proxy (which represents clients), a reverse proxy represents servers.

**Why use Nginx as a reverse proxy?**
1. **Single entry point** - All traffic goes through one place (port 80), making security and monitoring easier
2. **Static file serving** - Nginx serves Angular files efficiently (faster than Node.js or ASP.NET)
3. **Request routing** - Routes `/api/*` to backend, everything else to Angular
4. **Token validation integration** - Uses `auth_request` to validate tokens before forwarding
5. **Performance** - Handles caching, compression, and thousands of concurrent connections

**The request flow through Nginx:**

```
User Request Flow:

┌─────────────────────────────────────────────────────────────┐
│  User navigates to: http://localhost/dashboard              │
└────────────────────┬────────────────────────────────────────┘
                     │
                     ▼
┌─────────────────────────────────────────────────────────────┐
│  Nginx checks: Does /dashboard match a specific location?   │
│  - /api/* ? No                                              │
│  - Static file (.js, .css)? No                             │
│  - Falls through to location / (catch-all)                  │
└────────────────────┬────────────────────────────────────────┘
                     │
                     ▼
┌─────────────────────────────────────────────────────────────┐
│  location / { try_files $uri /index.html; }                 │
│  - Try to find file at /usr/share/nginx/html/dashboard      │
│  - File doesn't exist → serve index.html instead           │
│  - Angular's router sees /dashboard and renders component   │
└─────────────────────────────────────────────────────────────┘

API Request Flow:

┌─────────────────────────────────────────────────────────────┐
│  Angular makes API call:                                    │
│  GET http://localhost/api/user/profile                      │
│  Authorization: Bearer eyJhbGciOiJSUzI1NiIs...              │
└────────────────────┬────────────────────────────────────────┘
                     │
                     ▼
┌─────────────────────────────────────────────────────────────┐
│  Nginx: location /api/ matches!                             │
│  Forward directly to ASP.NET Core backend                   │
└────────────────────┬────────────────────────────────────────┘
                     │
                     ▼
┌─────────────────────────────────────────────────────────────┐
│ Backend receives:                                           │
│ GET http://dotnet-backend:5000/api/user/profile            │
│ Authorization: Bearer (original token)                      │
│ Host: localhost                                             │
│ X-Real-IP: 172.18.0.1                                      │
└────────────────────┬────────────────────────────────────────┘
                     │
                     ▼
┌─────────────────────────────────────────────────────────────┐
│ ASP.NET Core JWT Validation:                                │
│ 1. Fetch JWKS from Keycloak (via RewriteJwksHandler)       │
│ 2. Verify token signature using public key                  │
│ 3. Validate issuer (localhost:8080 accepted)               │
│ 4. Extract claims and map roles                             │
└────────────────────┬────────────────────────────────────────┘
                     │
        ┌────────────┴────────────┐
        │                         │
        ▼                         ▼
   [Token Valid]            [Token Invalid]
        │                         │
        ▼                         ▼
┌──────────────┐         ┌──────────────────────┐
│ Return user  │         │ Return 401           │
│ profile data │         │ Unauthorized         │
└──────────────┘         └──────────────────────┘
```

Create `nginx/nginx.conf`:

```nginx
# ============================================================
# Nginx Configuration — Reverse Proxy
#
# Responsibilities:
#   1. Serve the Angular SPA (static files)
#   2. Validate Bearer tokens via OAuth2-Proxy (auth_request)
#   3. Forward validated API requests to ASP.NET Core backend
# ============================================================

events {
    worker_connections 1024;
}

http {
    include       /etc/nginx/mime.types;
    default_type  application/octet-stream;

    # Logging format
    log_format main '$remote_addr - $remote_user [$time_local] "$request" '
                    '$status $body_size "$http_referer" '
                    '"$http_user_agent"';

    access_log /var/log/nginx/access.log main;
    error_log  /var/log/nginx/error.log warn;

    # Performance settings
    sendfile on;
    keepalive_timeout 65;
    server_tokens off;   # Hide Nginx version in headers

    server {
        listen 80;
        server_name localhost;

        # Directory containing the Angular production build
        root /usr/share/nginx/html;
        index index.html;

        # ----------------------------------------------------------
        # Angular SPA — Catch-all Route
        #
        # For any URL that doesn't match a specific location block,
        # serve index.html. Angular's client-side router then handles
        # the URL and shows the correct page.
        # ----------------------------------------------------------
        location / {
            try_files $uri /index.html;
        }

        # Cache static assets aggressively (Angular hashes filenames)
        location ~* \.(css|js|png|jpg|jpeg|gif|ico|svg|woff|woff2|ttf)$ {
            expires 1y;
            add_header Cache-Control "public, immutable";
        }

        # ----------------------------------------------------------
        # API Routes — Protected by ASP.NET Core JWT Validation
        #
        # The backend validates Bearer tokens directly against Keycloak.
        # This is secure: tokens are cryptographically verified using
        # Keycloak's public keys (JWKS).
        #
        # Note: We bypass OAuth2-Proxy for API routes because of a
        # hostname mismatch issue: Keycloak advertises "localhost:8080"
        # in tokens, but OAuth2-Proxy runs inside Docker where localhost
        # doesn't reach Keycloak. The backend handles this with a custom
        # HTTP handler that rewrites URLs (see Program.cs).
        # ----------------------------------------------------------
        location /api/ {
            proxy_pass http://dotnet-backend:5000;
            proxy_set_header Authorization $http_authorization;
            proxy_set_header Host $host;
            proxy_set_header X-Real-IP $remote_addr;
            proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
            proxy_set_header X-Forwarded-Proto $scheme;
        }
    }
}
```

**Detailed Nginx Configuration Breakdown:**

### Core Directives Explained

| Directive | Purpose | Why It Matters |
|-----------|---------|----------------|
| `events { worker_connections 1024; }` | Max simultaneous connections per worker process | 1024 is good for development. Production might use 4096+ |
| `include /etc/nginx/mime.types;` | Maps file extensions to content types | Ensures `.js` files are served as `application/javascript`, not plain text |
| `default_type application/octet-stream;` | Fallback content type for unknown files | Browser treats them as downloadable files |
| `sendfile on;` | Use OS-level file sending (bypass user space) | Dramatically improves performance for static files |
| `server_tokens off;` | Hide Nginx version in HTTP headers | Security best practice — don't leak version info to attackers |

### Location Blocks — How Nginx Routes Requests

**1. `location / { try_files $uri /index.html; }`**

This is the **SPA fallback pattern** — critical for Angular routing to work:

```
Request: GET /dashboard
1. Nginx looks for file: /usr/share/nginx/html/dashboard → Not found
2. Falls back to: /usr/share/nginx/html/index.html → Found! Serve this
3. Browser loads index.html → Angular boots → Angular router sees /dashboard → Renders DashboardComponent
```

**Without this:** Navigating directly to `/dashboard` would return 404. Angular routing only works if `index.html` is served for all non-file routes.

**2. `location ~* \.(css|js|png|...)$ { expires 1y; }`**

This matches **static asset files** using a regex (`~*` means case-insensitive):

```
Request: GET /main-2FXKYS2T.js
1. Matches the regex (ends with .js)
2. Nginx adds headers:
   Cache-Control: public, immutable
   Expires: [1 year from now]
3. Browser caches the file for 1 year
```

**Why 1 year?** Angular uses content hashing — `main-2FXKYS2T.js` will never change. If the code changes, Angular generates a new filename like `main-ABC123XY.js`. This allows aggressive caching without stale content issues.

**3. `location /api/ { proxy_pass http://dotnet-backend:5000; }`**

The **API route** — forwards requests directly to the backend:

```nginx
location /api/ {
    proxy_pass http://dotnet-backend:5000;
    proxy_set_header Authorization $http_authorization;  # Forward the Bearer token
    proxy_set_header Host $host;
    proxy_set_header X-Real-IP $remote_addr;
}
```

**Why no OAuth2-Proxy?** In this architecture, token validation is handled entirely by the ASP.NET Core backend. This is because:
- Keycloak advertises `localhost:8080` URLs in tokens (for browser access)
- OAuth2-Proxy runs inside Docker where `localhost` doesn't reach Keycloak
- The backend uses a custom `RewriteJwksHandler` to solve this hostname mismatch

**Security is maintained:** The backend performs full JWT validation:
1. Fetches Keycloak's public keys (JWKS) via the rewriting handler
2. Verifies the token's cryptographic signature
3. Validates the issuer and expiration
4. Returns 401 if the token is invalid

**Key point:** This is a single-layer validation approach. For production environments with consistent hostnames, you might add OAuth2-Proxy as an additional layer (defense-in-depth).

### Proxy Headers Explained

When Nginx forwards requests to the backend, it adds these headers:

| Header | Value | Purpose |
|--------|-------|---------|
| `Authorization` | `$http_authorization` | Forwards the original Bearer token so the backend can validate it again (defense-in-depth) |
| `Host` | `$host` | Tells the backend what domain was requested (e.g., `localhost`) |
| `X-Real-IP` | `$remote_addr` | The actual client's IP address (important for rate limiting, logging) |
| `X-Forwarded-For` | `$proxy_add_x_forwarded_for` | Chain of proxy IPs the request passed through |
| `X-Forwarded-Proto` | `$scheme` | Whether the original request was `http` or `https` (important for redirect logic) |

**Why does the backend need these?**
- **Logging:** Record the real client IP, not Nginx's internal IP
- **Security:** Validate the token again (don't trust the proxy alone)
- **Application logic:** Detect if behind HTTPS for redirect URLs, CORS, etc.

---

## 11. Step 7 — Docker Compose (Orchestration)

Docker Compose ties all five services together. Each service runs in its own container, but they share a private network so they can communicate with each other.

Create `docker-compose.yml` at the project root:

```yaml
version: '3.8'

# ============================================================
# Tutorial Auth — Full Stack
#
# Services:
#   keycloak-db    → PostgreSQL (Keycloak's data store)
#   keycloak       → Identity Provider
#   nginx          → Reverse Proxy (entry point)
#   oauth2-proxy   → Token Validation
#   dotnet-backend → ASP.NET Core API
#
# Prerequisites:
#   cd angular-app && npm install && ng build --configuration production
#
# Start:
#   docker compose up -d
#
# Stop:
#   docker compose down
# ============================================================

services:

  # ============================================================
  # Keycloak Database (PostgreSQL)
  # Stores all realm data: users, roles, groups, clients, tokens
  # ============================================================
  keycloak-db:
    image: postgres:16-alpine
    container_name: tutorial-keycloak-db
    environment:
      POSTGRES_DB: keycloak
      POSTGRES_USER: keycloak
      POSTGRES_PASSWORD: ${KC_DB_PASSWORD}
    volumes:
      - keycloak-db-data:/var/lib/postgresql/data
    networks:
      - tutorial-network
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U keycloak -d keycloak"]
      interval: 5s
      timeout: 5s
      retries: 10

  # ============================================================
  # Keycloak — Identity Provider
  #
  # On first startup:
  #   - Reads realm-config.json and creates the realm, clients,
  #     roles, groups, and test users automatically
  #   - Mounts the custom login theme
  #
  # The KC_FEATURES=organizations flag enables the Organizations
  # feature needed for multi-tenant user management.
  # ============================================================
  keycloak:
    image: quay.io/keycloak/keycloak:26.0
    container_name: tutorial-keycloak
    environment:
      KC_DB: postgres
      KC_DB_URL: jdbc:postgresql://keycloak-db:5432/keycloak
      KC_DB_USERNAME: keycloak
      KC_DB_PASSWORD: ${KC_DB_PASSWORD}

      KEYCLOAK_ADMIN: ${KEYCLOAK_ADMIN}
      KEYCLOAK_ADMIN_PASSWORD: ${KEYCLOAK_ADMIN_PASSWORD}

      KC_HOSTNAME: localhost
      KC_HOSTNAME_PORT: 8080
      KC_HTTP_ENABLED: "true"

      # Enable Organizations feature (Keycloak 26)
      KC_FEATURES: organizations
    ports:
      - "8080:8080"        # Admin console access
    volumes:
      # Custom login theme
      - ./keycloak/themes/my-custom-theme:/opt/keycloak/themes/my-custom-theme:ro
      # Realm configuration (auto-imported on first startup)
      - ./keycloak/realm-config.json:/opt/keycloak/data/import/realm-config.json:ro
    command: start-dev --import-realm
    depends_on:
      keycloak-db:
        condition: service_healthy
    networks:
      - tutorial-network

  # ============================================================
  # Nginx — Reverse Proxy
  #
  # Entry point for all browser traffic.
  # Serves Angular static files and routes /api/* through
  # OAuth2-Proxy before forwarding to the backend.
  #
  # PREREQUISITE: Run "ng build --configuration production"
  # inside angular-app/ before starting this service.
  # ============================================================
  nginx:
    image: nginx:1.27-alpine
    container_name: tutorial-nginx
    ports:
      - "80:80"            # Main application port
    volumes:
      - ./nginx/nginx.conf:/etc/nginx/nginx.conf:ro
      - ./angular-app/dist/angular-app/browser:/usr/share/nginx/html:ro
    depends_on:
      - oauth2-proxy
      - dotnet-backend
    networks:
      - tutorial-network

  # ============================================================
  # OAuth2-Proxy — Token Validation Middleware
  #
  # Validates Bearer tokens against Keycloak's JWKS endpoint.
  # Used by Nginx's auth_request directive to protect /api/* routes.
  # ============================================================
  oauth2-proxy:
    image: quay.io/oauth2-proxy/oauth2-proxy:v7.6.0
    container_name: tutorial-oauth2-proxy
    ports:
      - "4180:4180"        # Direct access for debugging
    volumes:
      - ./oauth2-proxy/oauth2-proxy.cfg:/etc/oauth2-proxy/oauth2-proxy.cfg:ro
    command: ["/oauth2-proxy", "--config=/etc/oauth2-proxy/oauth2-proxy.cfg"]
    depends_on:
      - keycloak
    networks:
      - tutorial-network

  # ============================================================
  # ASP.NET Core — Backend API
  #
  # Protected endpoints that:
  #   1. Validate the JWT token independently (defense-in-depth)
  #   2. Extract user claims (name, email, roles, groups)
  #   3. Return user data to the Angular frontend
  # ============================================================
  dotnet-backend:
    build:
      context: ./dotnet-backend/MyApi
      dockerfile: Dockerfile
    container_name: tutorial-dotnet-backend
    environment:
      Keycloak__Authority: "http://keycloak:8080/realms/tutorial-realm"
      ASPNETCORE_URLS: "http://0.0.0.0:5000"
    ports:
      - "5000:5000"        # Direct access for debugging
    depends_on:
      - keycloak
    networks:
      - tutorial-network

# ============================================================
# Network: All containers communicate on this private network
# ============================================================
networks:
  tutorial-network:
    driver: bridge

# ============================================================
# Volume: Persistent storage for Keycloak's PostgreSQL database
# ============================================================
volumes:
  keycloak-db-data:
    driver: local
```

Create `.env` at the project root:

> Docker Compose **automatically reads** a `.env` file in the same directory as `docker-compose.yml`. Variables defined here are substituted into the compose file wherever `${VARIABLE_NAME}` appears. This keeps secrets out of the compose file itself.

```env
# ============================================================
# Environment Variables — Tutorial Auth Stack
# Docker Compose reads this file automatically.
# ============================================================
# WARNING: Change all secrets before deploying to production!
# ============================================================

# Keycloak admin credentials
KEYCLOAK_ADMIN=admin
KEYCLOAK_ADMIN_PASSWORD=admin123

# PostgreSQL password for Keycloak's database
KC_DB_PASSWORD=keycloak-db-password

# OAuth2-Proxy client secret (must match Keycloak client configuration)
OAUTH2_PROXY_CLIENT_SECRET=oauth2-proxy-secret-change-in-production
```

---

## 12. Step 8 — Build, Configure and Run

### 12.1 Build Angular for Production

The Angular app must be built into static files before Nginx can serve it.

```bash
cd angular-app

# Install dependencies
npm install

# Build for production (output goes to dist/angular-app/browser/)
ng build --configuration production
```

Verify the build succeeded:

```bash
ls dist/angular-app/browser/
# You should see: index.html, main.*.js, styles.*.css, etc.
```

---

### 12.2 Start All Services

From the project root (where `docker-compose.yml` lives):

```bash
# Start all 5 services in the background
docker compose up -d

# Check that all containers are running
docker compose ps
```

Expected output:

```
NAME                        STATUS          PORTS
tutorial-keycloak-db        running         5432/tcp
tutorial-keycloak           running         0.0.0.0:8080->8080/tcp
tutorial-nginx              running         0.0.0.0:80->80/tcp
tutorial-oauth2-proxy       running         0.0.0.0:4180->4180/tcp
tutorial-dotnet-backend     running         0.0.0.0:5000->5000/tcp
```

Wait for Keycloak to finish starting (it takes 15-30 seconds). You can check:

```bash
# Watch Keycloak logs until you see "Keycloak has been started"
docker compose logs -f keycloak | grep -i "started"
```

---

### 12.3 Configure Keycloak (Groups Mapper + Organization)

After Keycloak starts, the realm and users are auto-imported. Now we need to manually configure two things through the admin console:

#### A. Add the Groups Token Mapper

By default, Keycloak does **not** include user groups in the JWT token. We need to add a protocol mapper to the `angular-app` client.

1. Open `http://localhost:8080` in your browser
2. Log in with: `admin` / `admin123`
3. Navigate to: **tutorial-realm** → **Clients** → **angular-app** → **Mappers** tab
4. Click **"Add mapper"**
5. Fill in the form:

| Field | Value |
|---|---|
| **Mapper Type** | Group Membership |
| **Name** | groups |
| **Token Claim Name** | groups |
| **Add to ID token** | ON |
| **Add to Access token** | ON |
| **Add to userinfo** | ON |
| **Full group path** | OFF (shows just group names, not full paths) |

6. Click **Save**

> After this, when a user logs in, their token will contain a `"groups": ["Developers", "Managers"]` claim.

#### B. Create an Organization

Organizations are a Keycloak feature for multi-tenant user management.

1. In the Keycloak admin console, navigate to **Organizations** (left sidebar)
2. Click **"Create organization"**
3. Fill in:

| Field | Value |
|---|---|
| **Name** | Acme Corp |
| **Description** | Tutorial organization for demonstrating Keycloak's multi-tenancy feature |

4. Click **Save**

5. Now add a member:
   - Click on **"Acme Corp"** in the organizations list
   - Go to the **Members** tab
   - Click **"Add member"**
   - Search for and select **testuser**
   - Click **Add**

> The user `testuser` (John Doe) is now a member of both the **Developers** group and the **Acme Corp** organization.

---

### 12.4 Test the Complete Flow

1. **Open your browser** and navigate to `http://localhost`

2. **You should see the custom Keycloak login page** with:
   - The branded logo (SVG hexagon icon)
   - "Tutorial Auth" title
   - Username and password fields with icons
   - A "Sign In" button with gradient styling

3. **Log in with the test user:**
   - Username: `testuser`
   - Password: `Password123!`

4. **After login, you are redirected to the dashboard** showing:
   - **Name:** John Doe
   - **Email:** testuser@tutorial.com
   - **Roles:** `developer`, `viewer`
   - **Groups:** `Developers` (if the mapper was configured correctly)

5. **Click "Get Profile from Backend"** — This calls the ASP.NET Core API. You should see the same user data, confirming the token traveled through:
   - Angular → Nginx → OAuth2-Proxy (validation) → ASP.NET Core (validation + extraction)

6. **Click "Test Admin Endpoint"** — Since `testuser` does NOT have the `admin` role, you should see:
   > "Access Denied: You do not have the 'admin' role required for this endpoint."

7. **Log out** and log back in as `adminuser` / `Password123!` to see:
   - All roles: `admin`, `manager`, `developer`
   - Groups: `Developers`, `Managers`
   - The admin endpoint now succeeds with a congratulations message

8. **Check the Raw Token Claims** card on the dashboard to see every claim Keycloak put in the token — this is invaluable for debugging authentication issues.

---

## 13. Troubleshooting Guide

| Problem | Likely Cause | Solution |
|---|---|---|
| **Login page shows Keycloak's default theme, not custom** | Theme not mounted or wrong name | Verify the volume mount path in docker-compose matches the theme directory name. Restart Keycloak. |
| **"Roles" shows "No roles assigned"** | Missing protocol mapper for roles | Add `realm-roles` protocol mapper to `angular-app` client in `realm-config.json`. See Section 13.1.H. |
| **"Groups" section is empty on dashboard** | Missing protocol mapper for groups | Add `groups` protocol mapper to `angular-app` client in `realm-config.json`. See Section 13.1.H. |
| **API calls return 401 with `Bearer [object Promise]`** | Interceptor not awaiting getToken() | Fix `auth.interceptor.ts` to wrap `getToken()` with `from()`. See Section 13.1.H. |
| **OAuth2-Proxy: "connection refused" to localhost:8080** | Docker hostname mismatch | OAuth2-Proxy can't reach `localhost` from inside Docker. Use backend JWT validation instead. See Section 13.1.H. |
| **Backend 401 with JWKS fetch failure** | Backend can't fetch Keycloak's public keys | Add `RewriteJwksHandler` to `Program.cs` to rewrite localhost URLs. See Section 13.1.H. |
| **Angular shows blank page** | Build output not found by Nginx | Ensure you ran `ng build --configuration production` and the `dist/angular-app/browser/` directory exists. |
| **"Keycloak initialization failed"** | Angular cannot reach Keycloak | Verify Keycloak is running on port 8080. Check browser console for CORS errors. |
| **Backend returns 500** | JWT validation failure in ASP.NET Core | Check `appsettings.json` Authority URL matches Keycloak's realm URL. Look at backend logs: `docker compose logs dotnet-backend` |
| **Realm import failed** | Invalid JSON in realm-config.json | Check Keycloak logs: `docker compose logs keycloak`. Validate JSON syntax. |
| **OAuth2-Proxy returns 401 for all requests** | Cookie secret format issue or client secret mismatch | Verify `cookie_secret` is exactly 16, 24, or 32 characters. Verify `client_secret` matches Keycloak's `oauth2-proxy-client` secret. |

**Useful debugging commands:**

```bash
# View Keycloak logs
docker compose logs -f keycloak

# View backend logs
docker compose logs -f dotnet-backend

# View Nginx logs
docker compose logs -f nginx

# View OAuth2-Proxy logs
docker compose logs -f oauth2-proxy

# Access a running container's shell
docker exec -it tutorial-keycloak bash

# Test if backend is reachable from Nginx's network
docker exec tutorial-nginx wget -qO- http://dotnet-backend:5000/api/user/profile
```

---

## 13.1. Configuration Updates & Fixes (Angular 19 / Keycloak 26)

This section documents important configuration updates and fixes needed when using the latest versions of Angular 19 and Keycloak 26. These fixes address compatibility issues and deprecated configurations.

### A. Angular Configuration Fixes

#### 1. Disable SSR (Server-Side Rendering)

**Issue:** Keycloak-js requires browser APIs that aren't available during SSR, causing initialization failures.

**Fix in `angular.json`:** Remove SSR configuration from the build options:

```json
{
  "architect": {
    "build": {
      "options": {
        "scripts": []
        // Remove these lines:
        // "server": "src/main.server.ts",
        // "outputMode": "server",
        // "ssr": { "entry": "src/server.ts" }
      }
    }
  }
}
```

**Fix in `src/app/app.config.ts`:** Remove hydration provider:

```typescript
// Remove this import:
// import { provideClientHydration, withEventReplay } from '@angular/platform-browser';

export const appConfig: ApplicationConfig = {
  providers: [
    provideZoneChangeDetection({ eventCoalescing: true }),
    provideRouter(routes)
    // Remove: provideClientHydration(withEventReplay())
  ]
};
```

#### 2. Include Assets in Build

**Issue:** Angular 19 only copies files from `public/` by default, but `silent-check-sso.html` is in `src/assets/`.

**Fix in `angular.json`:**

```json
"assets": [
  {
    "glob": "**/*",
    "input": "public"
  },
  {
    "glob": "**/*",
    "input": "src/assets",
    "output": "assets"
  }
],
```

#### 3. Handle Keycloak-js CommonJS Module

**Issue:** Keycloak-js is a CommonJS module that doesn't bundle correctly with Angular's ESM build system.

**Solution: Load from CDN** in `src/index.html`:

```html
<head>
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <link rel="icon" type="image/x-icon" href="favicon.ico">
  <script src="https://cdn.jsdelivr.net/npm/keycloak-js@26.0.0/dist/keycloak.min.js"></script>
</head>
```

**Update `angular.json`:**

```json
"allowedCommonJsDependencies": [
  "keycloak-js"
]
```

**Remove from `package.json`:**

```json
{
  "dependencies": {
    "keycloak-angular": "^16.0.0"
    // Remove: "keycloak-js": "^26.0.0"
  }
}
```

**Create `src/typings.d.ts`:**

```typescript
declare global {
  interface Window {
    Keycloak: any;
  }
}

export {};
```

#### 4. Fix App Initialization

**Issue:** Keycloak needs to initialize before Angular app starts.

**Fix in `src/app/app.config.ts`:**

```typescript
import { ApplicationConfig, provideZoneChangeDetection, APP_INITIALIZER } from '@angular/core';
import { provideRouter } from '@angular/router';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { KeycloakService } from 'keycloak-angular';
import { environment } from '../environments/environment';
import { routes } from './app.routes';
import { authInterceptor } from './interceptors/auth.interceptor';

function initializeKeycloak(keycloak: KeycloakService) {
  return () => keycloak.init({
    config: {
      url: environment.keycloak.url,
      realm: environment.keycloak.realm,
      clientId: environment.keycloak.clientId
    },
    initOptions: {
      onLoad: 'check-sso',
      checkLoginIframe: false
    }
  });
}

export const appConfig: ApplicationConfig = {
  providers: [
    provideZoneChangeDetection({ eventCoalescing: true }),
    provideRouter(routes),
    provideHttpClient(withInterceptors([authInterceptor])),
    KeycloakService,
    {
      provide: APP_INITIALIZER,
      useFactory: initializeKeycloak,
      multi: true,
      deps: [KeycloakService]
    }
  ]
};
```

**Update `src/main.ts`:**

```typescript
import { bootstrapApplication } from '@angular/platform-browser';
import { appConfig } from './app/app.config';
import { AppComponent } from './app/app.component';

bootstrapApplication(AppComponent, appConfig)
  .catch((err) => console.error(err));
```

### B. Keycloak Configuration Fixes

#### 1. Realm Configuration (`keycloak/realm-config.json`)

**Deprecated Fields - Update these:**

```json
{
  "rememberMe": true,  // Changed from "rememberMeAllowed"

  // Remove these deprecated fields entirely:
  // "bruteForceDetectionEnabled": true,
  // "loginMaximumDuration": 3600,
  // "maxLoginAttempts": 5,
  // "minimumInterval": 60,
  // "waitIncrementSeconds": 120,
  // "maxTimeIncrementSeconds": 900

  "clients": [
    {
      "clientId": "angular-app",
      "publicClient": true,  // Changed from "clientType": "public"
      // ...
    },
    {
      "clientId": "dotnet-api",
      "publicClient": false,  // Changed from "clientType": "confidential"
      // ...
    }
  ]
}
```

**Note:** Brute force protection settings are now configured via the Keycloak Admin Console under **Realm Settings → Security Defenses → Brute Force Detection**.

#### 2. Docker Compose Keycloak Configuration

**Fix in `docker-compose.yml`:**

```yaml
keycloak:
  image: quay.io/keycloak/keycloak:26.0
  environment:
    KC_HOSTNAME: localhost
    KC_HTTP_ENABLED: "true"
    KC_HOSTNAME_STRICT: "false"
    KC_FEATURES: organization  # Changed from "organizations" (singular!)
```

**Remove deprecated `version` field** from the top of `docker-compose.yml`:

```yaml
# Remove this line:
# version: '3.8'

services:
  # ...
```

### C. OAuth2-Proxy Configuration Fixes

**Fix in `oauth2-proxy/oauth2-proxy.cfg`:**

```ini
# Updated property names for v7.6.0
provider = "oidc"  # Changed from "openid-connect"

http_address = ":4180"  # Changed from "http_bind_address"

email_domains = ["*"]  # Changed from "email_domain"

# Remove this deprecated field:
# set_xauthority = true

# Add this for dev (allows hostname mismatch between Docker internal/external)
insecure_oidc_skip_issuer_verification = true
```

### D. Nginx Configuration Fixes

**Fix in `nginx/nginx.conf`:**

```nginx
log_format main '$remote_addr - $remote_user [$time_local] "$request" '
                '$status $body_bytes_sent "$http_referer" '  # Changed from $body_size
                '"$http_user_agent"';
```

### E. Docker Compose Path Corrections

**Fix in `docker-compose.yml`:**

If your Angular directory is named `app-angular` instead of `angular-app`, update:

```yaml
nginx:
  volumes:
    - ./nginx/nginx.conf:/etc/nginx/nginx.conf:ro
    - ./app-angular/dist/app-angular/browser:/usr/share/nginx/html:ro  # Updated path
```

**Dockerfile location:** Ensure the Dockerfile is in `dotnet-backend/MyApi/Dockerfile`, not `dotnet-backend/Dockerfile`:

```yaml
dotnet-backend:
  build:
    context: ./dotnet-backend/MyApi
    dockerfile: Dockerfile
```

### F. Build Commands

After making these changes, rebuild the Angular app:

```bash
cd app-angular
npm install
ng build --configuration production
```

Then restart all services:

```bash
docker compose down
docker compose up -d
```

### G. Common Error Messages After Update

| Error | Cause | Solution |
|---|---|---|
| `Keycloak is not a function` | keycloak-js not loaded from CDN | Check that `<script>` tag is in `index.html` before `</head>` |
| `unknown provider type: openid-connect` | OAuth2-Proxy v7+ uses "oidc" | Change `provider = "oidc"` in oauth2-proxy.cfg |
| `bruteForceDetectionEnabled not recognized` | Field deprecated in Keycloak 26 | Remove from realm-config.json |
| `clientType not recognized` | Field deprecated in Keycloak 26 | Replace with `publicClient: true/false` |
| `organizations is an unrecognized feature` | Typo in feature name | Change to `organization` (singular) |
| `unknown "body_size" variable` | Invalid nginx variable | Change to `$body_bytes_sent` |
| `rewrite or internal redirection cycle` | Build output path mismatch | Verify nginx volume mount points to correct dist directory |

### H. Authentication Flow Fixes

These fixes address critical issues with token validation in the Docker environment.

#### 1. Protocol Mappers for ID Token (`realm-config.json`)

**Issue:** By default, Keycloak doesn't include `realm_access.roles` or `groups` in the ID token. The Angular frontend reads claims from the ID token, resulting in "No roles assigned" and "No groups in token".

**Fix:** Add protocol mappers to the `angular-app` client:

```json
{
  "clientId": "angular-app",
  "protocolMappers": [
    {
      "name": "realm-roles",
      "protocol": "openid-connect",
      "protocolMapper": "oidc-usermodel-realm-role-mapper",
      "config": {
        "multivalued": "true",
        "id.token.claim": "true",
        "access.token.claim": "true",
        "claim.name": "realm_access.roles",
        "jsonType.label": "String"
      }
    },
    {
      "name": "groups",
      "protocol": "openid-connect",
      "protocolMapper": "oidc-group-membership-mapper",
      "config": {
        "full.path": "false",
        "id.token.claim": "true",
        "access.token.claim": "true",
        "claim.name": "groups"
      }
    }
  ]
}
```

#### 2. HTTP Interceptor Promise Fix (`auth.interceptor.ts`)

**Issue:** `keycloakService.getToken()` returns a Promise in keycloak-angular, but the original code used it synchronously, resulting in `Authorization: Bearer [object Promise]`.

**Fix:** Chain the Promise with `switchMap`:

```typescript
return from(keycloakService.updateToken(30)).pipe(
  switchMap(() => from(keycloakService.getToken())),  // <-- Added from() wrapper
  switchMap((token) => {
    const authReq = req.clone({
      setHeaders: { 'Authorization': `Bearer ${token}` }
    });
    return next(authReq);
  })
);
```

#### 3. Backend JWT Validation with URL Rewriting (`Program.cs`)

**Issue:** Keycloak advertises `localhost:8080` URLs in its OIDC metadata (for browser access), but the ASP.NET Core backend runs inside Docker where `localhost` doesn't reach Keycloak. Token validation fails when trying to fetch JWKS keys.

**Fix:** Add a custom HTTP handler that rewrites localhost URLs to internal Docker URLs:

```csharp
options.BackchannelHttpHandler = new RewriteJwksHandler(keycloakInternalAuthority);

// At the end of Program.cs:
public class RewriteJwksHandler : HttpClientHandler
{
    private readonly string _internalAuthority;

    public RewriteJwksHandler(string internalAuthority)
    {
        _internalAuthority = internalAuthority;
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri?.Host == "localhost" && request.RequestUri.Port == 8080)
        {
            var internalUri = new Uri(_internalAuthority);
            request.RequestUri = new UriBuilder(request.RequestUri)
            {
                Host = internalUri.Host,
                Port = internalUri.Port
            }.Uri;
        }
        return base.SendAsync(request, cancellationToken);
    }
}
```

#### 4. Simplified Nginx Configuration

**Issue:** OAuth2-Proxy has the same localhost/Docker hostname mismatch problem when validating Bearer tokens.

**Fix:** Bypass OAuth2-Proxy for API routes and let the backend handle JWT validation:

```nginx
# Instead of auth_request to OAuth2-Proxy:
location /api/ {
    proxy_pass http://dotnet-backend:5000;
    proxy_set_header Authorization $http_authorization;
    proxy_set_header Host $host;
    proxy_set_header X-Real-IP $remote_addr;
    proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
    proxy_set_header X-Forwarded-Proto $scheme;
}
```

This is still secure because the backend performs full JWT validation using Keycloak's JWKS keys.

---

## 14. Production Considerations

This tutorial is optimized for learning. Before deploying to production, address the following:

### Security

| Item | Action |
|---|---|
| **HTTPS everywhere** | Use TLS certificates. Set `KC_HTTPS_ENABLED=true` on Keycloak. Configure Nginx with SSL. |
| **Change all secrets** | Replace all passwords, client secrets, and the OAuth2-Proxy cookie secret with strong, randomly generated values. |
| **Restrict email domains** | In OAuth2-Proxy config, change `email_domain = ["*"]` to your organization's domain. |
| **Disable registration** | Set `"registrationAllowed": false` in the realm config for production. |
| **Token lifetimes** | Shorten `accessTokenLifespan` (e.g., 300 seconds) and use refresh tokens for longer sessions. |
| **Brute force protection** | Already enabled in the config, but tune `maxLoginAttempts` and `waitIncrementSeconds` for your needs. |

### Infrastructure

| Item | Action |
|---|---|
| **Database** | Use a managed PostgreSQL service (e.g., AWS RDS, Azure Database) instead of a container. |
| **Keycloak clustering** | Run multiple Keycloak instances behind a load balancer for high availability. |
| **Nginx** | Consider using a managed load balancer (AWS ALB, etc.) or API gateway in front of Nginx. |
| **Logging** | Centralize logs with ELK Stack or similar. Enable structured logging in ASP.NET Core. |
| **Monitoring** | Add health checks to all services. Monitor token validation latency. |

### Architecture

| Item | Action |
|---|---|
| **Separate domains** | Run Keycloak on a dedicated subdomain (e.g., `auth.yourdomain.com`). |
| **CSP headers** | Add Content Security Policy headers via Nginx to prevent XSS attacks. |
| **Rate limiting** | Add rate limiting to API routes via Nginx or a dedicated API gateway. |
| **Token rotation** | Enable refresh token rotation in Keycloak for better security. |

---

*This tutorial was designed to teach modern web authentication concepts using real, production-grade tools. Each component (Keycloak, OAuth2-Proxy, Nginx, Angular, ASP.NET Core) is widely used in enterprise environments.*
