using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PixelLyrics.Probe;

internal static class AppIcon
{
    // 与新版 Nothing / Teenage Engineering 炭黑点阵硬件风格保持一致的 3×3 暖琥珀点阵图标。
    private static readonly int[] LitMatrix = [1, 1, 0, 1, 0, 1, 1, 1, 0];

    public static DrawingImage CreateImage()
    {
        var group = new DrawingGroup();

        // 外层炭黑哑光机身圆角底座
        var bezelBrush = new SolidColorBrush(Color.FromRgb(0x0D, 0x0E, 0x11));
        var rimPen = new Pen(new SolidColorBrush(Color.FromRgb(0x2B, 0x30, 0x3A)), 8);
        group.Children.Add(new GeometryDrawing(
            bezelBrush,
            rimPen,
            new RectangleGeometry(new Rect(12, 12, 232, 232), 52, 52)));

        // 内层深邃凹槽
        var cavityBrush = new SolidColorBrush(Color.FromRgb(0x14, 0x17, 0x1E));
        group.Children.Add(new GeometryDrawing(
            cavityBrush,
            null,
            new RectangleGeometry(new Rect(36, 36, 184, 184), 34, 34)));

        // 3×3 圆形 LED 点阵（暖琥珀发光点 + 暗色未亮凹孔）
        var glowBrush = new SolidColorBrush(Color.FromArgb(0x48, 0xFF, 0x8A, 0x3D));
        var litBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0x3D));
        var coreBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0xBA, 0x7A));
        var offBrush = new SolidColorBrush(Color.FromRgb(0x28, 0x2D, 0x38));

        double[] centers = [76, 128, 180];
        for (int row = 0; row < 3; row++)
        {
            for (int col = 0; col < 3; col++)
            {
                var pt = new Point(centers[col], centers[row]);
                bool lit = LitMatrix[row * 3 + col] == 1;
                if (lit)
                {
                    group.Children.Add(new GeometryDrawing(glowBrush, null, new EllipseGeometry(pt, 25, 25)));
                    group.Children.Add(new GeometryDrawing(litBrush, null, new EllipseGeometry(pt, 18, 18)));
                    group.Children.Add(new GeometryDrawing(coreBrush, null, new EllipseGeometry(pt, 9, 9)));
                }
                else
                {
                    group.Children.Add(new GeometryDrawing(offBrush, null, new EllipseGeometry(pt, 14, 14)));
                }
            }
        }

        // 底部暖琥珀氛围灯带微光（呼应 Halo PixelBar 实体灯带）
        var stripBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0x3D));
        group.Children.Add(new GeometryDrawing(
            stripBrush,
            null,
            new RectangleGeometry(new Rect(76, 224, 104, 8), 4, 4)));

        group.Freeze();
        return new DrawingImage(group);
    }

    public static System.Drawing.Icon CreateTrayIcon()
    {
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
            drawing.DrawImage(CreateImage(), new Rect(0, 0, 32, 32));
        var bitmap = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var pixels = new MemoryStream();
        png.Save(pixels);
        using var iconData = new MemoryStream();
        using (var writer = new BinaryWriter(iconData, System.Text.Encoding.UTF8, true))
        {
            writer.Write((ushort)0); writer.Write((ushort)1); writer.Write((ushort)1);
            writer.Write((byte)32); writer.Write((byte)32); writer.Write((byte)0); writer.Write((byte)0);
            writer.Write((ushort)1); writer.Write((ushort)32);
            writer.Write((uint)pixels.Length); writer.Write((uint)22);
            writer.Write(pixels.ToArray());
        }
        iconData.Position = 0;
        using var icon = new System.Drawing.Icon(iconData);
        return (System.Drawing.Icon)icon.Clone();
    }
}
