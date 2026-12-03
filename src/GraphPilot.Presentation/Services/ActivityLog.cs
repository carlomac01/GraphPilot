// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using GraphPilot.Core;
using Microsoft.Extensions.Logging;

namespace GraphPilot.Presentation.Services;

public sealed record ActivityEntry(DateTimeOffset Time, LogLevel Level, string Category, string Message)
{
    public string TimeText => Time.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture);

    public string LevelText => Level switch
    {
        LogLevel.Warning => "Warning",
        LogLevel.Error or LogLevel.Critical => "Error",
        _ => "Info",
    };

    /// <summary>Segoe Fluent Icons glyph for the level.</summary>
    public string Glyph => Level switch
    {
        LogLevel.Warning => "",
        LogLevel.Error or LogLevel.Critical => "",
        _ => "",
    };

    public override string ToString() => $"{TimeText} {LevelText}: {Message}";
}

/// <summary>
/// In-memory activity feed (most recent first, capped). Entries logged from background threads are
/// posted to the synchronization context captured when the log was created (the UI thread).
/// </summary>
public sealed class ActivityLog
{
    private const int MaxEntries = 1000;
    private SynchronizationContext? _context;

    public ObservableCollection<ActivityEntry> Entries { get; } = [];

    /// <summary>Call on the UI thread once it exists, so later entries are marshalled to it.</summary>
    public void AttachToCurrentThread() => _context = SynchronizationContext.Current;

    public void Add(ActivityEntry entry)
    {
        if (_context is null || SynchronizationContext.Current == _context)
        {
            Insert(entry);
        }
        else
        {
            _context.Post(_ => Insert(entry), null);
        }
    }

    private void Insert(ActivityEntry entry)
    {
        Entries.Insert(0, entry);
        while (Entries.Count > MaxEntries)
        {
            Entries.RemoveAt(Entries.Count - 1);
        }
    }
}

/// <summary>
/// Sends log messages to the activity feed and to a daily local log file. Messages are sanitised
/// (e-mail-like values redacted, line breaks flattened). Files older than <see cref="RetentionDays"/> are deleted at startup.
/// </summary>
public sealed class AppLoggerProvider : ILoggerProvider
{
    public const int RetentionDays = 14;
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

    private readonly ActivityLog _activity;
    private readonly string _logDirectory;
    private readonly object _fileGate = new();

    public AppLoggerProvider(ActivityLog activity, string logDirectory)
    {
        _activity = activity;
        _logDirectory = logDirectory;
        PruneOldLogs();
    }

    public ILogger CreateLogger(string categoryName) => new AppLogger(this, ShortCategory(categoryName));

    public void Dispose()
    {
    }

    private void Write(ActivityEntry entry)
    {
        _activity.Add(entry);
        try
        {
            lock (_fileGate)
            {
                Directory.CreateDirectory(_logDirectory);
                var file = Path.Combine(_logDirectory, $"graphpilot-{entry.Time.ToLocalTime():yyyyMMdd}.log");
                File.AppendAllText(file, $"{entry.Time.ToLocalTime():O} [{entry.LevelText}] {entry.Category}: {entry.Message}{Environment.NewLine}", Utf8NoBom);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Logging must never crash the app; the activity feed still has the entry.
        }
    }

    private void PruneOldLogs()
    {
        try
        {
            if (!Directory.Exists(_logDirectory))
            {
                return;
            }

            var cutoff = DateTime.Now.AddDays(-RetentionDays);
            foreach (var file in Directory.EnumerateFiles(_logDirectory, "graphpilot-*.log"))
            {
                if (File.GetLastWriteTime(file) < cutoff)
                {
                    File.Delete(file);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort.
        }
    }

    private static string ShortCategory(string category)
    {
        var dot = category.LastIndexOf('.');
        return dot >= 0 ? category[(dot + 1)..] : category;
    }

    private sealed class AppLogger(AppLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var message = formatter(state, exception);
            if (exception is not null)
            {
                message = $"{message} ({exception.GetType().Name}: {exception.Message})";
            }

            provider.Write(new ActivityEntry(DateTimeOffset.Now, logLevel, category, LogSanitizer.Clean(message)));
        }
    }
}
