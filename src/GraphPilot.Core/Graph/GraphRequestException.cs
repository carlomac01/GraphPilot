// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Net;

namespace GraphPilot.Core.Graph;

/// <summary>A Microsoft Graph request that failed after any retries. Never contains access tokens.</summary>
public sealed class GraphRequestException : Exception
{
    public GraphRequestException()
    {
    }

    public GraphRequestException(string message)
        : base(message)
    {
    }

    public GraphRequestException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public GraphRequestException(HttpStatusCode statusCode, string? errorCode, string message, string? requestId)
        : base(message)
    {
        StatusCode = statusCode;
        ErrorCode = errorCode;
        RequestId = requestId;
    }

    public HttpStatusCode? StatusCode { get; }

    /// <summary>The Graph error code, for example "Forbidden" or "Request_ResourceNotFound".</summary>
    public string? ErrorCode { get; }

    /// <summary>The Graph request-id, useful when contacting Microsoft support.</summary>
    public string? RequestId { get; }

    /// <summary>A plain-language explanation and suggested remedy for common failures.</summary>
    public string Remedy => StatusCode switch
    {
        HttpStatusCode.Unauthorized => "Sign in again. Your session may have expired or the token was rejected.",
        HttpStatusCode.Forbidden => "Your account or the app registration lacks permission. Check the Intune role assigned to you and that the required Graph permissions were consented.",
        HttpStatusCode.NotFound => "The item was not found. It may have been deleted, or Intune may not be licensed for this tenant.",
        HttpStatusCode.TooManyRequests => "Microsoft Graph is throttling requests. Wait a few minutes and retry with fewer devices.",
        HttpStatusCode.BadRequest => "Microsoft Graph rejected the request. Check the value you supplied (for example, the device name format).",
        _ => "Retry later. If it keeps failing, note the request ID and check the Microsoft 365 service health page.",
    };
}
