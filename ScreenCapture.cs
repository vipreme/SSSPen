using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;

namespace SSSPen;

internal static class ScreenCapture
{
    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int w, int h);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dest, int x, int y, int w, int h, IntPtr src, int x1, int y1, int rop);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);

    private const int SRCCOPY = 0x00CC0020;
    private const int CAPTUREBLT = 0x40000000;   // захватывать и прозрачные (layered) окна — наш оверлей с рисунками

    public static System.Drawing.Bitmap CaptureRect(int x, int y, int w, int h)
    {
        IntPtr screen = GetDC(IntPtr.Zero);
        IntPtr mem = CreateCompatibleDC(screen);
        IntPtr hbm = CreateCompatibleBitmap(screen, w, h);
        IntPtr old = SelectObject(mem, hbm);
        try
        {
            if (!BitBlt(mem, 0, 0, w, h, screen, x, y, SRCCOPY | CAPTUREBLT))
                throw new InvalidOperationException("BitBlt failed");

            SelectObject(mem, old);
            old = IntPtr.Zero;

            using var tmp = System.Drawing.Bitmap.FromHbitmap(hbm);
            var bmp = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using var g = System.Drawing.Graphics.FromImage(bmp);
            g.DrawImageUnscaled(tmp, 0, 0);
            return bmp;
        }
        finally
        {
            if (old != IntPtr.Zero) SelectObject(mem, old);
            DeleteObject(hbm);
            DeleteDC(mem);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    /// <summary>Все мониторы целиком.</summary>
    public static System.Drawing.Bitmap CaptureVirtualScreen() =>
        CaptureRect(GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79));

    /// <summary>Монитор, на котором сейчас курсор.</summary>
    public static System.Drawing.Bitmap CaptureCurrentScreen()
    {
        var b = System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).Bounds;
        return CaptureRect(b.X, b.Y, b.Width, b.Height);
    }

    public static BitmapSource ToBitmapSource(System.Drawing.Bitmap bmp, double dpiX, double dpiY)
    {
        var rect = new System.Drawing.Rectangle(0, 0, bmp.Width, bmp.Height);
        var data = bmp.LockBits(rect, System.Drawing.Imaging.ImageLockMode.ReadOnly,
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            var src = BitmapSource.Create(bmp.Width, bmp.Height, dpiX, dpiY,
                System.Windows.Media.PixelFormats.Bgr32, null,
                data.Scan0, data.Stride * data.Height, data.Stride);
            src.Freeze();
            return src;
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }

    /// <summary>Имя файла: ddMMyyyy-{tag}-HHmmss.png, например 29112026-sss-143005.png (область) / 29112026-sssf-143005.png (весь экран).</summary>
    public static string FileName(string tag)
    {
        DateTime t = DateTime.Now;
        var inv = CultureInfo.InvariantCulture;
        return $"{t.ToString("ddMMyyyy", inv)}-{tag}-{t.ToString("HHmmss", inv)}.png";
    }

    public static string UniquePath(string folder, string tag)
    {
        Directory.CreateDirectory(folder);
        string name = FileName(tag);
        string stem = System.IO.Path.GetFileNameWithoutExtension(name);
        string path = System.IO.Path.Combine(folder, name);
        int i = 1;
        while (File.Exists(path))   // два снимка в одну секунду
            path = System.IO.Path.Combine(folder, $"{stem}-{i++}.png");
        return path;
    }

    public static string SavePng(BitmapSource image, string folder, string tag)
    {
        string path = UniquePath(folder, tag);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(image));
        using var fs = new FileStream(path, FileMode.Create);
        enc.Save(fs);
        return path;
    }

    public static string SavePng(System.Drawing.Bitmap bmp, string folder, string tag)
    {
        string path = UniquePath(folder, tag);
        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        return path;
    }

    /// <summary>Левый верхний угол виртуального экрана (всех мониторов) в физических пикселях.</summary>
    public static void GetVirtualOrigin(out int x, out int y)
    {
        x = GetSystemMetrics(76);
        y = GetSystemMetrics(77);
    }

    /// <summary>Временная папка: сюда кладётся файл при копировании скриншота, чтобы при вставке у него было нормальное имя.</summary>
    public static string ClipboardDir() =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SSSPen", "clipboard");

    public static void CleanClipboardDir()
    {
        try
        {
            string dir = ClipboardDir();
            if (!Directory.Exists(dir)) return;
            foreach (string f in Directory.GetFiles(dir, "*.png"))
                if (File.GetLastWriteTime(f) < DateTime.Now.AddDays(-2))
                    File.Delete(f);
        }
        catch
        {
            // не критично
        }
    }
}
