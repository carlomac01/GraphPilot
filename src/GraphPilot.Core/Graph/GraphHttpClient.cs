// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace GraphPilot.Core.Graph;

/// <summary>Supplies an access token for the requested Graph scopes.</summary>
public delegate Task<string> AccessTokenProvider(IReadOnlyList<string> scopes, CancellationToken cancellationToken);

/// <summary>
/// Minimal Microsoft Graph REST client: bearer authentication, paging, throttling-aware retries
/// and safe error mapping. Tokens are only ever sent to <see cref="GraphRoot"/>.
/// </summary>
public sealed class GraphHttpClient
{
    public static readonly Uri GraphRoot = new("https://graph.microsoft.com/");

    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private const int MaxAttempts = 5;
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(60);

    private readonly HttpClient _http;
    private readonly AccessTokenProvider _tokenProvider;
    private readonly ILogger _logger;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    public GraphHttpClient(
        HttpClient http,
        AccessTokenProvider tokenProvider,
        ILogger logger,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _tokenProvider = tokenProvider ?? throw new ArgumentNullException(nameof(tokenProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _delay = delay ?? Task.Delay;
    }

    public async Task<T> GetAsync<T>(string relativeOrAbsoluteUri, IReadOnlyList<string> scopes, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Get, relativeOrAbsoluteUri, body: null, scopes, cancellationToken).ConfigureAwait(false);
        return await ReadJsonAsync<T>(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<T>> GetAllPagesAsync<T>(
        string relativeUri,
        IReadOnlyList<string> scopes,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        var results = new List<T>();
        string? next = relativeUri;
        while (next is not null)
        {
            var page = await GetAsync<GraphPage<T>>(next, scopes, cancellationToken).ConfigureAwait(false);
            if (page.Value is not null)
            {
                results.AddRange(page.Value);
            }

            progress?.Report(results.Count);
            next = page.NextLink;
        }

        return results;
    }

    /// <param name="idempotent">False for requests that must not be repeated blindly (for example creating an object):
    /// they are retried only after 429 Too Many Requests, which means Graph did not process them.</param>
    public async Task SendWithoutResultAsync(HttpMethod method, string relativeUri, object? body, IReadOnlyList<string> scopes, CancellationToken cancellationToken, bool idempotent = true)
    {
        using var response = await SendAsync(method, relativeUri, body, scopes, cancellationToken, idempotent).ConfigureAwait(false);
    }

    /// <summary>Sends a request and reads the JSON result. See <see cref="SendWithoutResultAsync"/> for <paramref name="idempotent"/>.</summary>
    public async Task<T> SendAsync<T>(HttpMethod method, string relativeUri, object? body, IReadOnlyList<string> scopes, CancellationToken cancellationToken, bool idempotent = true)
    {
        using var response = await SendAsync(method, relativeUri, body, scopes, cancellationToken, idempotent).ConfigureAwait(false);
        return await ReadJsonAsync<T>(response, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Resolves a URI and refuses anything that is not HTTPS on the Graph host.</summary>
    public static Uri ResolveGraphUri(string relativeOrAbsoluteUri)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativeOrAbsoluteUri);
        var uri = Uri.TryCreate(relativeOrAbsoluteUri, UriKind.Absolute, out var absolute) && absolute.Scheme != Uri.UriSchemeFile
            ? absolute
            : new Uri(GraphRoot, relativeOrAbsoluteUri.TrimStart('/'));

        if (uri.Scheme != Uri.UriSchemeHttps || !string.Equals(uri.Host, GraphRoot.Host, StringComparison.OrdinalIgnoreCase) || !uri.IsDefaultPort)
        {
            throw new GraphRequestException($"Refusing to send credentials to a non-Microsoft Graph address ({uri.Host}).");
        }

        return uri;
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string relativeOrAbsoluteUri,
        object? body,
        IReadOnlyList<string> scopes,
        CancellationToken cancellationToken,
        bool idempotent = true)
    {
        var uri = ResolveGraphUri(relativeOrAbsoluteUri);
        string? json = body is null ? null : JsonSerializer.Serialize(body, JsonOptions);

        for (var attempt = 1; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var token = await _tokenProvider(scopes, cancellationToken).ConfigureAwait(false);

            using var request = new HttpRequestMessage(method, uri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Add("client-request-id", Guid.NewGuid().ToString());
            if (json is not null)
            {
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }

            HttpResponseMessage response;
            try
            {
                response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException ex) when (idempotent && attempt < MaxAttempts)
            {
                var wait = Backoff(attempt);
                Log.GraphNetworkRetry(_logger, ex.Message, wait.TotalSeconds);
                await _delay(wait, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (response.IsSuccessStatusCode)
            {
                return response;
            }

            if (IsTransient(response.StatusCode) && (idempotent || response.StatusCode == HttpStatusCode.TooManyRequests) && attempt < MaxAttempts)
            {
                var wait = RetryAfter(response) ?? Backoff(attempt);
                Log.GraphTransientRetry(_logger, (int)response.StatusCode, wait.TotalSeconds, attempt, MaxAttempts);
                response.Dispose();
                await _delay(wait, cancellationToken).ConfigureAwait(false);
                continue;
            }

            using (response)
            {
                throw await CreateExceptionAsync(response, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    internal static bool IsTransient(HttpStatusCode status) =>
        status is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout or HttpStatusCode.BadGateway;

    internal static TimeSpan Backoff(int attempt)
    {
        var seconds = Math.Pow(2, attempt);
        return TimeSpan.FromSeconds(Math.Min(seconds, MaxBackoff.TotalSeconds));
    }

    private static TimeSpan? RetryAfter(HttpResponseMessage response)
    {
        var retryAfter = response.Headers.RetryAfter;
        TimeSpan? wait = retryAfter?.Delta ?? (retryAfter?.Date is { } date ? date - DateTimeOffset.UtcNow : null);
        if (wait is null)
        {
            return null;
        }

        return wait.Value < TimeSpan.Zero ? TimeSpan.Zero : (wait.Value > MaxBackoff ? MaxBackoff : wait.Value);
    }

    private static async Task<T> ReadJsonAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var value = await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, cancellationToken).ConfigureAwait(false);
        return value ?? throw new GraphRequestException("Microsoft Graph returned an empty response.");
    }

    private static async Task<GraphRequestException> CreateExceptionAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        string? code = null;
        string message = $"Microsoft Graph request failed with HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).";
        try
        {
            var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(text))
            {
                var envelope = JsonSerializer.Deserialize<GraphErrorEnvelope>(text, JsonOptions);
                if (envelope?.Error is { } error)
                {
                    code = error.Code;
                    if (!string.IsNullOrWhiteSpace(error.Message))
                    {
                        message = $"{message} {error.Message}";
                    }
                }
            }
        }
        catch (JsonException)
        {
            // Non-JSON error body: keep the generic message.
        }

        var requestId = response.Headers.TryGetValues("request-id", out var ids) ? ids.FirstOrDefault() : null;
        return new GraphRequestException(response.StatusCode, code, message, requestId);
    }

    private sealed record GraphPage<T>(
        [property: JsonPropertyName("value")] List<T>? Value,
        [property: JsonPropertyName("@odata.nextLink")] string? NextLink);

    private sealed record GraphErrorEnvelope([property: JsonPropertyName("error")] GraphError? Error);

    private sealed record GraphError(
        [property: JsonPropertyName("code")] string? Code,
        [property: JsonPropertyName("message")] string? Message);
}
