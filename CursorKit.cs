using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SSSPen;

/// <summary>
/// Курсоры для рисования: стрелка, кисть, перо. Формы заданы SVG-путями (те же, что в assets/cursors/*.svg),
/// цвета (внутренний и внешний) берутся из настроек. Курсор рисуется в память и превращается в .cur.
/// </summary>
internal static class CursorKit
{
    public const int Count = 3;

    // SVG path, холст 32x32
    public static readonly string[] ShapeData =
    {
        "M20.14 19.14 L6 5 L7.05 24.97",
        "M4 28 L5.48 27.65 L7.18 27.22 L8.81 26.59 L10.26 25.77 L11.35 24.61 L11.85 23.4 L12.13 22.56 L12.63 22.48 L14.47 20.65 L14.39 20.01 L17.93 16.47 L21.25 12.73 L23.8 9.62 L24.86 7.85 L24.93 7.07 L24.15 7.14 L22.38 8.2 L19.27 10.75 L15.53 14.07 L11.99 17.61 L11.35 17.53 L9.52 19.37 L9.44 19.87 L8.6 20.15 L7.39 20.65 L6.23 21.74 L5.41 23.19 L4.78 24.82 L4.35 26.52 Z",
        "M3 29 L5.19 28.36 L7.45 27.09 L9.51 24.19 L13.04 23.48 L17.28 22.07 L20.39 19.52 L22.52 15.99 L24.07 11.89 L24.92 7.08 L20.82 8.64 L17.14 10.62 L13.89 13.02 L11.34 16.13 L9.36 19.81 L7.81 22.49 L4.91 24.55 L3.64 26.81 Z",
    };

    // первая форма — линия (две палочки), остальные — залитые силуэты
    private static readonly bool[] IsStroke = { true, false, false };
    private const double StrokeBody = 2;   // толщина палочек первого курсора

    // точка, которой курсор «попадает» на экран
    private static readonly (int X, int Y)[] Hotspots = { (6, 5), (4, 28), (3, 29) };

    private static AppSettings? _settings;
    private static Cursor? _current;

    public static void Apply(AppSettings s)
    {
        _settings = s;
        _current = null;   // пересоберём при следующем обращении
    }

    public static Cursor Current => _current ??= Build();

    public static Color ParseColor(string? hex, Color fallback)
    {
        try { return (Color)ColorConverter.ConvertFromString(hex); }
        catch { return fallback; }
    }

    /// <summary>Рисует курсор: внутренний цвет и внешняя обводка заданной толщины (общий код для курсора и превью в настройках).</summary>
    public static void DrawShape(DrawingContext dc, int style, Color fill, Color outline, double outlineWidth)
    {
        Geometry geo = Geometry.Parse(ShapeData[style]);
        var outlineBrush = new SolidColorBrush(outline);
        var fillBrush = new SolidColorBrush(fill);

        if (IsStroke[style])
        {
            if (outlineWidth > 0)
                dc.DrawGeometry(null, RoundPen(outlineBrush, StrokeBody + 2 * outlineWidth), geo);
            dc.DrawGeometry(null, RoundPen(fillBrush, StrokeBody), geo);
        }
        else
        {
            if (outlineWidth > 0)
                dc.DrawGeometry(outlineBrush, RoundPen(outlineBrush, 2 * outlineWidth), geo);
            dc.DrawGeometry(fillBrush, null, geo);
        }
    }

    private static Pen RoundPen(Brush brush, double thickness) => new Pen(brush, thickness)
    {
        StartLineCap = PenLineCap.Round,
        EndLineCap = PenLineCap.Round,
        LineJoin = PenLineJoin.Round,
    };

    private static Cursor Build()
    {
        try
        {
            int style = Math.Max(0, Math.Min(Count - 1, _settings?.CursorStyle ?? 0));
            Color fill = ParseColor(_settings?.CursorFill, Colors.Black);
            Color outline = ParseColor(_settings?.CursorOutline, Colors.White);
            double outlineWidth = _settings?.CursorOutlineWidth ?? 1.5;

            const int size = 32;
            var dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
                DrawShape(dc, style, fill, outline, outlineWidth);

            var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);

            var pixels = new byte[size * size * 4];
            rtb.CopyPixels(pixels, size * 4, 0);

            return new Cursor(MakeCur(pixels, size, Hotspots[style].X, Hotspots[style].Y));
        }
        catch
        {
            return Cursors.Cross;   // запасной вариант
        }
    }

    /// <summary>Собирает файл .cur (32-битный BGRA с альфой) из пикселей Pbgra32.</summary>
    private static MemoryStream MakeCur(byte[] pbgra, int size, int hotX, int hotY)
    {
        int stride = size * 4;
        int maskStride = ((size + 31) / 32) * 4;
        int imageSize = 40 + stride * size + maskStride * size;

        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);

        // ICONDIR + ICONDIRENTRY
        w.Write((ushort)0); w.Write((ushort)2); w.Write((ushort)1);
        w.Write((byte)size); w.Write((byte)size); w.Write((byte)0); w.Write((byte)0);
        w.Write((ushort)hotX); w.Write((ushort)hotY);
        w.Write((uint)imageSize); w.Write((uint)22);

        // BITMAPINFOHEADER (высота удвоена: цвет + маска)
        w.Write(40); w.Write(size); w.Write(size * 2);
        w.Write((ushort)1); w.Write((ushort)32);
        w.Write(0); w.Write(stride * size + maskStride * size);
        w.Write(0); w.Write(0); w.Write(0); w.Write(0);

        // пиксели снизу вверх, без premultiply
        for (int y = size - 1; y >= 0; y--)
        {
            for (int x = 0; x < size; x++)
            {
                int i = (y * size + x) * 4;
                byte b = pbgra[i], g = pbgra[i + 1], r = pbgra[i + 2], a = pbgra[i + 3];
                if (a > 0 && a < 255)
                {
                    b = (byte)Math.Min(255, b * 255 / a);
                    g = (byte)Math.Min(255, g * 255 / a);
                    r = (byte)Math.Min(255, r * 255 / a);
                }
                w.Write(b); w.Write(g); w.Write(r); w.Write(a);
            }
        }

        // AND-маска: 1 = прозрачный пиксель
        for (int y = size - 1; y >= 0; y--)
        {
            var row = new byte[maskStride];
            for (int x = 0; x < size; x++)
                if (pbgra[(y * size + x) * 4 + 3] == 0)
                    row[x / 8] |= (byte)(0x80 >> (x % 8));
            w.Write(row);
        }

        w.Flush();
        ms.Position = 0;
        return ms;
    }
}
