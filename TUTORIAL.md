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

---

## 2. Architecture Overview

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
│  │  Serve Angular   │      │  1. auth_request → OAuth2-Proxy │    │
│  │  static files    │      │  2. Valid? → forward to backend  │    │
│  └──────────────────┘      │  3. Invalid? → return 401       │    │
│                             └─────────────────────────────────┘    │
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

### Request Flow (Step by Step)

1. **User visits** `http://localhost` — Nginx serves the Angular application.
2. **Angular checks SSO** — It silently asks Keycloak "is this user already logged in?" using an iframe-free check.
3. **Not logged in?** — Angular redirects the user to Keycloak's custom login page.
4. **User enters credentials** — Keycloak validates them, creates JWT tokens, and redirects back to Angular.
5. **Angular decodes the ID token** — It extracts `name`, `email`, `roles`, and `groups` directly from the token.
6. **User clicks "Get Profile from Backend"** — Angular sends `GET /api/user/profile` with the Bearer token in the `Authorization` header.
7. **Nginx receives the API request** — It delegates auth validation to OAuth2-Proxy via `auth_request`.
8. **OAuth2-Proxy validates the token** — It checks the signature against Keycloak's public keys (JWKS endpoint).
9. **Token is valid** — Nginx forwards the request (with the Bearer token) to the ASP.NET Core backend.
10. **ASP.NET Core validates the token again** (defense-in-depth) — It extracts user claims and returns the profile.
11. **Angular displays the backend response** — Proving the token traveled the full stack successfully.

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

### 7.1 Environment Configuration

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
    return from(keycloakService.updateToken(30)).pipe(
      switchMap(() => {
        const token = keycloakService.getToken();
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

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------
// JWT Bearer Authentication
//
// This tells ASP.NET Core to look for an "Authorization: Bearer <token>"
// header on every request. It then validates the token by:
//   1. Fetching Keycloak's public keys from the well-known endpoint
//   2. Verifying the token's cryptographic signature
//   3. Checking the issuer and expiration
// ---------------------------------------------------------------
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        // Keycloak's realm URL. ASP.NET Core will automatically fetch
        // signing keys from: {Authority}/.well-known/openid-configuration
        options.Authority = builder.Configuration["Keycloak:Authority"];

        // Only disable HTTPS for local development!
        options.RequireHttpsMetadata = false;

        options.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuers = new[] { builder.Configuration["Keycloak:Authority"] },

            // Keycloak tokens may not include an 'aud' claim by default
            ValidateAudience = false,

            ValidateSigningKey = true,
            ValidateExpirationTime = true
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

OAuth2-Proxy acts as a **token validator** between Nginx and your backend. When Nginx receives an API request, it asks OAuth2-Proxy: "Is this Bearer token valid?" OAuth2-Proxy checks the token's signature against Keycloak's public keys (JWKS endpoint). If valid, it returns HTTP 200; otherwise, HTTP 401.

Create `oauth2-proxy/oauth2-proxy.cfg`:

```ini
# ============================================================
# OAuth2-Proxy Configuration
#
# Role: Validate Bearer tokens against Keycloak before
#       allowing requests to reach the ASP.NET Core backend.
#
# Used by Nginx via auth_request directive.
# ============================================================

# Identity provider type
provider = "openid-connect"

# Client credentials (must match the oauth2-proxy-client in Keycloak)
# Set the secret via the OAUTH2_PROXY_CLIENT_SECRET environment variable
# or hardcode it here for quick local testing.
client_id     = "oauth2-proxy-client"
client_secret = "oauth2-proxy-secret-change-in-production"

# Keycloak realm URL — OAuth2-Proxy fetches JWKS from here
oidc_issuer_url = "http://keycloak:8080/realms/tutorial-realm"

# Cookie secret for session encryption.
# Must be exactly 16, 24, or 32 bytes.
# CHANGE THIS for production — it protects session cookies.
cookie_secret = "this-is-a-32-char-secret-key!!!!"

# Port to listen on
http_bind_address = ":4180"

# Accept users from any email domain.
# In production, restrict this to your organization's domain.
email_domain = ["*"]

# Forward authentication headers to upstream
set_xauthority = true
set_authorization_header = true
```

---

## 10. Step 6 — Nginx Reverse Proxy

Nginx is the **single entry point** for all HTTP traffic. It serves the Angular app and routes API requests through OAuth2-Proxy for token validation.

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
        # API Routes — Protected by OAuth2-Proxy
        #
        # Every request to /api/* goes through this flow:
        #   1. auth_request sends the request to /_oauth2_auth
        #   2. OAuth2-Proxy validates the Bearer token
        #   3. If 200 (valid): forward to ASP.NET Core backend
        #   4. If 401 (invalid): return error to client
        # ----------------------------------------------------------
        location /api/ {
            # Step 1: Validate the Bearer token via OAuth2-Proxy
            auth_request /_oauth2_auth;

            # Step 2: If validation fails, use our custom error handler
            error_page 401 = @oauth2_failed;

            # Step 3: Forward the request to the ASP.NET Core backend.
            # We also pass the Authorization header so the backend can
            # perform its own token validation (defense-in-depth).
            proxy_pass http://dotnet-backend:5000;
            proxy_set_header Authorization $http_authorization;
            proxy_set_header Host $host;
            proxy_set_header X-Real-IP $remote_addr;
            proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
            proxy_set_header X-Forwarded-Proto $scheme;
        }

        # ----------------------------------------------------------
        # Internal Auth Validation Endpoint
        #
        # "internal" means this location CANNOT be accessed directly
        # from outside — only from auth_request directives above.
        #
        # It proxies to OAuth2-Proxy's /oauth2/auth endpoint, which
        # validates the Bearer token and returns 200 or 401.
        # ----------------------------------------------------------
        location = /_oauth2_auth {
            internal;

            proxy_pass http://oauth2-proxy:4180/oauth2/auth;

            # Don't send any request body to the auth endpoint
            proxy_set_header Content-Length "";

            # Tell OAuth2-Proxy which URI the original request was for
            proxy_set_header X-Original-URI $request_uri;

            # CRITICAL: Forward the Authorization header so OAuth2-Proxy
            # can extract and validate the Bearer token
            proxy_pass_header Authorization;
        }

        # ----------------------------------------------------------
        # Auth Failure Handler
        # Returns a clean JSON error instead of an HTML page
        # ----------------------------------------------------------
        location @oauth2_failed {
            default_type application/json;
            add_header Content-Type "application/json" always;
            return 401 '{"error":"Unauthorized","message":"A valid Bearer token is required."}';
        }
    }
}
```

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
| **"Groups" section is empty on dashboard** | Groups mapper not configured | Follow Step 8.3.A to add the Group Membership mapper to the `angular-app` client. Log out and back in so a new token is issued. |
| **API calls return 401 Unauthorized** | OAuth2-Proxy cannot validate the token | Check that `oidc_issuer_url` in `oauth2-proxy.cfg` matches the realm URL. Verify Keycloak is reachable from the Docker network. |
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
