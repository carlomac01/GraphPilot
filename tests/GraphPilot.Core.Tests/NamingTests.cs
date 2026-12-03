// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using GraphPilot.Core.Actions;

namespace GraphPilot.Core.Tests;

public class NameTemplateTests
{
    [Theory]
    [InlineData("LT-25{serial:4+}", "0F12345ABCDE", "LT-25345ABCDE")]
    [InlineData("LT-{serial:-6}", "0F12345ABCDE", "LT-5ABCDE")]
    [InlineData("LT-{serial:4}", "0F12345ABCDE", "LT-0F12")]
    [InlineData("{serial}", "0F12345ABCDE", "0F12345ABCDE")]
    [InlineData("X{serial:-20}", "ABC", "XABC")]
    public void RendersSerialTokens(string template, string serial, string expected)
    {
        Assert.True(NameTemplate.TryParse(template, out var parsed, out var error), error);
        var name = parsed!.Render(TestDevices.Windows(serial: serial), 1, out var problem);
        Assert.Null(problem);
        Assert.Equal(expected, name);
    }

    [Fact]
    public void RendersUserAndSequence()
    {
        Assert.True(NameTemplate.TryParse("SLS-{user}-{seq:3}", out var parsed, out _));
        Assert.Equal("SLS-1234-007", parsed!.Render(TestDevices.Windows(upn: "1234@northbridge.example"), 7, out _));
    }

    [Fact]
    public void ReportsMissingDataInsteadOfGuessing()
    {
        Assert.True(NameTemplate.TryParse("A{serial:4+}", out var parsed, out _));
        Assert.Null(parsed!.Render(TestDevices.Windows(serial: null), 1, out var noSerial));
        Assert.Contains("no serial", noSerial, StringComparison.OrdinalIgnoreCase);
        Assert.Null(parsed.Render(TestDevices.Windows(serial: "ABC"), 1, out var tooShort));
        Assert.Contains("too short", tooShort, StringComparison.OrdinalIgnoreCase);

        Assert.True(NameTemplate.TryParse("{user}", out var user, out _));
        Assert.Null(user!.Render(TestDevices.Windows(upn: null), 1, out var noUser));
        Assert.NotNull(noUser);
    }

    [Theory]
    [InlineData("")]
    [InlineData("A{bogus}")]
    [InlineData("A{serial:abc}")]
    [InlineData("A{serial")]
    [InlineData("A{seq:9}")]
    public void RejectsInvalidTemplates(string text)
    {
        Assert.False(NameTemplate.TryParse(text, out _, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void PortalCompatibilityOnlyForFullSerial()
    {
        var full = TestDevices.Template("SPARE-{serial}");
        var sliced = TestDevices.Template("SPARE-{serial:-6}");
        Assert.Equal("SPARE-{{serialnumber}}", full.ToPortalTemplate());
        Assert.Null(sliced.ToPortalTemplate());
    }
}

public class DeviceNameRulesTests
{
    [Theory]
    [InlineData("LT-25ABC", true, null)]
    [InlineData("Has Space", false, "letters, numbers and hyphens")]
    [InlineData("under_score", false, "letters, numbers and hyphens")]
    [InlineData("123456", false, "only numbers")]
    public void WindowsRules(string name, bool allowed, string? problemFragment)
    {
        var check = DeviceNameRules.Check(TestDevices.Windows(), name);
        Assert.Equal(allowed, check.IsAllowed);
        if (problemFragment is not null)
        {
            Assert.Contains(problemFragment, check.Problem, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void WindowsNameLongerThan15IsAllowedWithNetBiosWarning()
    {
        var check = DeviceNameRules.Check(TestDevices.Windows(), "ABCDEFGHIJKLMNOP");
        Assert.True(check.IsAllowed);
        Assert.Contains("NetBIOS", check.Warning, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsOverlongAndControlCharacters()
    {
        Assert.False(DeviceNameRules.Check(TestDevices.Mac(), new string('a', 64)).IsAllowed);
        Assert.False(DeviceNameRules.Check(TestDevices.Mac(), "bad\nname").IsAllowed);
    }

    [Fact]
    public void IosRequiresSupervision()
    {
        Assert.False(DeviceNameRules.Check(TestDevices.Ipad(supervised: false), "Spare-iPad-01").IsAllowed);
        Assert.False(DeviceNameRules.Check(TestDevices.Ipad(supervised: null), "Spare-iPad-01").IsAllowed);
        Assert.True(DeviceNameRules.Check(TestDevices.Ipad(supervised: true), "Spare-iPad-01").IsAllowed);
    }

    [Fact]
    public void AppleSpacesAreAllowedWithWarning()
    {
        var check = DeviceNameRules.Check(TestDevices.Mac(), "Spare Laptop 01");
        Assert.True(check.IsAllowed);
        Assert.NotNull(check.Warning);
    }
}

public class RenameMappingTests
{
    [Fact]
    public void ParsesCommaAndTabWithHeaderAndComments()
    {
        var result = RenameMapping.Parse("serial,name\r\n# spare pool\nAAA111,Spare Laptop 01\nBBB222\tSpare Laptop 02\n\n\"CCC333\",\"Spare, Office\"");
        Assert.Empty(result.Errors);
        Assert.Equal(3, result.Map.Count);
        Assert.Equal("Spare Laptop 02", result.Map["bbb222"]);
        Assert.Equal("Spare, Office", result.Map["CCC333"]);
    }

    [Fact]
    public void ReportsMalformedAndDuplicateLines()
    {
        var result = RenameMapping.Parse("AAA111,One\nnoseparator\nAAA111,Two\n,Missing serial");
        Assert.Single(result.Map);
        Assert.Equal(3, result.Errors.Count);
    }

    [Fact]
    public void HeaderIsOnlySkippedOnFirstDataLine()
    {
        var result = RenameMapping.Parse("AAA111,One\nserial,Device named serial");
        Assert.Equal(2, result.Map.Count);
    }
}
