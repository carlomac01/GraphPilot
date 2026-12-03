// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

namespace GraphPilot.Core.Actions;

/// <summary>
/// Parses a pasted "serial number → new name" list. Each line is <c>SERIAL,New name</c> or tab-separated.
/// Blank lines and lines starting with '#' are ignored; a header line "serial,..." is skipped.
/// </summary>
public static class RenameMapping
{
    public const int MaxEntries = 5000;

    public sealed record ParseResult(IReadOnlyDictionary<string, string> Map, IReadOnlyList<string> Errors);

    public static ParseResult Parse(string? text)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(text))
        {
            return new ParseResult(map, ["Paste at least one line in the form SERIAL,New name."]);
        }

        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim().TrimEnd('\r');
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var separator = line.IndexOf('\t', StringComparison.Ordinal);
            if (separator < 0)
            {
                separator = line.IndexOf(',', StringComparison.Ordinal);
            }

            if (separator <= 0 || separator == line.Length - 1)
            {
                errors.Add($"Line {i + 1}: expected SERIAL,New name.");
                continue;
            }

            var serial = line[..separator].Trim().Trim('"');
            var name = line[(separator + 1)..].Trim().Trim('"');
            var isHeader = map.Count == 0 && errors.Count == 0 &&
                (serial.Equals("serial", StringComparison.OrdinalIgnoreCase) || serial.Equals("serialnumber", StringComparison.OrdinalIgnoreCase));
            if (isHeader)
            {
                continue;
            }

            if (serial.Length == 0 || name.Length == 0)
            {
                errors.Add($"Line {i + 1}: serial and name are both required.");
                continue;
            }

            if (!map.TryAdd(serial, name))
            {
                errors.Add($"Line {i + 1}: serial {serial} appears more than once.");
            }

            if (map.Count > MaxEntries)
            {
                errors.Add($"More than {MaxEntries} entries; split the list.");
                break;
            }
        }

        return new ParseResult(map, errors);
    }
}
