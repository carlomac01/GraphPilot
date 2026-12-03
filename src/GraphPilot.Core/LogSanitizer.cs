// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace GraphPilot.Core;

/// <summary>
/// Last line of defence before text is logged: redacts e-mail-like values (UPNs can appear inside
/// Microsoft error messages) and flattens line breaks so external text can't forge log lines.
/// </summary>
public static partial class LogSanitizer
{
    public const string RedactedEmail = "<redacted-email>";

    public static string Clean(string? message)
    {
        if (string.IsNullOrEmpty(message))
        {
            return string.Empty;
        }

        var redacted = EmailPattern().Replace(message, RedactedEmail);
        return redacted.Replace("\r\n", " ", StringComparison.Ordinal).Replace('\r', ' ').Replace('\n', ' ');
    }

    [GeneratedRegex(@"[A-Za-z0-9_%+\-][A-Za-z0-9._%+\-']*@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex EmailPattern();
}
