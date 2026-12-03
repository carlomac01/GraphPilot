// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using GraphPilot.Core.Auth;
using GraphPilot.Core.Graph;
using GraphPilot.Core.Models;
using Microsoft.Extensions.Logging;

namespace GraphPilot.Core.Actions;

public enum ItemOutcome
{
    Succeeded,
    Failed,
    Skipped,
    Cancelled,
}

/// <param name="RequestedAt">When the request for this device was sent (successful items), used to check later whether it took effect.</param>
public sealed record ItemResult(ManagedDeviceInfo Device, ItemOutcome Outcome, string Message, DateTimeOffset? RequestedAt = null);

public sealed record BulkProgress(int Completed, int Total, int Failed);

/// <summary>
/// Executes the "will change" items of a confirmed plan through Microsoft Graph with bounded
/// concurrency. Throttling retries are handled by <see cref="GraphHttpClient"/>; a failure on one
/// device never stops the others. Cancelling stops new requests; finished items keep their results.
/// </summary>
public sealed class BulkExecutor
{
    public const int DefaultConcurrency = 4;

    private readonly IIntuneGateway _gateway;
    private readonly ILogger _logger;

    public BulkExecutor(IIntuneGateway gateway, ILogger logger)
    {
        _gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<IReadOnlyList<ItemResult>> ExecuteAsync(
        ActionPlan plan,
        IProgress<BulkProgress>? progress,
        CancellationToken cancellationToken,
        int maxConcurrency = DefaultConcurrency)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxConcurrency, 1);
        if (plan.Kind == BulkActionKind.SetCategory && plan.TargetCategory is null)
        {
            throw new ArgumentException("A set-category plan needs a target category.", nameof(plan));
        }

        var results = new ItemResult?[plan.Items.Count];
        var work = new List<int>();
        for (var i = 0; i < plan.Items.Count; i++)
        {
            var item = plan.Items[i];
            if (item.Status == PlanItemStatus.WillChange)
            {
                work.Add(i);
            }
            else
            {
                results[i] = new ItemResult(item.Device, ItemOutcome.Skipped, item.Note ?? item.Status.ToString());
            }
        }

        var completed = 0;
        var failed = 0;
        var total = work.Count;
        progress?.Report(new BulkProgress(0, total, 0));

        // An authentication failure affects every remaining item, so it stops the run instead of prompting repeatedly.
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            await Parallel.ForEachAsync(
                work,
                new ParallelOptions { MaxDegreeOfParallelism = maxConcurrency, CancellationToken = stop.Token },
                async (index, token) =>
                {
                    var item = plan.Items[index];
                    ItemResult result;
                    var sentAt = DateTimeOffset.UtcNow;
                    try
                    {
                        await ApplyAsync(plan, item, token).ConfigureAwait(false);
                        result = new ItemResult(item.Device, ItemOutcome.Succeeded, SuccessMessage(plan, item), sentAt);
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested)
                    {
                        result = new ItemResult(item.Device, ItemOutcome.Cancelled, "Cancelled before completion.");
                    }
                    catch (GraphRequestException ex)
                    {
                        Interlocked.Increment(ref failed);
                        Log.ActionItemFailed(_logger, plan.Kind.ToString(), item.Device.Id, ex.Message, ex.RequestId);
                        result = new ItemResult(item.Device, ItemOutcome.Failed, $"{ex.Message} {ex.Remedy}");
                    }
                    catch (HttpRequestException ex)
                    {
                        Interlocked.Increment(ref failed);
                        result = new ItemResult(item.Device, ItemOutcome.Failed, $"Network error: {ex.Message}");
                    }
                    catch (ArgumentException ex)
                    {
                        Interlocked.Increment(ref failed);
                        result = new ItemResult(item.Device, ItemOutcome.Failed, ex.Message);
                    }
                    catch (AuthenticationFailedException ex)
                    {
                        Interlocked.Increment(ref failed);
                        result = new ItemResult(item.Device, ItemOutcome.Failed, $"{ex.Message} Remaining devices were not changed.");
                        await stop.CancelAsync().ConfigureAwait(false);
                    }
#pragma warning disable CA1031 // Deliberate: one device's failure (including an HttpClient timeout) must never abort the run and lose the results report.
                    catch (Exception ex)
#pragma warning restore CA1031
                    {
                        Interlocked.Increment(ref failed);
                        var message = ex is OperationCanceledException ? "The request timed out. Check the device later; the change may or may not have been applied." : $"Unexpected error: {ex.Message}";
                        Log.ActionItemFailed(_logger, plan.Kind.ToString(), item.Device.Id, ex.GetType().Name, null);
                        result = new ItemResult(item.Device, ItemOutcome.Failed, message);
                    }

                    results[index] = result;
                    var done = Interlocked.Increment(ref completed);
                    progress?.Report(new BulkProgress(done, total, Volatile.Read(ref failed)));
                }).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            Log.ActionCancelled(_logger, plan.Kind.ToString(), completed, total);
        }

        for (var i = 0; i < results.Length; i++)
        {
            results[i] ??= new ItemResult(plan.Items[i].Device, ItemOutcome.Cancelled, "Not started (cancelled).");
        }

        Log.ActionFinished(_logger, plan.Kind.ToString(), results.Count(r => r!.Outcome == ItemOutcome.Succeeded), failed, results.Count(r => r!.Outcome == ItemOutcome.Skipped));
        return results!;
    }

    private Task ApplyAsync(ActionPlan plan, PlanItem item, CancellationToken token) => plan.Kind switch
    {
        BulkActionKind.Sync => _gateway.SyncDeviceAsync(item.Device.Id, token),
        BulkActionKind.Rename => _gateway.SetDeviceNameAsync(item.Device.Id, item.ProposedValue, token),
        BulkActionKind.SetCategory => _gateway.SetDeviceCategoryAsync(item.Device.Id, plan.TargetCategory!.Id, token),
        _ => throw new NotSupportedException($"Unsupported action {plan.Kind}."),
    };

    private static string SuccessMessage(ActionPlan plan, PlanItem item) => plan.Kind switch
    {
        BulkActionKind.Sync => "Intune accepted the sync request. The device checks in the next time it's online and awake.",
        BulkActionKind.Rename => $"Intune accepted the rename to {item.ProposedValue}. The device applies the name at its next check-in.",
        BulkActionKind.SetCategory => $"Category set to {item.ProposedValue}.",
        _ => "Done.",
    };
}
