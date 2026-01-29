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