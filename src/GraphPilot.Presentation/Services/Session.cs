// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using CommunityToolkit.Mvvm.ComponentModel;
using GraphPilot.Core;
using GraphPilot.Core.Auth;
using GraphPilot.Core.Graph;
using Microsoft.Extensions.Logging;

namespace GraphPilot.Presentation.Services;

public enum ConnectionState
{
    Disconnected,
    Connecting,
    Demo,
    Connected,
}

/// <summary>The current connection: either the synthetic demo tenant or a signed-in live tenant.</summary>
public sealed partial class Session : ObservableObject, IDisposable
{
    private readonly MsalAuthService _auth;
    private readonly ILoggerFactory _loggerFactory;

    // Redirects are disabled: Graph does not redirect these calls, and a redirect must never carry the token elsewhere.
    private readonly HttpClient _http = new(new SocketsHttpHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(100) };

    public Session(MsalAuthService auth, ILoggerFactory loggerFactory)
    {
        _auth = auth;
        _loggerFactory = loggerFactory;
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"{AppInfo.ProductName}/{AppInfo.Version}");
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConnected), nameof(IsDemo), nameof(IsLive), nameof(StatusText))]
    public partial ConnectionState State { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConnected))]
    public partial IIntuneGateway? Gateway { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial string? TenantName { get; set; }

    /// <summary>Incremented whenever an action may have changed tenant data, so lists know to reload.</summary>
    [ObservableProperty]
    public partial int DataVersion { get; private set; }

    public ConnectionSettings? Settings { get; private set; }

    public bool IsConnected => Gateway is not null && State is ConnectionState.Connected or ConnectionState.Demo;

    public bool IsDemo => State == ConnectionState.Demo;

    public bool IsLive => State == ConnectionState.Connected;

    public string StatusText => State switch
    {
        ConnectionState.Demo => "Demo tenant · synthetic data",
        ConnectionState.Connected => $"Connected · {TenantName ?? _auth.AccountUserName ?? "tenant"}",
        ConnectionState.Connecting => "Connecting…",
        _ => "Not connected",
    };

    public IReadOnlyCollection<string> GrantedScopes => IsDemo ? [] : _auth.GrantedScopes;

    public string AccountUserName => IsDemo ? string.Empty : _auth.AccountUserName ?? string.Empty;

    public long TokenCacheSize => _auth.CacheSize;

    public async Task ConnectAsync(ConnectionSettings settings, CancellationToken cancellationToken)
    {
        await DisconnectAsync().ConfigureAwait(true);
        State = ConnectionState.Connecting;
        try
        {
            await _auth.SignInAsync(settings, cancellationToken).ConfigureAwait(true);
            var client = new GraphHttpClient(_http, _auth.GetAccessTokenAsync, _loggerFactory.CreateLogger<GraphHttpClient>());
            Settings = settings.Normalised();
            Gateway = new GraphIntuneGateway(client);
            State = ConnectionState.Connected;
        }
        catch
        {
            State = ConnectionState.Disconnected;
            throw;
        }
    }

    public async Task UseDemoAsync()
    {
        await DisconnectAsync().ConfigureAwait(true);
        Settings = null;
        TenantName = "Northbridge Demo Co";
        Gateway = new DemoIntuneGateway();
        State = ConnectionState.Demo;
    }

    public async Task DisconnectAsync()
    {
        if (State == ConnectionState.Connected)
        {
            await _auth.SignOutAsync().ConfigureAwait(true);
        }

        Gateway = null;
        TenantName = null;
        State = ConnectionState.Disconnected;
    }

    /// <summary>Disconnects and deletes the encrypted token cache, including sign-ins from earlier sessions.</summary>
    public async Task DeleteSignInDataAsync()
    {
        await DisconnectAsync().ConfigureAwait(true);
        await _auth.DeleteCacheAsync().ConfigureAwait(true);
    }

    /// <summary>Obtains consent for an action's permissions up front, so a bulk run never prompts mid-way.</summary>
    public async Task EnsureScopesAsync(IReadOnlyList<string> scopes, CancellationToken cancellationToken)
    {
        if (!IsDemo)
        {
            await _auth.GetAccessTokenAsync(scopes, cancellationToken).ConfigureAwait(true);
        }
    }

    public void MarkDataChanged() => DataVersion++;

    public void Dispose() => _http.Dispose();
}
