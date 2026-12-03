// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Text;
using GraphPilot.Core.Graph;
using Microsoft.Extensions.Logging.Abstractions;

namespace GraphPilot.Core.Tests;

/// <summary>Scripted HTTP handler: returns queued responses and records requests.</summary>
internal sealed class FakeHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> _responses = new();

    public List<(HttpMethod Method, Uri Uri, string? Body, string? Auth)> Requests { get; } = [];

    public FakeHandler Enqueue(HttpStatusCode status, string json = "{}", Action<HttpResponseMessage>? configure = null)
    {
        _responses.Enqueue(_ =>
        {
            var response = new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            configure?.Invoke(response);
            return response;
        });
        return this;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add((request.Method, request.RequestUri!, body, request.Headers.Authorization?.ToString()));
        return _responses.Count > 0 ? _responses.Dequeue()(request) : new HttpResponseMessage(HttpStatusCode.InternalServerError);
    }
}

public class GraphHttpClientTests
{
    private static (GraphHttpClient Client, FakeHandler Handler, List<TimeSpan> Delays, List<IReadOnlyList<string>> Scopes) Create()
    {
        var handler = new FakeHandler();
        var delays = new List<TimeSpan>();
        var scopes = new List<IReadOnlyList<string>>();
        var client = new GraphHttpClient(
            new HttpClient(handler),
            (s, _) => { scopes.Add(s); return Task.FromResult("test-token"); },
            NullLogger.Instance,
            (delay, _) => { delays.Add(delay); return Task.CompletedTask; });
        return (client, handler, delays, scopes);
    }

    [Fact]
    public async Task FollowsPagingAndSendsBearerToken()
    {
        var (client, handler, _, _) = Create();
        handler.Enqueue(HttpStatusCode.OK, """{"value":[{"id":"a"}],"@odata.nextLink":"https://graph.microsoft.com/v1.0/things?$skiptoken=2"}""")
               .Enqueue(HttpStatusCode.OK, """{"value":[{"id":"b"},{"id":"c"}]}""");

        var items = await client.GetAllPagesAsync<IdOnly>("v1.0/things", GraphScopes.Read, null, TestContext.Current.CancellationToken);

        Assert.Equal(["a", "b", "c"], items.Select(i => i.Id));
        Assert.Equal(2, handler.Requests.Count);
        Assert.All(handler.Requests, r => Assert.Equal("Bearer test-token", r.Auth));
    }

    [Fact]
    public async Task RefusesToSendTokenToNonGraphNextLink()
    {
        var (client, handler, _, _) = Create();
        handler.Enqueue(HttpStatusCode.OK, """{"value":[],"@odata.nextLink":"https://evil.example/steal"}""");

        await Assert.ThrowsAsync<GraphRequestException>(() => client.GetAllPagesAsync<IdOnly>("v1.0/things", GraphScopes.Read, null, TestContext.Current.CancellationToken));
        Assert.Single(handler.Requests);
    }

    [Theory]
    [InlineData("http://graph.microsoft.com/v1.0/me")]
    [InlineData("https://graph.microsoft.com.evil.example/v1.0/me")]
    [InlineData("https://graph.microsoft.com:8443/v1.0/me")]
    [InlineData("file:///c:/windows/win.ini")]
    public void ResolveRejectsUnsafeAddresses(string uri) =>
        Assert.Throws<GraphRequestException>(() => GraphHttpClient.ResolveGraphUri(uri));

    [Fact]
    public async Task RetriesThrottledRequestsHonouringRetryAfter()
    {
        var (client, handler, delays, _) = Create();
        handler.Enqueue(HttpStatusCode.TooManyRequests, "{}", r => r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(7)))
               .Enqueue(HttpStatusCode.ServiceUnavailable)
               .Enqueue(HttpStatusCode.OK, """{"id":"x"}""");

        var result = await client.GetAsync<IdOnly>("v1.0/x", GraphScopes.Read, TestContext.Current.CancellationToken);

        Assert.Equal("x", result.Id);
        Assert.Equal(TimeSpan.FromSeconds(7), delays[0]);
        Assert.Equal(GraphHttpClient.Backoff(2), delays[1]);
    }

    [Fact]
    public async Task GivesUpAfterMaxAttempts()
    {
        var (client, handler, delays, _) = Create();
        for (var i = 0; i < 5; i++)
        {
            handler.Enqueue(HttpStatusCode.TooManyRequests);
        }

        var ex = await Assert.ThrowsAsync<GraphRequestException>(() => client.GetAsync<IdOnly>("v1.0/x", GraphScopes.Read, TestContext.Current.CancellationToken));
        Assert.Equal(HttpStatusCode.TooManyRequests, ex.StatusCode);
        Assert.Equal(4, delays.Count);
    }

    [Fact]
    public async Task MapsGraphErrorWithoutLeakingToken()
    {
        var (client, handler, _, _) = Create();
        handler.Enqueue(HttpStatusCode.Forbidden, """{"error":{"code":"Forbidden","message":"Application is not authorized."}}""", r => r.Headers.Add("request-id", "req-123"));

        var ex = await Assert.ThrowsAsync<GraphRequestException>(() => client.GetAsync<IdOnly>("v1.0/x", GraphScopes.Read, TestContext.Current.CancellationToken));

        Assert.Equal("Forbidden", ex.ErrorCode);
        Assert.Equal("req-123", ex.RequestId);
        Assert.Contains("not authorized", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("test-token", ex.Message, StringComparison.Ordinal);
        Assert.Contains("permission", ex.Remedy, StringComparison.OrdinalIgnoreCase);
    }

    private sealed record IdOnly(string Id);
}

public class GraphIntuneGatewayTests
{
    private static (GraphIntuneGateway Gateway, FakeHandler Handler, List<IReadOnlyList<string>> Scopes) Create()
    {
        var handler = new FakeHandler();
        var scopes = new List<IReadOnlyList<string>>();
        var client = new GraphHttpClient(new HttpClient(handler), (s, _) => { scopes.Add(s); return Task.FromResult("t"); }, NullLogger.Instance, (_, _) => Task.CompletedTask);
        return (new GraphIntuneGateway(client), handler, scopes);
    }

    [Theory]
    [InlineData("../../users")]
    [InlineData("abc/syncDevice?x=")]
    [InlineData("")]
    public async Task RejectsNonGuidIdsBeforeSending(string id)
    {
        var (gateway, handler, _) = Create();
        await Assert.ThrowsAnyAsync<ArgumentException>(() => gateway.SyncDeviceAsync(id, TestContext.Current.CancellationToken));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task RenameUsesBetaEndpointAndPrivilegedScope()
    {
        var (gateway, handler, scopes) = Create();
        handler.Enqueue(HttpStatusCode.NoContent, string.Empty);
        var id = Guid.NewGuid().ToString();

        await gateway.SetDeviceNameAsync(id, "LT-25ABC", TestContext.Current.CancellationToken);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal($"https://graph.microsoft.com/beta/deviceManagement/managedDevices/{id}/setDeviceName", request.Uri.ToString());
        Assert.Equal("""{"deviceName":"LT-25ABC"}""", request.Body);
        Assert.Equal(GraphScopes.PrivilegedOperations, scopes.Single());
    }

    [Fact]
    public async Task SetCategoryPutsReferenceWithReadWriteScope()
    {
        var (gateway, handler, scopes) = Create();
        handler.Enqueue(HttpStatusCode.NoContent, string.Empty);
        var device = Guid.NewGuid().ToString();
        var category = Guid.NewGuid().ToString();

        await gateway.SetDeviceCategoryAsync(device, category, TestContext.Current.CancellationToken);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Put, request.Method);
        Assert.EndsWith($"/v1.0/deviceManagement/managedDevices/{device}/deviceCategory/$ref", request.Uri.ToString(), StringComparison.Ordinal);
        Assert.Contains($"deviceCategories/{category}", request.Body, StringComparison.Ordinal);
        Assert.Equal(GraphScopes.ReadWrite, scopes.Single());
    }

    [Fact]
    public async Task ListsDevicesWithSelectAndReadScope()
    {
        var (gateway, handler, scopes) = Create();
        handler.Enqueue(HttpStatusCode.OK, """{"value":[{"id":"1","deviceName":"PC1","operatingSystem":"Windows","azureADDeviceId":"aad","lastSyncDateTime":"2026-12-01T10:00:00Z"}]}""");

        var devices = await gateway.ListManagedDevicesAsync(null, TestContext.Current.CancellationToken);

        var device = Assert.Single(devices);
        Assert.Equal("aad", device.AzureAdDeviceId);
        Assert.Equal(Models.DevicePlatform.Windows, device.Platform);
        Assert.Contains("$select=", handler.Requests[0].Uri.ToString(), StringComparison.Ordinal);
        Assert.Equal(GraphScopes.Read, scopes.Single());
    }
}
