// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace GraphPilot.Installer;

/// <summary>A value for an OBJECT (binary stream) column, read from a file.</summary>
internal sealed record StreamFromFile(string Path);

/// <summary>A new Windows Installer database, written through msi.dll's SQL interface.</summary>
internal sealed partial class MsiDatabase : IDisposable
{
    private const int MsiNullInteger = unchecked((int)0x80000000);
    private nint _handle;

    public MsiDatabase(string path)
    {
        // MSIDBOPEN_CREATE: a new, empty database (an existing file is overwritten).
        Check(NativeMethods.MsiOpenDatabaseW(path, 3, out _handle), $"create {path}");
    }

    /// <summary>Runs one SQL statement; '?' markers take <paramref name="values"/> in order (null, int, string or stream).</summary>
    public void Execute(string sql, params object?[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        Check(NativeMethods.MsiDatabaseOpenViewW(_handle, sql, out var view), sql);
        nint record = 0;
        try
        {
            if (values.Length > 0)
            {
                record = NativeMethods.MsiCreateRecord((uint)values.Length);
                for (var i = 0; i < values.Length; i++)
                {
                    var field = (uint)(i + 1);
                    var result = values[i] switch
                    {
                        null => NativeMethods.MsiRecordSetStringW(record, field, null),
                        int number => NativeMethods.MsiRecordSetInteger(record, field, number),
                        string text => NativeMethods.MsiRecordSetStringW(record, field, text),
                        StreamFromFile stream => NativeMethods.MsiRecordSetStreamW(record, field, stream.Path),
                        _ => throw new ArgumentException($"Unsupported value type {values[i]!.GetType().Name}.", nameof(values)),
                    };
                    Check(result, sql);
                }
            }

            Check(NativeMethods.MsiViewExecute(view, record), sql);
        }
        finally
        {
            if (record != 0)
            {
                _ = NativeMethods.MsiCloseHandle(record);
            }

            _ = NativeMethods.MsiViewClose(view);
            _ = NativeMethods.MsiCloseHandle(view);
        }
    }

    public void Insert(string table, IReadOnlyList<string> columns, params object?[] values)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var names = string.Join(", ", columns.Select(c => $"`{c}`"));
        var markers = string.Join(", ", columns.Select(_ => "?"));
        Execute($"INSERT INTO `{table}` ({names}) VALUES ({markers})", values);
    }

    /// <summary>Sets the package's summary information (the properties Explorer shows, and the package code).</summary>
    public void SetSummary(IReadOnlyDictionary<uint, object> properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        Check(NativeMethods.MsiGetSummaryInformationW(_handle, null, 20, out var summary), "open summary information");
        try
        {
            foreach (var (id, value) in properties)
            {
                var time = default(NativeMethods.FileTime);
                var result = value switch
                {
                    int number => NativeMethods.MsiSummaryInfoSetPropertyW(summary, id, id == 1 ? 2u : 3u, number, ref time, null),
                    string text => NativeMethods.MsiSummaryInfoSetPropertyW(summary, id, 30, 0, ref time, text),
                    DateTime at => SetTime(summary, id, at),
                    _ => throw new ArgumentException($"Unsupported summary value for property {id}.", nameof(properties)),
                };
                Check(result, $"summary property {id}");
            }

            Check(NativeMethods.MsiSummaryInfoPersist(summary), "save summary information");
        }
        finally
        {
            _ = NativeMethods.MsiCloseHandle(summary);
        }

        static uint SetTime(nint summary, uint id, DateTime at)
        {
            var ticks = at.ToFileTimeUtc();
            var time = new NativeMethods.FileTime { Low = (uint)ticks, High = (uint)(ticks >> 32) };
            return NativeMethods.MsiSummaryInfoSetPropertyW(summary, id, 64, 0, ref time, null);
        }
    }

    public void Commit() => Check(NativeMethods.MsiDatabaseCommit(_handle), "commit");

    public void Dispose()
    {
        if (_handle != 0)
        {
            _ = NativeMethods.MsiCloseHandle(_handle);
            _handle = 0;
        }
    }

    public static int NullInteger => MsiNullInteger;

    private static void Check(uint result, string context)
    {
        if (result != 0)
        {
            throw new InvalidOperationException($"Windows Installer error {result} ({LastError()}) in: {context}");
        }
    }

    private static unsafe string LastError()
    {
        var record = NativeMethods.MsiGetLastErrorRecord();
        if (record == 0)
        {
            return "no details";
        }

        try
        {
            uint size = 0;
            char empty = '\0';
            _ = NativeMethods.MsiFormatRecordW(0, record, &empty, ref size);
            size++;
            var buffer = new char[size];
            fixed (char* text = buffer)
            {
                _ = NativeMethods.MsiFormatRecordW(0, record, text, ref size);
                return new string(text, 0, (int)size);
            }
        }
        finally
        {
            _ = NativeMethods.MsiCloseHandle(record);
        }
    }

    private static unsafe partial class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct FileTime
        {
            public uint Low;
            public uint High;
        }

        [LibraryImport("msi.dll", StringMarshalling = StringMarshalling.Utf16)]
        public static partial uint MsiOpenDatabaseW(string path, nint persist, out nint database);

        [LibraryImport("msi.dll", StringMarshalling = StringMarshalling.Utf16)]
        public static partial uint MsiDatabaseOpenViewW(nint database, string query, out nint view);

        [LibraryImport("msi.dll")]
        public static partial uint MsiViewExecute(nint view, nint record);

        [LibraryImport("msi.dll")]
        public static partial uint MsiViewClose(nint view);

        [LibraryImport("msi.dll")]
        public static partial nint MsiCreateRecord(uint fields);

        [LibraryImport("msi.dll", StringMarshalling = StringMarshalling.Utf16)]
        public static partial uint MsiRecordSetStringW(nint record, uint field, string? value);

        [LibraryImport("msi.dll")]
        public static partial uint MsiRecordSetInteger(nint record, uint field, int value);

        [LibraryImport("msi.dll", StringMarshalling = StringMarshalling.Utf16)]
        public static partial uint MsiRecordSetStreamW(nint record, uint field, string path);

        [LibraryImport("msi.dll")]
        public static partial uint MsiDatabaseCommit(nint database);

        [LibraryImport("msi.dll", StringMarshalling = StringMarshalling.Utf16)]
        public static partial uint MsiGetSummaryInformationW(nint database, string? path, uint updateCount, out nint summary);

        [LibraryImport("msi.dll", StringMarshalling = StringMarshalling.Utf16)]
        public static partial uint MsiSummaryInfoSetPropertyW(nint summary, uint property, uint dataType, int value, ref FileTime time, string? text);

        [LibraryImport("msi.dll")]
        public static partial uint MsiSummaryInfoPersist(nint summary);

        [LibraryImport("msi.dll")]
        public static partial nint MsiGetLastErrorRecord();

        [LibraryImport("msi.dll")]
        public static partial uint MsiFormatRecordW(nint install, nint record, char* buffer, ref uint size);

        [LibraryImport("msi.dll")]
        public static partial uint MsiCloseHandle(nint handle);
    }
}
