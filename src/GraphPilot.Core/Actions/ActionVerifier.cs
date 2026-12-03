// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using GraphPilot.Core.Models;

namespace GraphPilot.Core.Actions;

public enum VerifyState
{
    /// <summary>Not checked yet, or the request didn't succeed so there is nothing to check.</summary>
    NotChecked,

    /// <summary>Intune shows the change took effect (sync: the device checked in after the request).</summary>
    Confirmed,

    /// <summary>Intune accepted the request but the device hasn't acted on it yet.</summary>
    Waiting,

    /// <summary>Intune reports the action failed or isn't supported on the device.</summary>
    Failed,

    /// <summary>The device is no longer in Intune.</summary>
    NotFound,

    /// <summary>The status couldn't be read (network, permission or service error).</summary>
    Error,
}

/// <summary>The current status of one device after an action, in plain language.</summary>
/// <param name="Summary">A short label for the list, for example "Checked in".</param>
/// <param name="Detail">One or two sentences with the evidence and what to expect next.</param>
public sealed record VerifyResult(VerifyState State, string Summary, string Detail, DateTimeOffset? LastCheckIn = null)
{
    /// <summary>Confirmed, failed and missing devices won't change by checking again.</summary>
    public bool IsFinal => State is VerifyState.Confirmed or VerifyState.Failed or VerifyState.NotFound;
}

/// <summary>
/// Decides whether an action has taken effect on a device by comparing what Intune reports now with when the
/// request was sent. Pure: no I/O, and the clock and time zone are parameters so results are testable.
/// </summary>
public static class ActionVerifier
{
    /// <summary>Allowance for the difference between this PC's clock and Intune's when comparing check-in times.</summary>
    public static readonly TimeSpan ClockAllowance = TimeSpan.FromMinutes(1);

    public static VerifyResult Evaluate(
        BulkActionKind kind,
        string proposedValue,
        DateTimeOffset requestedAt,
        DeviceStatus status,
        DateTimeOffset now,
        TimeZoneInfo? timeZone = null,
        CultureInfo? culture = null)
    {
        ArgumentNullException.ThrowIfNull(status);
        var format = new TimeFormat(timeZone ?? TimeZoneInfo.Local, culture ?? CultureInfo.CurrentCulture, now);
        return kind switch
        {
            BulkActionKind.Sync => EvaluateSync(requestedAt, status, now, format),
            BulkActionKind.Rename => EvaluateRename(proposedValue, requestedAt, status, now, format),
            BulkActionKind.SetCategory => EvaluateCategory(proposedValue, status, format),
            _ => new VerifyResult(VerifyState.NotChecked, "Not checked", "This action has no status check."),
        };
    }

    public static VerifyResult NotFound() =>
        new(VerifyState.NotFound, "Not in Intune", "This device is no longer in Intune. It may have been deleted, retired or wiped since the request.");

    public static VerifyResult Error(string message) =>
        new(VerifyState.Error, "Couldn't check", $"The status couldn't be read: {message}");

    public static VerifyResult NotApplicable() =>
        new(VerifyState.NotChecked, "Not checked", "Nothing to check: the request for this device didn't succeed.");

    private static VerifyResult EvaluateSync(DateTimeOffset requestedAt, DeviceStatus status, DateTimeOffset now, TimeFormat format)
    {
        var action = FindAction(status, "sync");
        var last = status.LastSyncDateTime;
        if (last is { } checkedIn && checkedIn >= requestedAt - ClockAllowance)
        {
            var after = checkedIn - requestedAt;
            var when = after >= TimeSpan.FromSeconds(1)
                ? $"{TimeFormat.Duration(after)} after the request"
                : "within a minute of the request (the PC's and Intune's clocks can differ slightly, so check again later if you need to be certain)";
            return new VerifyResult(VerifyState.Confirmed, "Checked in",
                $"Checked in with Intune at {format.Time(checkedIn)}, {when} (sent {format.Time(requestedAt)}).{ActionNote(action, format)}", last);
        }

        if (action is not null && IsFailure(action.ActionState))
        {
            return new VerifyResult(VerifyState.Failed, "Sync failed",
                $"Intune reports the sync as {Describe(action.ActionState)}.{LastCheckIn(last, format)}", last);
        }

        var waited = now - requestedAt;
        var hint = waited < TimeSpan.FromMinutes(5)
            ? "Devices that are online usually check in within a few minutes."
            : waited < TimeSpan.FromMinutes(30)
                ? $"Not yet after {TimeFormat.Duration(waited)}: the device may be asleep, locked or offline."
                : $"Still waiting after {TimeFormat.Duration(waited)}: the device is probably offline. It syncs when it next connects.";
        var previous = last is { } l
            ? $"Last check-in was {format.Time(l)} ({TimeFormat.Duration(now - l)} ago), before the request at {format.Time(requestedAt)}."
            : "Intune has no check-in time for this device.";
        return new VerifyResult(VerifyState.Waiting, "Waiting for device", $"{previous} {hint}{ActionNote(action, format)}", last);
    }

    private static VerifyResult EvaluateRename(string proposedName, DateTimeOffset requestedAt, DeviceStatus status, DateTimeOffset now, TimeFormat format)
    {
        var action = FindAction(status, "devicename") ?? FindAction(status, "rename");
        var last = status.LastSyncDateTime;
        if (string.Equals(status.DeviceName?.Trim(), proposedName.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return new VerifyResult(VerifyState.Confirmed, "Renamed",
                $"Intune shows the new name {status.DeviceName}.{LastCheckIn(last, format)}{ActionNote(action, format)}", last);
        }

        if (action is not null && IsFailure(action.ActionState))
        {
            return new VerifyResult(VerifyState.Failed, "Rename failed",
                $"Intune reports the rename as {Describe(action.ActionState)}. The device is still called {status.DeviceName}.", last);
        }

        var checkedInSince = last is { } l && l >= requestedAt - ClockAllowance;
        var next = checkedInSince
            ? "It has checked in since the request; Windows devices apply a new name after a restart."
            : $"It hasn't checked in since the request ({LastCheckInShort(last, now, format)}); it applies the name at its next check-in.";
        return new VerifyResult(VerifyState.Waiting, "Waiting for device",
            $"Intune still shows {status.DeviceName}. {next}{ActionNote(action, format)}", last);
    }

    private static VerifyResult EvaluateCategory(string proposedCategory, DeviceStatus status, TimeFormat format)
    {
        var current = string.IsNullOrWhiteSpace(status.DeviceCategoryDisplayName) ? "no category" : status.DeviceCategoryDisplayName;
        return string.Equals(status.DeviceCategoryDisplayName?.Trim(), proposedCategory.Trim(), StringComparison.OrdinalIgnoreCase)
            ? new VerifyResult(VerifyState.Confirmed, "Category confirmed",
                $"Intune shows the category {status.DeviceCategoryDisplayName}. Dynamic groups that use it update on their own schedule, usually within minutes.", status.LastSyncDateTime)
            : new VerifyResult(VerifyState.Waiting, "Not shown yet",
                $"Intune still shows {current}. Category changes usually appear within a minute; check again shortly.{LastCheckIn(status.LastSyncDateTime, format)}", status.LastSyncDateTime);
    }

    private static DeviceActionStatus? FindAction(DeviceStatus status, string nameContains) =>
        status.ActionResults
            .Where(a => a.ActionName.Contains(nameContains, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(a => a.LastUpdatedDateTime ?? a.StartDateTime ?? DateTimeOffset.MinValue)
            .FirstOrDefault();

    private static bool IsFailure(string state) =>
        state.Equals("failed", StringComparison.OrdinalIgnoreCase) || state.Equals("notSupported", StringComparison.OrdinalIgnoreCase);

    private static string Describe(string state) => state.ToUpperInvariant() switch
    {
        "PENDING" => "pending",
        "ACTIVE" => "in progress",
        "DONE" => "done",
        "FAILED" => "failed",
        "CANCELED" => "cancelled",
        "NOTSUPPORTED" => "not supported on this device",
        _ => state,
    };

    private static string ActionNote(DeviceActionStatus? action, TimeFormat format)
    {
        if (action is null)
        {
            return string.Empty;
        }

        var when = action.LastUpdatedDateTime ?? action.StartDateTime;
        return $" Intune device action status: {Describe(action.ActionState)}{(when is { } w ? $" (updated {format.Time(w)})" : string.Empty)}.";
    }

    private static string LastCheckIn(DateTimeOffset? last, TimeFormat format) =>
        last is { } l ? $" Last check-in {format.Time(l)}." : string.Empty;

    private static string LastCheckInShort(DateTimeOffset? last, DateTimeOffset now, TimeFormat format) =>
        last is { } l ? $"last check-in {format.Time(l)}, {TimeFormat.Duration(now - l)} ago" : "no check-in recorded";

    /// <summary>Formats times in the user's time zone: "10:58 pm" today, "2 Dec 10:58 pm" on other days.</summary>
    private readonly record struct TimeFormat(TimeZoneInfo Zone, CultureInfo Culture, DateTimeOffset Now)
    {
        public string Time(DateTimeOffset value)
        {
            var local = TimeZoneInfo.ConvertTime(value, Zone);
            var today = TimeZoneInfo.ConvertTime(Now, Zone).Date;
            var time = local.ToString("t", Culture);
            return local.Date == today ? time : $"{local.ToString("d MMM", Culture)} {time}";
        }

        public static string Duration(TimeSpan span)
        {
            if (span < TimeSpan.Zero)
            {
                span = span.Negate();
            }

            return span.TotalSeconds < 60 ? $"{Math.Max(1, (int)span.TotalSeconds)} s"
                : span.TotalMinutes < 60 ? $"{(int)span.TotalMinutes} min"
                : span.TotalHours < 24 ? $"{(int)span.TotalHours} h {span.Minutes} min"
                : $"{(int)span.TotalDays} day{((int)span.TotalDays == 1 ? string.Empty : "s")}";
        }
    }
}
