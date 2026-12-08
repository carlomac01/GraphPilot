// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text;

namespace GraphPilot.Installer;

/// <summary>Identifiers that stay the same from build to build, as Windows Installer needs.</summary>
internal static class StableIds
{
    /// <summary>
    /// A name-based GUID (RFC 9562 version 8, SHA-256): the same namespace and name always give the same GUID, so a file
    /// keeps its component ID and a version keeps its product code between builds.
    /// </summary>
    public static Guid NameBased(Guid nameSpace, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var nameBytes = Encoding.UTF8.GetBytes(name);
        var input = new byte[16 + nameBytes.Length];
        nameSpace.TryWriteBytes(input.AsSpan(0, 16), bigEndian: true, out _);
        nameBytes.CopyTo(input, 16);

        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(input, hash);
        hash[6] = (byte)((hash[6] & 0x0F) | 0x80); // version 8
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80); // RFC 9562 variant
        return new Guid(hash[..16], bigEndian: true);
    }

    /// <summary>The form Windows Installer stores GUIDs in: upper case, in braces.</summary>
    public static string Braced(Guid id) => id.ToString("B").ToUpperInvariant();

    /// <summary>
    /// A file or folder name in the "short|long" form Windows Installer expects. The short (8.3) part is generated from a
    /// counter, so it is always valid and unique; Windows uses the long name.
    /// </summary>
    public static string ShortLong(char prefix, int index, string longName)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, 9_999_999);
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{prefix}{index:D7}|{longName}");
    }

    /// <summary>Checks a version is one Windows Installer accepts: major.minor.build, at most 255.255.65535.</summary>
    public static bool IsValidProductVersion(string version)
    {
        var parts = (version ?? string.Empty).Split('.');
        return parts.Length == 3 &&
            byte.TryParse(parts[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _) &&
            byte.TryParse(parts[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _) &&
            ushort.TryParse(parts[2], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _);
    }
}
