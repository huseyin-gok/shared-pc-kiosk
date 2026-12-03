using System.Runtime.InteropServices;

namespace SharedPc.Kiosk.Services;

internal static class AppIcons
{
    public static Bitmap? Load(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        if (SHDefExtractIcon(path, 0, 0, out var large, out var small, (256u << 16) | 32u) == 0 && large != IntPtr.Zero)
        {
            var bitmap = CopyIcon(large);
            DestroyIcon(large);
            if (small != IntPtr.Zero)
            {
                DestroyIcon(small);
            }

            return bitmap;
        }

        using var associated = Icon.ExtractAssociatedIcon(path);
        return associated is null ? null : CopyIcon(associated.Handle);
    }

    public static Bitmap? Stock(uint id)
    {
        var info = new StockIconInfo { cbSize = Marshal.SizeOf<StockIconInfo>() };
        if (SHGetStockIconInfo(id, 0x00000100, ref info) != 0 || info.hIcon == IntPtr.Zero)
        {
            return null;
        }

        var bitmap = CopyIcon(info.hIcon);
        DestroyIcon(info.hIcon);
        return bitmap;
    }

    public static Bitmap GreenWorld()
    {
        var bitmap = new Bitmap(72, 72);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        graphics.Clear(Color.Transparent);
        using var fill = new SolidBrush(Color.FromArgb(34, 160, 80));
        graphics.FillEllipse(fill, 4, 4, 64, 64);
        using var pen = new Pen(Color.White, 3);
        graphics.DrawEllipse(pen, 22, 8, 28, 56);
        graphics.DrawEllipse(pen, 8, 22, 56, 28);
        return bitmap;
    }

    public static Bitmap Logout()
    {
        var bitmap = new Bitmap(72, 72);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        graphics.Clear(Color.Transparent);
        using var pen = new Pen(Color.FromArgb(176, 58, 46), 6) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
        graphics.DrawLine(pen, 34, 14, 34, 40);
        graphics.DrawLine(pen, 24, 30, 34, 42);
        graphics.DrawLine(pen, 44, 30, 34, 42);
        graphics.DrawRectangle(pen, 16, 28, 40, 30);
        return bitmap;
    }

    private static Bitmap CopyIcon(IntPtr handle)
    {
        using var icon = Icon.FromHandle(handle);
        var bitmap = new Bitmap(96, 96, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.Transparent);
        graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        graphics.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;
        graphics.DrawIcon(icon, new Rectangle(8, 8, 80, 80));
        return bitmap;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHDefExtractIcon(string path, int index, uint flags, out IntPtr large, out IntPtr small, uint iconSize);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr handle);

    [DllImport("shell32.dll")]
    private static extern int SHGetStockIconInfo(uint id, uint flags, ref StockIconInfo info);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StockIconInfo
    {
        public int cbSize;
        public IntPtr hIcon;
        public int SystemIndex;
        public int IconIndex;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string Path;
    }
}
