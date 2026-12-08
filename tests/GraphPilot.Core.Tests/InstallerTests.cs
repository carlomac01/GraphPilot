// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using GraphPilot.Installer;

namespace GraphPilot.Core.Tests;

public sealed class InstallerTests
{
    private static readonly Guid Namespace = new("e261fd7e-850c-4251-b961-f8303f576942");

    [Fact]
    public void NameBasedIdsAreStableAndDistinct()
    {
        var first = StableIds.NameBased(Namespace, "component:x64:graphpilot.exe");
        Assert.Equal(first, StableIds.NameBased(Namespace, "component:x64:graphpilot.exe"));
        Assert.NotEqual(first, StableIds.NameBased(Namespace, "component:arm64:graphpilot.exe"));
        Assert.NotEqual(first, StableIds.NameBased(Guid.NewGuid(), "component:x64:graphpilot.exe"));
    }

    [Fact]
    public void NameBasedIdsAreVersion8WithTheRfcVariant()
    {
        var text = StableIds.NameBased(Namespace, "product:x64:1.0.0").ToString("D");
        Assert.Equal('8', text[14]);
        Assert.Contains(text[19], "89ab");
    }

    [Fact]
    public void BracedIsUpperCaseInBraces()
    {
        Assert.Equal("{A549390E-AFD4-4E2B-BDCE-762089AF1DFE}", StableIds.Braced(new Guid("a549390e-afd4-4e2b-bdce-762089af1dfe")));
    }

    [Fact]
    public void ShortLongNamesAreValid83()
    {
        Assert.Equal("F0000012|Microsoft.Windows.SDK.NET.dll", StableIds.ShortLong('F', 12, "Microsoft.Windows.SDK.NET.dll"));
        Assert.Throws<ArgumentOutOfRangeException>(() => StableIds.ShortLong('F', 10_000_000, "x"));
    }

    [Theory]
    [InlineData("1.0.0", true)]
    [InlineData("255.255.65535", true)]
    [InlineData("256.0.0", false)]
    [InlineData("1.0", false)]
    [InlineData("1.0.0.0", false)]
    [InlineData("1.0.-1", false)]
    [InlineData("1.0.0-beta", false)]
    public void ProductVersionsFollowWindowsInstallerLimits(string version, bool valid)
    {
        Assert.Equal(valid, StableIds.IsValidProductVersion(version));
    }

    [Fact]
    public void PayloadRoundTrips()
    {
        var folder = Directory.CreateTempSubdirectory("gp-payload-").FullName;
        try
        {
            var setup = Path.Combine(folder, "setup.exe");
            var msi = Path.Combine(folder, "app.msi");
            var bundle = Path.Combine(folder, "bundle.exe");
            var extracted = Path.Combine(folder, "extracted.msi");
            File.WriteAllBytes(setup, [1, 2, 3, 4, 5]);
            var msiBytes = Enumerable.Range(0, 200_000).Select(i => (byte)(i * 7)).ToArray();
            File.WriteAllBytes(msi, msiBytes);

            Payload.Append(setup, msi, bundle);
            Payload.Extract(bundle, extracted);

            Assert.Equal(5 + msiBytes.Length + Payload.FooterSize, new FileInfo(bundle).Length);
            Assert.Equal(msiBytes, File.ReadAllBytes(extracted));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void DamagedOrMissingPayloadIsRejected()
    {
        var footer = Payload.CreateFooter(100);
        Assert.True(Payload.TryLocate(footer, 1000, out var offset, out var length));
        Assert.Equal(884, offset);
        Assert.Equal(100, length);

        Assert.False(Payload.TryLocate(footer, 50, out _, out _)); // longer than the file
        footer[^1] = (byte)'X';
        Assert.False(Payload.TryLocate(footer, 1000, out _, out _)); // wrong magic

        var folder = Directory.CreateTempSubdirectory("gp-payload-").FullName;
        try
        {
            var plain = Path.Combine(folder, "plain.exe");
            File.WriteAllBytes(plain, new byte[64]);
            Assert.Throws<InvalidDataException>(() => Payload.Extract(plain, Path.Combine(folder, "out.msi")));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
