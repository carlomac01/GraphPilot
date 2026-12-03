// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using GraphPilot.Core.Graph;
using Microsoft.Extensions.Logging;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensions.Msal;

namespace GraphPilot.Core.Auth;

/// <summary>
/// Delegated authentication with MSAL using the system browser and a loopback redirect
/// (<c>http://localhost</c>). The token cache is encrypted with Windows DPAPI for the current user.
/// </summary>
public sealed class MsalAuthService : IAuthService, IDisposable
{
    private const string CacheFileName = "msal_token_cache.bin";

    private readonly string _cacheDirectory;
    private readonly ILogger<MsalAuthService> _logger;
    private readonly SemaphoreSlim _interactiveLock = new(1, 1);
    private IPublicClientApplication? _app;
    private IAccount? _account;
    private IReadOnlyCollection<string> _grantedScopes = [];

    public MsalAuthService(string cacheDirectory, ILogger<MsalAuthService> logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cacheDirectory);
        _cacheDirectory = cacheDirectory;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public bool IsSignedIn => _account is not null;

    public string? AccountUserName => _account?.Username;

    public IReadOnlyCollection<string> GrantedScopes => _grantedScopes;

    public async Task SignInAsync(ConnectionSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var errors = settings.Validate();
        if (errors.Count > 0)
        {
            throw new ArgumentException(string.Join(" ", errors), nameof(settings));
        }

        var normalised = settings.Normalised();
        _app = PublicClientApplicationBuilder
            .Create(normalised.ClientId)
            .WithAuthority(AzureCloudInstance.AzurePublic, normalised.TenantId)
            .WithRedirectUri("http://localhost")
            .WithClientName("GraphPilot")
            .Build();

        Directory.CreateDirectory(_cacheDirectory);
        var storage = new StorageCreationPropertiesBuilder(CacheFileName, _cacheDirectory).Build();
        var cacheHelper = await MsalCacheHelper.CreateAsync(storage).ConfigureAwait(false);
        cacheHelper.RegisterCache(_app.UserTokenCache);

        // Only reuse a cached account whose home tenant is the requested tenant, so switching tenant or
        // app registration never silently continues with a previous tenant's session.
        var accounts = await _app.GetAccountsAsync().ConfigureAwait(false);
        _account = Guid.TryParse(normalised.TenantId, out var tenantId)
            ? accounts.FirstOrDefault(a => Guid.TryParse(a.HomeAccountId?.TenantId, out var home) && home == tenantId)
            : null;
        await AcquireAsync(GraphScopes.SignIn, cancellationToken).ConfigureAwait(false);
    }

    public async Task<string> GetAccessTokenAsync(IReadOnlyList<string> scopes, CancellationToken cancellationToken) =>
        (await AcquireAsync(scopes, cancellationToken).ConfigureAwait(false)).AccessToken;

    /// <summary>Size in bytes of the encrypted token cache on disk (0 when there is none).</summary>
    public long CacheSize
    {
        get
        {
            var file = new FileInfo(Path.Combine(_cacheDirectory, CacheFileName));
            return file.Exists ? file.Length : 0;
        }
    }

    /// <summary>Signs out (if signed in) and deletes the token cache file, including accounts from earlier sessions.</summary>
    public async Task DeleteCacheAsync()
    {
        await SignOutAsync().ConfigureAwait(false);
        _app = null;
        var file = Path.Combine(_cacheDirectory, CacheFileName);
        if (File.Exists(file))
        {
            File.Delete(file);
        }
    }

    public async Task SignOutAsync()
    {
        if (_app is not null)
        {
            foreach (var account in await _app.GetAccountsAsync().ConfigureAwait(false))
            {
                await _app.RemoveAsync(account).ConfigureAwait(false);
            }
        }

        _account = null;
        _grantedScopes = [];
        Log.SignedOut(_logger);
    }

    private async Task<AuthenticationResult> AcquireAsync(IReadOnlyList<string> scopes, CancellationToken cancellationToken)
    {
        var app = _app ?? throw new InvalidOperationException("Not signed in. Connect to your tenant first.");

        if (_account is not null)
        {
            try
            {
                var silent = await app.AcquireTokenSilent(scopes, _account).ExecuteAsync(cancellationToken).ConfigureAwait(false);
                return Remember(silent);
            }
            catch (MsalUiRequiredException)
            {
                Log.ConsentRequired(_logger, string.Join(", ", scopes.Select(GraphScopes.ShortName)));
            }
            catch (MsalException ex)
            {
                throw Wrap(ex);
            }
        }

        // Only one browser prompt at a time, even if several bulk-action workers need a new token.
        await _interactiveLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_account is not null)
            {
                try
                {
                    return Remember(await app.AcquireTokenSilent(scopes, _account).ExecuteAsync(cancellationToken).ConfigureAwait(false));
                }
                catch (MsalUiRequiredException)
                {
                    // Fall through to interactive.
                }
            }

            var builder = app.AcquireTokenInteractive(scopes)
                .WithUseEmbeddedWebView(false)
                .WithSystemWebViewOptions(BrowserPages);
            builder = _account is not null ? builder.WithAccount(_account) : builder.WithPrompt(Prompt.SelectAccount);
            var interactive = await builder.ExecuteAsync(cancellationToken).ConfigureAwait(false);
            return Remember(interactive);
        }
        catch (MsalException ex)
        {
            throw Wrap(ex);
        }
        finally
        {
            _interactiveLock.Release();
        }
    }

    /// <summary>
    /// Pages MSAL's loopback listener shows in the browser after sign-in. MSAL aborts the listener as soon as it
    /// has the result, so some browsers show "connection reset" instead; the app explains that this is harmless.
    /// No braces in the markup: MSAL may pass these strings through string.Format.
    /// </summary>
    private static readonly SystemWebViewOptions BrowserPages = new()
    {
        HtmlMessageSuccess = BrowserPage("Signed in", "You can close this tab and return to GraphPilot."),
        HtmlMessageError = BrowserPage("Sign-in didn't finish", "Close this tab and return to GraphPilot for details."),
    };

    private static string BrowserPage(string title, string message) =>
        "<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>GraphPilot</title></head>" +
        "<body style=\"font-family:'Segoe UI',sans-serif;margin:15vh auto;max-width:32em;padding:0 1em;color:#1b1b1b\">" +
        $"<h1 style=\"font-weight:600;font-size:1.6em\">{title}</h1><p style=\"font-size:1.1em\">{message}</p></body></html>";

    /// <summary>Logs only the error code (MSAL messages can contain account names) and wraps the error for the UI.</summary>
    private AuthenticationFailedException Wrap(MsalException ex)
    {
        Log.SignInFailed(_logger, ex.ErrorCode);
        return new AuthenticationFailedException(Describe(ex), ex) { ErrorCode = ex.ErrorCode };
    }

    /// <summary>Plain-language guidance for the most common sign-in failures.</summary>
    internal static string Describe(MsalException ex) => ex.ErrorCode switch
    {
        MsalError.AuthenticationCanceledError or "access_denied" => "Sign-in or consent was cancelled.",
        "invalid_client" or "unauthorized_client" => "The app registration rejected the sign-in. Check that 'Allow public client flows' is enabled and the client ID is correct.",
        "invalid_request" when ex.Message.Contains("redirect", StringComparison.OrdinalIgnoreCase) =>
            "Add the redirect URI http://localhost under Authentication > Mobile and desktop applications on the app registration.",
        _ when ex.Message.Contains("AADSTS65001", StringComparison.Ordinal) => "Consent is required. Ask an administrator to grant admin consent for the app's permissions.",
        _ when ex.Message.Contains("AADSTS700016", StringComparison.Ordinal) => "The application (client) ID was not found in this tenant. Check both IDs.",
        _ when ex.Message.Contains("AADSTS90002", StringComparison.Ordinal) => "The tenant was not found. Check the tenant ID or domain.",
        _ when ex.Message.Contains("AADSTS50011", StringComparison.Ordinal) =>
            "Redirect URI mismatch. Add http://localhost under Authentication > Mobile and desktop applications.",
        _ => $"Sign-in failed ({ex.ErrorCode}). {ex.Message}",
    };

    public void Dispose() => _interactiveLock.Dispose();

    private AuthenticationResult Remember(AuthenticationResult result)
    {
        _account = result.Account;
        _grantedScopes = result.Scopes.ToArray();
        return result;
    }
}
