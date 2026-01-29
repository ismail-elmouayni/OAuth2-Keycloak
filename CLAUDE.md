# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Repository Overview

This is a **tutorial repository** for building a full-stack authentication system. The entire tutorial content lives in a single file: `TUTORIAL.md` (2797 lines). There is no source code checked in — the tutorial instructs the reader to create all files manually.

The architecture being taught connects five services:

```
Browser → Nginx (port 80)
  ├── serves Angular 19 SPA (static files)
  └── /api/* → OAuth2-Proxy (port 4180, validates JWT via Keycloak JWKS)
                  └── ASP.NET Core 9 API (port 5000, re-validates JWT)

Angular → Keycloak 26 (port 8080) for OIDC login/token issuance
Keycloak → PostgreSQL 16 for persistence
```

Defense-in-depth: tokens are validated at both the OAuth2-Proxy layer (proxy-level) and the ASP.NET Core layer (application-level).

## Commands (once the tutorial project is scaffolded)

All services run in Docker. The workflow is:

```bash
# 1. Build Angular frontend (from tutorial-auth/angular-app/)
cd angular-app
npm install
ng build --configuration production   # outputs to dist/angular-app/browser/

# 2. Start all 5 Docker services (from tutorial-auth/ project root)
docker compose up -d
docker compose ps                     # verify all running
docker compose logs -f keycloak       # wait for "Keycloak has been started"

# 3. Tear down
docker compose down
```

There are no test suites or linters configured — this is an educational tutorial, not a production codebase.

## Key Architecture Details

### Token flow (11 steps)
1. User visits `http://localhost` → Nginx serves Angular SPA
2. Angular's `authGuard` checks Keycloak SSO status
3. If not authenticated → redirects to Keycloak's custom login page
4. Keycloak validates credentials → issues JWT access + ID tokens → redirects back
5. Angular decodes ID token client-side (name, email, roles, groups)
6. API calls from Angular include Bearer token via `auth.interceptor.ts` (auto-refreshes if expiring within 30s)
7. Nginx receives `/api/*` requests → delegates to OAuth2-Proxy via `auth_request`
8. OAuth2-Proxy validates token signature against Keycloak JWKS endpoint
9. Valid → Nginx forwards to ASP.NET Core with Bearer header
10. ASP.NET Core re-validates JWT, maps nested `realm_access.roles` to flat `ClaimTypes.Role`
11. Response returns through the stack to Angular

### Keycloak configuration
- Realm: `tutorial-realm` (auto-imported from `realm-config.json`)
- Clients: `angular-app` (public OIDC), `dotnet-api` (confidential), `oauth2-proxy-client` (confidential)
- Roles: admin, developer, manager, viewer
- Groups: Developers (auto-assigns developer + viewer roles), Managers, QA-Team
- Test users: `testuser` (developer/viewer roles) and `adminuser` (admin/manager/developer roles), both with password `Password123!`
- **Manual post-deploy step required:** Add a Group Membership protocol mapper to `angular-app` client so groups appear in tokens. Also optionally create an "Acme Corp" organization and add `testuser` as a member.

### Nginx routing
- `location /` → serves Angular static files with SPA fallback (`try_files $uri /index.html`)
- `location /api/` → `auth_request` to OAuth2-Proxy, then proxy to `dotnet-backend:5000`
- Aggressive caching (1-year) for Angular's content-hashed asset filenames

### ASP.NET Core JWT setup
- Authority points to Keycloak realm URL (`http://keycloak:8080/realms/tutorial-realm` in container, localhost in dev)
- Custom claim mapping: extracts `realm_access.roles` array from Keycloak's nested claim structure into ASP.NET's standard `ClaimTypes.Role`
- Endpoints: `/api/user/profile`, `/api/user/admin-data` (requires admin role), `/api/user/claims` (debug)

## Troubleshooting reference

| Symptom | Cause |
|---|---|
| Default Keycloak theme shown | Theme volume mount path or name mismatch |
| Groups empty on dashboard | Groups mapper not added to `angular-app` client |
| 401 on all API calls | `oidc_issuer_url` in oauth2-proxy.cfg doesn't match realm URL |
| Blank Angular page | `ng build --configuration production` not run or output path wrong |
| Backend 500 errors | `appsettings.json` Authority URL mismatch with Keycloak realm |
| OAuth2-Proxy 401 everywhere | `cookie_secret` not 16/24/32 chars, or `client_secret` mismatch |

## Production considerations (from tutorial)

- Enable HTTPS (TLS on Keycloak, Nginx SSL)
- Replace all default secrets (admin password, client secrets, cookie secret)
- Restrict `email_domain` in OAuth2-Proxy from `["*"]` to your org domain
- Disable registration in realm config
- Use managed PostgreSQL instead of containerized
- Shorten access token lifespan; enable refresh token rotation
- Add CSP headers, rate limiting, centralized logging
