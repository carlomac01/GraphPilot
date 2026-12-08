// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;

namespace GraphPilot.Installer;

/// <summary>
/// The .msi that GraphPilot's Setup.exe carries. The file is laid out as
/// [setup program][.msi][.msi length: Int64, little-endian][the 8 ASCII bytes "GPSETUP1"].
/// </summary>
internal static class Payload
{
    public const int FooterSize = 16;

    private static ReadOnlySpan<byte> Magic => "GPSETUP1"u8;

    /// <summary>The 16-byte footer for a payload of <paramref name="length"/> bytes.</summary>
    public static byte[] CreateFooter(long length)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);
        var footer = new byte[FooterSize];
        BinaryPrimitives.WriteInt64LittleEndian(footer, length);
        Magic.CopyTo(footer.AsSpan(8));
        return footer;
    }

    /// <summary>Reads a footer: where the payload starts and how long it is, or false if the footer is not valid.</summary>
    public static bool TryLocate(ReadOnlySpan<byte> footer, long fileLength, out long offset, out long length)
    {
        offset = 0;
        length = 0;
        if (footer.Length != FooterSize || fileLength < FooterSize || !footer[8..].SequenceEqual(Magic))
        {
            return false;
        }

        var size = BinaryPrimitives.ReadInt64LittleEndian(footer);
        if (size <= 0 || size > fileLength - FooterSize)
        {
            return false;
        }

        length = size;
        offset = fileLength - FooterSize - size;
        return true;
    }

    /// <summary>Writes <paramref name="output"/>: the setup program with the .msi and footer appended.</summary>
    public static void Append(string setupProgram, string msi, string output)
    {
        File.Copy(setupProgram, output, overwrite: true);
        using var target = new FileStream(output, FileMode.Append, FileAccess.Write);
        long length;
        using (var source = File.OpenRead(msi))
        {
            length = source.Length;
            source.CopyTo(target);
        }

        target.Write(CreateFooter(length));
    }

    /// <summary>Copies the payload of <paramref name="container"/> to the new file <paramref name="destination"/>.</summary>
    public static void Extract(string container, string destination)
    {
        using var stream = new FileStream(container, FileMode.Open, FileAccess.Read, FileShare.Read);
        var footer = new byte[FooterSize];
        if (stream.Length >= FooterSize)
        {
            stream.Seek(-FooterSize, SeekOrigin.End);
            stream.ReadExactly(footer);
        }

        if (!TryLocate(footer, stream.Length, out var offset, out var length))
        {
            throw new InvalidDataException("This setup file is incomplete or damaged. Download it again.");
        }

        stream.Seek(offset, SeekOrigin.Begin);
        using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write);
        var buffer = new byte[81920];
        var remaining = length;
        while (remaining > 0)
        {
            var read = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
            if (read == 0)
            {
                throw new InvalidDataException("This setup file is incomplete or damaged. Download it again.");
            }

            output.Write(buffer, 0, read);
            remaining -= read;
        }
    }
}
