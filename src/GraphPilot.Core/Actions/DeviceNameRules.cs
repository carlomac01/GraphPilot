// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using GraphPilot.Core.Models;

namespace GraphPilot.Core.Actions;

public sealed record NameCheck(bool IsAllowed, string? Problem, string? Warning);

/// <summary>
/// Device-name rules based on Microsoft's "Rename a device in Intune" documentation.
/// Hard limits block the change; softer guidance is reported as a warning.
/// </summary>
public static partial class DeviceNameRules
{
    public const int MaxLength = 63;
    public const int NetBiosLength = 15;

    public static NameCheck Check(ManagedDeviceInfo device, string proposedName)
    {
        ArgumentNullException.ThrowIfNull(device);
        if (string.IsNullOrWhiteSpace(proposedName))
        {
            return new NameCheck(false, "The new name is empty.", null);
        }

        if (proposedName.Any(char.IsControl))
        {
            return new NameCheck(false, "The new name contains control characters.", null);
        }

        if (proposedName.Length > MaxLength)
        {
            return new NameCheck(false, $"The new name is longer than {MaxLength} characters.", null);
        }

        switch (device.Platform)
        {
            case DevicePlatform.Windows:
                if (!DocumentedCharacters().IsMatch(proposedName))
                {
                    return new NameCheck(false, "Windows names may only contain letters, numbers and hyphens (no spaces).", null);
                }

                if (proposedName.All(char.IsAsciiDigit))
                {
                    return new NameCheck(false, "Windows names can't be only numbers.", null);
                }

                return proposedName.Length > NetBiosLength
                    ? new NameCheck(true, null, $"Longer than {NetBiosLength} characters: NetBIOS and on-premises AD use only the first {NetBiosLength}.")
                    : new NameCheck(true, null, null);

            case DevicePlatform.IOS when device.IsSupervised != true:
                return new NameCheck(false, "iOS/iPadOS devices can only be renamed when supervised.", null);

            case DevicePlatform.IOS:
            case DevicePlatform.MacOS:
            case DevicePlatform.Android:
                if (!proposedName.Any(c => char.IsAsciiLetter(c) || c == '-'))
                {
                    return new NameCheck(false, "The name must contain at least one letter or hyphen.", null);
                }

                return DocumentedCharacters().IsMatch(proposedName)
                    ? new NameCheck(true, null, null)
                    : new NameCheck(true, null, "Microsoft documents letters, numbers and hyphens for this platform; other characters such as spaces may be rejected.");

            default:
                return new NameCheck(false, "Rename isn't supported for this platform.", null);
        }
    }

    [GeneratedRegex("^[A-Za-z0-9-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex DocumentedCharacters();
}
