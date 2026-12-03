// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using GraphPilot.Core.Models;

namespace GraphPilot.Core.Actions;

/// <summary>
/// A device-naming template. Supported tokens:
/// <list type="bullet">
/// <item><c>{serial}</c> full serial number</item>
/// <item><c>{serial:-N}</c> last N characters of the serial</item>
/// <item><c>{serial:N+}</c> serial from character index N onwards (skips the first N characters)</item>
/// <item><c>{serial:N}</c> first N characters of the serial</item>
/// <item><c>{user}</c> part of the primary user's UPN before '@'</item>
/// <item><c>{seq}</c> or <c>{seq:N}</c> position in the plan, zero-padded to N digits</item>
/// </list>
/// Text outside braces is used literally.
/// </summary>
public sealed partial class NameTemplate
{
    private readonly List<Segment> _segments;

    private NameTemplate(string text, List<Segment> segments)
    {
        Text = text;
        _segments = segments;
    }

    public string Text { get; }

    public bool UsesSerial => _segments.Any(s => s.Kind == TokenKind.Serial);

    public bool UsesUser => _segments.Any(s => s.Kind == TokenKind.User);

    /// <summary>True when the template is exactly what the Intune admin center bulk rename supports: literal text plus the full serial.</summary>
    public bool IsPortalCompatible =>
        _segments.All(s => s.Kind == TokenKind.Literal || (s.Kind == TokenKind.Serial && s.SerialMode == SerialMode.Full));

    /// <summary>The equivalent Intune admin center template, when <see cref="IsPortalCompatible"/>.</summary>
    public string? ToPortalTemplate()
    {
        if (!IsPortalCompatible || !UsesSerial)
        {
            return null;
        }

        var builder = new StringBuilder();
        foreach (var segment in _segments)
        {
            builder.Append(segment.Kind == TokenKind.Literal ? segment.Literal : "{{serialnumber}}");
        }

        return builder.ToString();
    }

    public static bool TryParse(string? text, out NameTemplate? template, out string? error)
    {
        template = null;
        error = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "Enter a naming template, for example LT-25{serial:4+}.";
            return false;
        }

        var segments = new List<Segment>();
        var position = 0;
        foreach (Match match in TokenPattern().Matches(text))
        {
            if (match.Index > position)
            {
                segments.Add(Segment.Of(text[position..match.Index]));
            }

            var segment = ParseToken(match.Groups["name"].Value, match.Groups["arg"].Success ? match.Groups["arg"].Value : null, out error);
            if (segment is null)
            {
                return false;
            }

            segments.Add(segment);
            position = match.Index + match.Length;
        }

        if (position < text.Length)
        {
            segments.Add(Segment.Of(text[position..]));
        }

        if (segments.Any(s => s.Kind == TokenKind.Literal && (s.Literal!.Contains('{', StringComparison.Ordinal) || s.Literal.Contains('}', StringComparison.Ordinal))))
        {
            error = "Unrecognised token. Use {serial}, {serial:-6}, {serial:4+}, {serial:6}, {user} or {seq:3}.";
            return false;
        }

        template = new NameTemplate(text, segments);
        return true;
    }

    /// <summary>Renders the name for a device, or returns null with a reason when data is missing.</summary>
    public string? Render(ManagedDeviceInfo device, int sequence, out string? problem)
    {
        ArgumentNullException.ThrowIfNull(device);
        problem = null;
        var builder = new StringBuilder();
        foreach (var segment in _segments)
        {
            switch (segment.Kind)
            {
                case TokenKind.Literal:
                    builder.Append(segment.Literal);
                    break;
                case TokenKind.Serial:
                    var serial = device.SerialNumber?.Trim();
                    if (string.IsNullOrEmpty(serial))
                    {
                        problem = "Device has no serial number.";
                        return null;
                    }

                    var part = segment.Slice(serial, out problem);
                    if (part is null)
                    {
                        return null;
                    }

                    builder.Append(part);
                    break;
                case TokenKind.User:
                    var upn = device.UserPrincipalName;
                    var at = upn?.IndexOf('@', StringComparison.Ordinal) ?? -1;
                    if (string.IsNullOrWhiteSpace(upn) || at == 0)
                    {
                        problem = "Device has no primary user.";
                        return null;
                    }

                    builder.Append(at > 0 ? upn[..at] : upn);
                    break;
                case TokenKind.Sequence:
                    builder.Append(sequence.ToString(new string('0', Math.Max(1, segment.Number)), CultureInfo.InvariantCulture));
                    break;
            }
        }

        return builder.ToString();
    }

    private static Segment? ParseToken(string name, string? argument, out string? error)
    {
        error = null;
        switch (name.ToLowerInvariant())
        {
            case "serial":
                if (argument is null)
                {
                    return new Segment(TokenKind.Serial, null, SerialMode.Full, 0);
                }

                var arg = argument.Trim();
                if (arg.StartsWith('-') && TryCount(arg[1..], out var last))
                {
                    return new Segment(TokenKind.Serial, null, SerialMode.Last, last);
                }

                if (arg.EndsWith('+') && int.TryParse(arg[..^1], NumberStyles.None, CultureInfo.InvariantCulture, out var skip) && skip is >= 0 and <= 63)
                {
                    return new Segment(TokenKind.Serial, null, SerialMode.From, skip);
                }

                if (TryCount(arg, out var first))
                {
                    return new Segment(TokenKind.Serial, null, SerialMode.First, first);
                }

                error = $"Invalid serial option '{argument}'. Use {{serial:-6}} (last 6), {{serial:4+}} (skip 4) or {{serial:6}} (first 6).";
                return null;
            case "user" when argument is null:
                return new Segment(TokenKind.User, null, SerialMode.Full, 0);
            case "seq":
                if (argument is null)
                {
                    return new Segment(TokenKind.Sequence, null, SerialMode.Full, 1);
                }

                if (TryCount(argument.Trim(), out var digits) && digits <= 6)
                {
                    return new Segment(TokenKind.Sequence, null, SerialMode.Full, digits);
                }

                error = "Sequence padding must be between 1 and 6, for example {seq:3}.";
                return null;
            default:
                error = $"Unknown token '{{{name}{(argument is null ? string.Empty : ":" + argument)}}}'. Use {{serial}}, {{user}} or {{seq}}.";
                return null;
        }
    }

    private static bool TryCount(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value is >= 1 and <= 63;

    [GeneratedRegex(@"\{(?<name>[A-Za-z]+)(:(?<arg>[^{}]*))?\}", RegexOptions.CultureInvariant)]
    private static partial Regex TokenPattern();

    private enum TokenKind
    {
        Literal,
        Serial,
        User,
        Sequence,
    }

    private enum SerialMode
    {
        Full,
        Last,
        From,
        First,
    }

    private sealed record Segment(TokenKind Kind, string? Literal, SerialMode SerialMode, int Number)
    {
        public static Segment Of(string literal) => new(TokenKind.Literal, literal, SerialMode.Full, 0);

        public string? Slice(string serial, out string? problem)
        {
            problem = null;
            switch (SerialMode)
            {
                case SerialMode.Last:
                    return serial.Length <= Number ? serial : serial[^Number..];
                case SerialMode.First:
                    return serial.Length <= Number ? serial : serial[..Number];
                case SerialMode.From:
                    if (serial.Length <= Number)
                    {
                        problem = $"Serial '{serial}' is too short to skip {Number} characters.";
                        return null;
                    }

                    return serial[Number..];
                default:
                    return serial;
            }
        }
    }
}
