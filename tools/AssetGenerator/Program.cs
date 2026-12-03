// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

// Generates GraphPilot's original artwork: a device screen showing three connected graph nodes, with a small
// check badge, on a navy tile with a muted blue sphere. The palette matches CombPilot's icon and README art (sand
// paper, muted blue, navy). The design is defined entirely by the geometry below, so its provenance is this file.
// (Rendering and ICO-writing approach adapted from CombPilot, same author, Apache-2.0.)

using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GraphPilot.Tools.AssetGenerator;

internal static class Program
{
    // Palette shared with CombPilot (docs/images/src/theme.css there).
    private static readonly Color Navy = Color.FromRgb(0x1E, 0x2C, 0x3A);
    private static readonly Color NavyLight = Color.FromRgb(0x27, 0x3A, 0x4D);
    private static readonly Color Blue = Color.FromRgb(0x3F, 0x64, 0x85);
    private static readonly Color BlueLight = Color.FromRgb(0x55, 0x7A, 0x9B);
    private static readonly Color Mist = Color.FromRgb(0xA9, 0xBC, 0xCB);
    private static readonly Color Paper = Color.FromRgb(0xF4, 0xEF, 0xE3);
    private static readonly Color Muted = Color.FromRgb(0x6E, 0x6A, 0x5C);
    private static readonly Color Ink = Color.FromRgb(0x2B, 0x2A, 0x25);

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 1)
        {
            Console.Error.WriteLine("Usage: AssetGenerator <output folder>");
            return 2;
        }

        var output = Path.GetFullPath(args[0]);
        Directory.CreateDirectory(output);
        Save(RenderIcon(256), Path.Combine(output, "AppIcon.png"));
        WriteIco(Path.Combine(output, "AppIcon.ico"), [16, 20, 24, 32, 40, 48, 64, 256]);
        Console.WriteLine($"Assets written to {output}");
        return 0;
    }

    private static RenderTargetBitmap RenderIcon(int size)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            DrawIcon(dc, new Rect(0, 0, size, size), detailed: size >= 32);
        }

        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private static void DrawIcon(DrawingContext dc, Rect bounds, bool detailed)
    {
        double X(double u) => bounds.X + (u * bounds.Width);
        double Y(double v) => bounds.Y + (v * bounds.Height);
        double S(double u) => u * bounds.Width;

        // Navy tile with one muted blue sphere in the top right, as in CombPilot's icon.
        var radius = bounds.Width * 0.22;
        var tileShape = new RectangleGeometry(bounds, radius, radius);
        tileShape.Freeze();
        var tile = new LinearGradientBrush(NavyLight, Navy, new Point(0, 0), new Point(1, 1));
        tile.Freeze();
        dc.DrawGeometry(tile, null, tileShape);
        if (bounds.Width >= 40)
        {
            var sphere = new RadialGradientBrush(BlueLight, Blue) { GradientOrigin = new Point(0.3, 0.3), Center = new Point(0.4, 0.4) };
            sphere.Freeze();
            dc.PushClip(tileShape);
            dc.DrawEllipse(sphere, null, new Point(X(0.90), Y(0.08)), S(0.36), S(0.36));
            dc.Pop();
        }

        // Device: a screen with a thin stand, in sand paper.
        var white = Solid(Paper);
        var screen = new Rect(X(0.17), Y(0.20), S(0.66), S(0.46));
        dc.DrawRoundedRectangle(white, null, screen, S(0.05), S(0.05));
        dc.DrawRoundedRectangle(white, null, new Rect(X(0.44), Y(0.66), S(0.12), S(0.09)), 0, 0);
        dc.DrawRoundedRectangle(white, null, new Rect(X(0.32), Y(0.74), S(0.36), S(0.06)), S(0.03), S(0.03));

        // Graph on the screen: three nodes joined by edges.
        var a = new Point(X(0.32), Y(0.52));
        var b = new Point(X(0.50), Y(0.32));
        var c = new Point(X(0.68), Y(0.50));
        var edge = new Pen(Solid(Color.FromArgb(0x99, Muted.R, Muted.G, Muted.B)), S(detailed ? 0.035 : 0.05))
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        edge.Freeze();
        dc.DrawLine(edge, a, b);
        dc.DrawLine(edge, b, c);
        if (detailed)
        {
            dc.DrawLine(edge, a, c);
        }

        var node = S(detailed ? 0.062 : 0.08);
        dc.DrawEllipse(Solid(BlueLight), null, a, node, node);
        dc.DrawEllipse(Solid(Blue), null, b, node, node);
        dc.DrawEllipse(Solid(Ink), null, c, node, node);

        // Check badge: the action succeeded.
        if (detailed)
        {
            var centre = new Point(X(0.78), Y(0.74));
            dc.DrawEllipse(Solid(Mist), new Pen(Solid(Navy), S(0.03)), centre, S(0.12), S(0.12));
            var tick = new Pen(Solid(Navy), S(0.035)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            tick.Freeze();
            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
            {
                context.BeginFigure(new Point(X(0.725), Y(0.745)), isFilled: false, isClosed: false);
                context.LineTo(new Point(X(0.765), Y(0.785)), isStroked: true, isSmoothJoin: true);
                context.LineTo(new Point(X(0.835), Y(0.705)), isStroked: true, isSmoothJoin: true);
            }

            geometry.Freeze();
            dc.DrawGeometry(null, tick, geometry);
        }
    }

    private static SolidColorBrush Solid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static byte[] Encode(BitmapSource bitmap)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static void Save(BitmapSource bitmap, string path)
    {
        File.WriteAllBytes(path, Encode(bitmap));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {Path.GetFileName(path)} ({bitmap.PixelWidth}x{bitmap.PixelHeight})"));
    }

    /// <summary>Writes an ICO file whose images are stored as PNG (supported since Windows Vista).</summary>
    private static void WriteIco(string path, int[] sizes)
    {
        var images = sizes.Select(s => Encode(RenderIcon(s))).ToArray();
        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)sizes.Length);

        var offset = 6 + (16 * sizes.Length);
        for (var i = 0; i < sizes.Length; i++)
        {
            writer.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            writer.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            writer.Write((byte)0);
            writer.Write((byte)0);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            writer.Write(images[i].Length);
            writer.Write(offset);
            offset += images[i].Length;
        }

        foreach (var image in images)
        {
            writer.Write(image);
        }

        Console.WriteLine($"  {Path.GetFileName(path)} ({string.Join(", ", sizes)})");
    }
}
