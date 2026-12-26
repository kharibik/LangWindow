using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace LangWindow.Core;

internal readonly record struct AppTarget(string Exe, string Host, nint Window, uint Pid);
internal enum ChangeResult { Stale, Skipped, Missing, Unavailable, Requested, Denied }

// Учитываем реальный переход даже в паузе. Повторный фокус и ручная смена
// языка внутри одного приложения не должны вызывать второй запрос.
internal sealed class ActivationPolicy(string initial)
{
    string last = initial;
    internal bool Enter(string exe, bool paused)
    {
        if (exe.Length == 0 || last.Equals(exe, StringComparison.OrdinalIgnoreCase)) return false;
        last = exe;
        return !paused && exe != "@settings";
    }
}

// Уведомления относятся к окнам. Наблюдения за клавиатурой нет.
internal static class WindowsInput
{
    internal delegate bool EnumProc(nint hwnd, nint state);
    internal delegate void EventProc(nint hook, uint type, nint hwnd, int obj, int child, uint thread, uint time);
    [StructLayout(LayoutKind.Sequential)]
    private struct GuiInfo
    {
        public int Size, Flags;
        public nint Active, Focus, Capture, Menu, MoveSize, Caret;
        public int Left, Top, Right, Bottom;
    }
    [DllImport("user32")] internal static extern nint GetForegroundWindow();
    [DllImport("user32")] internal static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32")] internal static extern nint GetKeyboardLayout(uint thread);
    [DllImport("user32")] static extern int GetKeyboardLayoutList(int count, [Out] nint[]? values);
    [DllImport("user32")] static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo info);
    [DllImport("user32")] static extern bool IsChild(nint parent, nint child);
    [DllImport("user32")] internal static extern bool EnumWindows(EnumProc callback, nint state);
    [DllImport("user32")] static extern bool EnumChildWindows(nint hwnd, EnumProc callback, nint state);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassName(nint hwnd, StringBuilder name, int capacity);
    [DllImport("user32", SetLastError = true)] internal static extern bool PostMessageW(nint hwnd, uint message, nint w, nint l);
    [DllImport("user32")] internal static extern nint SetWinEventHook(uint first, uint last, nint dll, EventProc callback, uint process, uint thread, uint flags);
    [DllImport("user32")] internal static extern bool UnhookWinEvent(nint hook);
    [DllImport("kernel32")] static extern bool AttachConsole(uint pid);
    [DllImport("kernel32")] static extern bool FreeConsole();
    [DllImport("kernel32")] static extern nint GetConsoleWindow();
    [DllImport("kernel32")] static extern uint GetConsoleProcessList([Out] uint[] ids, uint count);
    static readonly object consoleLock = new();
    static readonly Regex Shell = new(@"^(Shell_(Secondary)?TrayWnd|TaskListThumbnailWnd|MultitaskingViewFrame|XamlExplorerHostIslandWindow|#32768|Progman|WorkerW|tooltips_class32)$", RegexOptions.IgnoreCase);
    static readonly Regex Ignored = new(@"^(TextInputHost|InputApp|ShellExperienceHost|ShellHost|LockApp|SystemSettingsBroker)\.exe$", RegexOptions.IgnoreCase);

    internal static string ClassName(nint window)
    {
        var name = new StringBuilder(256);
        GetClassName(window, name, name.Capacity);
        return name.ToString();
    }

    internal static string Name(uint pid)
    {
        if (pid == 0) return "";
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName + ".exe";
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return ""; }
    }

    static string ConsoleName(nint hwnd, uint pid, string host)
    {
        lock (consoleLock)
        {
            if (GetConsoleWindow() != 0 || !AttachConsole(pid)) return host;
            try
            {
                if (GetConsoleWindow() != hwnd) return host;
                var ids = new uint[256];
                var total = GetConsoleProcessList(ids, (uint)ids.Length);
                if (total > ids.Length) return host;
                string first = "";
                foreach (uint id in ids.Take((int)total))
                {
                    if (id == pid || id == Environment.ProcessId) continue;
                    var name = Name(id);
                    if (name.ToLowerInvariant() is "cmd.exe" or "powershell.exe" or "pwsh.exe") return name;
                    if (first == "") first = name;
                }
                return first.Length > 0 ? first : host;
            }
            finally { FreeConsole(); }
        }
    }

    internal static AppTarget Resolve(nint hwnd)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == Environment.ProcessId) return new("@settings", "", hwnd, pid);
        var cls = ClassName(hwnd);
        if (Shell.IsMatch(cls)) return new("", "", hwnd, pid);
        var exe = Name(pid);
        if (exe.Length == 0) return new("", "", hwnd, 0);
        string host = "";
        nint target = hwnd;
        if (exe.Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
        {
            host = exe;
            EnumChildWindows(hwnd, (child, _) =>
            {
                GetWindowThreadProcessId(child, out uint other);
                if (other == pid || ClassName(child) != "Windows.UI.Core.CoreWindow") return true;
                var actual = Name(other);
                if (actual == "") return true;
                target = child;
                pid = other;
                exe = actual;
                return false;
            }, 0);
        }
        else if (cls == "ConsoleWindowClass")
        {
            host = "conhost.exe";
            if (exe.ToLowerInvariant() is "conhost.exe" or "openconsole.exe")
            {
                host = exe;
                exe = ConsoleName(hwnd, pid, host);
            }
        }
        return new(Ignored.IsMatch(exe) ? "" : exe, host, target, pid);
    }

    internal static nint Focus(nint hwnd)
    {
        var info = new GuiInfo { Size = Marshal.SizeOf<GuiInfo>() };
        var thread = GetWindowThreadProcessId(hwnd, out _);
        if (thread != 0 && GetGUIThreadInfo(thread, ref info) && info.Focus != 0 &&
            (info.Focus == hwnd || IsChild(hwnd, info.Focus))) return info.Focus;
        return hwnd;
    }

    internal static Dictionary<string, nint> Layouts()
    {
        var map = new Dictionary<string, nint>();
        int n = GetKeyboardLayoutList(0, null);
        if (n <= 0) return map;
        nint[] list = new nint[n];
        foreach (nint hkl in list.Take(GetKeyboardLayoutList(n, list)))
        {
            string key = (hkl & 1023) switch { 9 => "EN", 25 => "RU", _ => "" };
            if (key != "" && (!map.ContainsKey(key) || (uint)hkl == (key == "EN" ? 0x04090409 : 0x04190419)))
                map[key] = hkl;
        }
        return map;
    }

    // Сверяем активное окно непосредственно перед единственной отправкой.
    internal static ChangeResult Request(AppTarget target, string language, nint expectedForeground)
    {
        if (language is not ("EN" or "RU")) return ChangeResult.Skipped;
        if (!Layouts().TryGetValue(language, out var desired)) return ChangeResult.Missing;
        var focus = Focus(target.Window);
        var thread = GetWindowThreadProcessId(focus, out uint pid);
        if (thread == 0 || (focus == target.Window && pid != target.Pid)) return ChangeResult.Unavailable;
        if ((GetKeyboardLayout(thread) & 1023) == (desired & 1023)) return ChangeResult.Skipped;
        if (GetForegroundWindow() != expectedForeground) return ChangeResult.Stale;
        return PostMessageW(focus, 0x50, 0, desired) ? ChangeResult.Requested : ChangeResult.Denied;
    }
}
