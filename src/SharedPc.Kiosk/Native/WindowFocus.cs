using System.Runtime.InteropServices;
using System.Text;

namespace SharedPc.Kiosk.Native;

internal static class WindowFocus
{
    private const int SwRestore = 9;
    private const int SwShow = 5;
    private const uint GwOwner = 4;
    private const uint SwpShowWindow = 0x0040;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private static readonly IntPtr HwndNotTopMost = new(-2);

    public static IReadOnlyList<(IntPtr Handle, string Title)> OpenWindows(IEnumerable<string> exePaths)
    {
        var list = new List<(IntPtr Handle, string Title)>();
        var seen = new HashSet<IntPtr>();
        foreach (var path in exePaths.Where(path => !string.IsNullOrWhiteSpace(path)))
        {
            foreach (var handle in VisibleWindows(path))
            {
                if (!seen.Add(handle))
                {
                    continue;
                }

                var title = new StringBuilder(512);
                _ = GetWindowText(handle, title, title.Capacity);
                var text = title.ToString().Trim();
                if (text.Length == 0)
                {
                    text = Path.GetFileNameWithoutExtension(path);
                }

                list.Add((handle, text));
            }
        }

        return list;
    }

    public static HashSet<IntPtr> Snapshot(string exePath)
    {
        return VisibleWindows(exePath);
    }

    public static IntPtr FindMain(string exePath, Func<int, bool>? includeProcess = null)
    {
        var best = IntPtr.Zero;
        long bestArea = -1;
        var expected = Path.GetFullPath(exePath);
        EnumWindows((handle, _) =>
        {
            if (GetWindow(handle, GwOwner) != IntPtr.Zero)
            {
                return true;
            }

            var iconic = IsIconic(handle);
            if (!iconic && !IsWindowVisible(handle))
            {
                return true;
            }

            GetWindowThreadProcessId(handle, out var processId);
            if (processId == 0 || !ProcessMatches(processId, expected))
            {
                return true;
            }

            if (includeProcess is not null && !includeProcess((int)processId))
            {
                return true;
            }

            var title = new StringBuilder(512);
            if (GetWindowText(handle, title, title.Capacity) == 0)
            {
                return true;
            }

            long area = 0;
            if (GetWindowRect(handle, out var rect))
            {
                area = Math.Max(0, rect.Right - rect.Left) * Math.Max(0L, rect.Bottom - rect.Top);
            }

            if (!iconic && area < 200L * 120L)
            {
                return true;
            }

            if (iconic)
            {
                area = Math.Max(area, 200L * 120L);
            }

            if (area > bestArea)
            {
                bestArea = area;
                best = handle;
            }

            return true;
        }, IntPtr.Zero);
        return best;
    }

    public static IntPtr WaitForAny(IReadOnlyList<string> exePaths, HashSet<IntPtr> existing, int timeoutMs, bool relaxed = false)
    {
        var until = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < until)
        {
            foreach (var exePath in exePaths)
            {
                foreach (var handle in VisibleWindows(exePath, relaxed))
                {
                    if (!existing.Contains(handle))
                    {
                        return handle;
                    }
                }
            }

            Thread.Sleep(200);
        }

        foreach (var exePath in exePaths)
        {
            foreach (var handle in VisibleWindows(exePath, relaxed))
            {
                return handle;
            }
        }

        return IntPtr.Zero;
    }

    public static bool AnyProcess(IReadOnlyCollection<string> processNames)
    {
        foreach (var name in processNames)
        {
            var found = System.Diagnostics.Process.GetProcessesByName(name);
            var running = found.Length > 0;
            foreach (var process in found)
            {
                process.Dispose();
            }

            if (running)
            {
                return true;
            }
        }

        return false;
    }

    public static void KeepOldest(string processName)
    {
        System.Diagnostics.Process[] found;
        try
        {
            found = System.Diagnostics.Process.GetProcessesByName(processName);
        }
        catch (InvalidOperationException)
        {
            return;
        }

        var ordered = new List<System.Diagnostics.Process>();
        foreach (var process in found)
        {
            try
            {
                _ = process.StartTime;
                ordered.Add(process);
            }
            catch (Exception)
            {
                process.Dispose();
            }
        }

        ordered.Sort((left, right) => left.StartTime.CompareTo(right.StartTime));
        for (var index = 1; index < ordered.Count; index++)
        {
            try
            {
                ordered[index].Kill(entireProcessTree: false);
            }
            catch (Exception)
            {
            }
        }

        foreach (var process in ordered)
        {
            process.Dispose();
        }
    }

    public static IntPtr ShowExisting(IReadOnlyCollection<string> processNames)
    {
        var processIds = new HashSet<uint>();
        foreach (var name in processNames)
        {
            foreach (var process in System.Diagnostics.Process.GetProcessesByName(name))
            {
                processIds.Add((uint)process.Id);
                process.Dispose();
            }
        }

        if (processIds.Count == 0)
        {
            return IntPtr.Zero;
        }

        var best = IntPtr.Zero;
        long bestArea = -1;
        EnumWindows((handle, _) =>
        {
            GetWindowThreadProcessId(handle, out var processId);
            if (!processIds.Contains(processId))
            {
                return true;
            }

            GetWindowRect(handle, out var rect);
            var area = Math.Max(0, rect.Right - rect.Left) * Math.Max(0L, rect.Bottom - rect.Top);
            var title = new StringBuilder(8);
            var hasTitle = GetWindowText(handle, title, title.Capacity) > 0;
            if (!IsWindowVisible(handle) && !hasTitle && area < 80L * 60L)
            {
                return true;
            }

            if (area > bestArea)
            {
                bestArea = Math.Max(area, 1);
                best = handle;
            }

            return true;
        }, IntPtr.Zero);

        if (best != IntPtr.Zero)
        {
            ShowWindow(best, SwShow);
            ShowWindow(best, SwRestore);
            SendMessage(best, 0x0112, new IntPtr(0xF120), IntPtr.Zero);
            BringToFront(best);
        }

        return best;
    }

    public static IntPtr Reveal(IReadOnlyCollection<string> processNames, Rectangle area)
    {
        var processIds = new HashSet<uint>();
        foreach (var name in processNames)
        {
            foreach (var process in System.Diagnostics.Process.GetProcessesByName(name))
            {
                try
                {
                    process.Refresh();
                    if (process.MainWindowHandle != IntPtr.Zero)
                    {
                        processIds.Add((uint)process.Id);
                    }
                }
                catch (Exception)
                {
                }

                processIds.Add((uint)process.Id);
                process.Dispose();
            }
        }

        if (processIds.Count == 0)
        {
            return IntPtr.Zero;
        }

        var best = IntPtr.Zero;
        var bestScore = long.MinValue;
        EnumWindows((handle, _) =>
        {
            GetWindowThreadProcessId(handle, out var processId);
            if (!processIds.Contains(processId))
            {
                return true;
            }

            var className = new StringBuilder(128);
            _ = GetClassName(handle, className, className.Capacity);
            var classText = className.ToString();
            if (classText.Contains("IME", StringComparison.OrdinalIgnoreCase)
                || classText.StartsWith("SysShadow", StringComparison.OrdinalIgnoreCase)
                || classText.Equals("Tooltips_class32", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            GetWindowRect(handle, out var rect);
            var width = Math.Max(0, rect.Right - rect.Left);
            var height = Math.Max(0, rect.Bottom - rect.Top);
            var title = new StringBuilder(260);
            var hasTitle = GetWindowText(handle, title, title.Capacity) > 0;
            if (!IsWindowVisible(handle) && !hasTitle && width < 40 && height < 40)
            {
                return true;
            }

            var score = (long)width * height;
            if (IsWindowVisible(handle))
            {
                score += 1_000_000_000;
            }

            if (hasTitle)
            {
                score += 100_000_000;
            }

            if (score > bestScore)
            {
                bestScore = score;
                best = handle;
            }

            return true;
        }, IntPtr.Zero);

        if (best == IntPtr.Zero)
        {
            return IntPtr.Zero;
        }

        ShowWindow(best, SwShow);
        ShowWindow(best, SwRestore);
        SendMessage(best, 0x0112, new IntPtr(0xF120), IntPtr.Zero);
        if (area.Width > 200 && area.Height > 200)
        {
            SetWindowPos(best, IntPtr.Zero, area.Left, area.Top, area.Width, area.Height, SwpShowWindow);
        }

        BringToFront(best);
        return best;
    }

    public static IReadOnlyList<(IntPtr Handle, string Title)> TitledProcessWindows(IReadOnlyCollection<string> processNames)
    {
        var names = new HashSet<string>(processNames, StringComparer.OrdinalIgnoreCase);
        var found = new List<(IntPtr Handle, string Title)>();
        EnumWindows((handle, _) =>
        {
            if (!IsWindowVisible(handle) || GetWindow(handle, GwOwner) != IntPtr.Zero)
            {
                return true;
            }

            var title = new StringBuilder(512);
            if (GetWindowText(handle, title, title.Capacity) == 0)
            {
                return true;
            }

            if (!IsIconic(handle) && Area(handle) < 60L * 40L)
            {
                return true;
            }

            if (names.Contains(ProcessName(handle)))
            {
                found.Add((handle, title.ToString().Trim()));
            }

            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static IReadOnlyList<IntPtr> FindProcessWindows(IReadOnlyCollection<string> processNames, int minWidth, int minHeight)
    {
        var names = new HashSet<string>(processNames, StringComparer.OrdinalIgnoreCase);
        var found = new List<IntPtr>();
        EnumWindows((handle, _) =>
        {
            if (!IsWindowVisible(handle))
            {
                return true;
            }

            if (!GetWindowRect(handle, out var rect))
            {
                return true;
            }

            if (rect.Right - rect.Left < minWidth || rect.Bottom - rect.Top < minHeight)
            {
                return true;
            }

            var name = ProcessName(handle);
            if (names.Contains(name))
            {
                found.Add(handle);
            }

            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static IntPtr WaitForNew(string exePath, HashSet<IntPtr> existing, int timeoutMs, bool acceptExistingOnTimeout = true, Func<int, bool>? includeProcess = null)
    {
        var until = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < until)
        {
            foreach (var handle in VisibleWindows(exePath))
            {
                if (existing.Contains(handle) || !Include(handle, includeProcess))
                {
                    continue;
                }

                return handle;
            }

            Thread.Sleep(200);
        }

        if (!acceptExistingOnTimeout)
        {
            return IntPtr.Zero;
        }

        foreach (var handle in VisibleWindows(exePath))
        {
            if (Include(handle, includeProcess))
            {
                return handle;
            }
        }

        return IntPtr.Zero;
    }

    public static bool IsOpen(IntPtr handle)
    {
        return handle != IntPtr.Zero && IsWindow(handle) && (IsWindowVisible(handle) || IsIconic(handle));
    }

    public static bool IsMinimized(IntPtr handle)
    {
        return handle != IntPtr.Zero && IsWindow(handle) && IsIconic(handle);
    }

    public static string ProcessName(IntPtr handle)
    {
        if (handle == IntPtr.Zero)
        {
            return "";
        }

        GetWindowThreadProcessId(handle, out var processId);
        if (processId == 0)
        {
            return "";
        }

        try
        {
            using var process = System.Diagnostics.Process.GetProcessById((int)processId);
            return process.ProcessName;
        }
        catch (ArgumentException)
        {
            return "";
        }
    }

    public static IntPtr Restore(IntPtr handle)
    {
        if (handle == IntPtr.Zero || !IsWindow(handle))
        {
            return handle;
        }

        GetWindowThreadProcessId(handle, out var processId);
        var java = IsJava(processId);
        if (IsIconic(handle))
        {
            ShowWindow(handle, SwRestore);
            if (IsIconic(handle))
            {
                PostMessage(handle, 0x0112, new IntPtr(0xF120), IntPtr.Zero);
            }

            var until = Environment.TickCount64 + 500;
            while (IsIconic(handle) && Environment.TickCount64 < until)
            {
                Thread.Sleep(50);
            }

            if (IsIconic(handle))
            {
                SwitchToThisWindow(handle, true);
                until = Environment.TickCount64 + 500;
                while (IsIconic(handle) && Environment.TickCount64 < until)
                {
                    Thread.Sleep(50);
                }
            }
        }

        if (!java)
        {
            return handle;
        }

        // Java pencereyi görünmeyen bir sahip pencerenin altında tutabilir; aynı işlemin
        // küçültülmüş tüm üst pencereleri açılır ve görünen en büyük pencere seçilir.
        var best = IsWindowVisible(handle) && !IsIconic(handle) ? handle : IntPtr.Zero;
        long bestArea = best == IntPtr.Zero ? -1 : Area(handle);
        EnumWindows((other, _) =>
        {
            GetWindowThreadProcessId(other, out var otherProcess);
            if (otherProcess != processId)
            {
                return true;
            }

            if (IsIconic(other) && IsWindowVisible(other))
            {
                ShowWindow(other, SwRestore);
            }

            if (IsWindowVisible(other) && !IsIconic(other))
            {
                var area = Area(other);
                if (area >= 60L * 40L && area > bestArea)
                {
                    bestArea = area;
                    best = other;
                }
            }

            return true;
        }, IntPtr.Zero);
        return best == IntPtr.Zero ? handle : best;
    }

    private static long Area(IntPtr handle)
    {
        return GetWindowRect(handle, out var rect)
            ? Math.Max(0, rect.Right - rect.Left) * Math.Max(0L, rect.Bottom - rect.Top)
            : 0;
    }

    private static bool IsJava(uint processId)
    {
        if (processId == 0)
        {
            return false;
        }

        try
        {
            using var process = System.Diagnostics.Process.GetProcessById((int)processId);
            return process.ProcessName.ToLowerInvariant() is "java" or "javaw" or "javaws" or "jp2launcher";
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public static void Present(IntPtr handle, Rectangle screen)
    {
        ShowWindow(handle, SwRestore);
        SetWindowPos(handle, IntPtr.Zero, screen.Left, screen.Top, screen.Width, screen.Height, SwpShowWindow);
        ForceForeground(handle);
    }

    public static void BringToFront(IntPtr handle)
    {
        if (IsIconic(handle))
        {
            ShowWindow(handle, SwRestore);
        }

        SetWindowPos(handle, IntPtr.Zero, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpShowWindow);
        ForceForeground(handle);
    }

    public static void ReleaseTopMost(IntPtr handle)
    {
        SetWindowPos(handle, HwndNotTopMost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
    }

    public static bool IsDialog(IntPtr handle, Rectangle area)
    {
        if (!GetWindowRect(handle, out var rect))
        {
            return true;
        }

        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        return width < 720 && height < 560;
    }

    public static bool Fills(IntPtr handle, Rectangle area)
    {
        if (!GetWindowRect(handle, out var rect))
        {
            return false;
        }

        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        return rect.Top >= area.Top - 8
            && width >= area.Width - 80
            && height >= area.Height - 80;
    }

    public static void KeepInArea(IntPtr handle, Rectangle area)
    {
        if (IsIconic(handle) || !GetWindowRect(handle, out var rect))
        {
            return;
        }

        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        var coversBar = rect.Top < area.Top - 2;
        var tooTall = height > area.Height + 12;
        var tooWide = width > area.Width + 12;
        if (!coversBar && !tooTall && !tooWide)
        {
            return;
        }

        if (width < (area.Width * 3 / 4) && height < (area.Height * 3 / 4))
        {
            return;
        }

        ShowWindow(handle, SwRestore);
        SetWindowPos(handle, IntPtr.Zero, area.Left, area.Top, area.Width, area.Height, SwpShowWindow | SwpNoZOrder);
    }

    private static bool Include(IntPtr handle, Func<int, bool>? includeProcess)
    {
        if (includeProcess is null)
        {
            return true;
        }

        GetWindowThreadProcessId(handle, out var processId);
        return processId != 0 && includeProcess((int)processId);
    }

    private static HashSet<IntPtr> VisibleWindows(string exePath, bool relaxed = false)
    {
        var expected = Path.GetFullPath(exePath);
        var minWidth = relaxed ? 60 : 200;
        var minHeight = relaxed ? 40 : 120;
        var found = new HashSet<IntPtr>();
        EnumWindows((handle, _) =>
        {
            if (!relaxed && GetWindow(handle, GwOwner) != IntPtr.Zero)
            {
                return true;
            }

            var iconic = IsIconic(handle);
            if (!iconic && !IsWindowVisible(handle))
            {
                return true;
            }

            GetWindowRect(handle, out var rect);
            if (!iconic && (rect.Right - rect.Left < minWidth || rect.Bottom - rect.Top < minHeight))
            {
                return true;
            }

            GetWindowThreadProcessId(handle, out var processId);
            if (processId == 0 || !ProcessMatches(processId, expected))
            {
                return true;
            }

            found.Add(handle);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static bool ProcessMatches(uint processId, string expectedPath)
    {
        var expectedName = Path.GetFileNameWithoutExtension(expectedPath);
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById((int)processId);
            if (process.ProcessName.Equals(expectedName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        catch (ArgumentException)
        {
            return false;
        }

        return ImageEquals(processId, expectedPath);
    }

    private static bool ImageEquals(uint processId, string expected)
    {
        var process = OpenProcess(0x1000, false, processId);
        if (process == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            var name = new StringBuilder(1024);
            var size = name.Capacity;
            if (!QueryFullProcessImageName(process, 0, name, ref size))
            {
                return false;
            }

            return string.Equals(Path.GetFullPath(name.ToString()), expected, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            CloseHandle(process);
        }
    }

    private static void ForceForeground(IntPtr handle)
    {
        var foreground = GetForegroundWindow();
        var foregroundThread = GetWindowThreadProcessId(foreground, out _);
        var currentThread = GetCurrentThreadId();
        var attached = foregroundThread != 0 && foregroundThread != currentThread && AttachThreadInput(foregroundThread, currentThread, true);
        AllowSetForegroundWindow(uint.MaxValue);
        SetForegroundWindow(handle);
        BringWindowToTop(handle);
        if (attached)
        {
            AttachThreadInput(foregroundThread, currentThread, false);
        }
    }

    private delegate bool EnumProc(IntPtr handle, IntPtr parameter);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr handle, StringBuilder text, int count);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumProc callback, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr handle, uint command);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr handle, out Rect rect);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr handle, int command);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr handle, StringBuilder className, int count);

    [DllImport("user32.dll")]
    private static extern void SwitchToThisWindow(IntPtr handle, bool altTab);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr handle, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint from, uint to, bool attach);

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint processId);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);
}
