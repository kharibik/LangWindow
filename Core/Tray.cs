using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;

namespace LangWindow.Core;

// Скрытое окно принимает только сообщения значка. XAML создаётся при открытии настроек.
internal sealed class Tray : IDisposable
{
    internal const string Caption = "LangWindow.Native.Tray.2";
    internal const uint Open = 0x8002;
    const uint Callback = 0x8001;
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct IconData
    {
        public uint Size;
        public nint Window;
        public uint Id, Flags, Message;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Timeout;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags;
        public Guid Guid;
        public nint Balloon;
    }
    delegate nint Subclass(nint hwnd, uint msg, nint w, nint l, nuint id, nuint data);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern nint CreateWindowEx(int ex, string cls, string name, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32")] static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern nint LoadImage(nint instance, string name, uint type, int cx, int cy, uint flags);
    [DllImport("user32")] static extern bool DestroyIcon(nint icon);
    [DllImport("user32")] static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32")] static extern bool GetCursorPos(out System.Drawing.Point point);
    [DllImport("user32")] static extern nint CreatePopupMenu();
    [DllImport("user32")] static extern bool DestroyMenu(nint menu);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern bool AppendMenu(nint menu, uint type, nuint id, string text);
    [DllImport("user32")] static extern int TrackPopupMenu(nint menu, uint flags, int x, int y, int reserved, nint hwnd, nint rect);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern uint RegisterWindowMessage(string message);
    [DllImport("comctl32")] static extern bool SetWindowSubclass(nint hwnd, Subclass proc, nuint id, nuint data);
    [DllImport("comctl32")] static extern bool RemoveWindowSubclass(nint hwnd, Subclass proc, nuint id);
    [DllImport("comctl32")] static extern nint DefSubclassProc(nint hwnd, uint msg, nint w, nint l);
    [DllImport("shell32", CharSet=CharSet.Unicode)] static extern bool Shell_NotifyIcon(uint action, ref IconData data);
    readonly uint taskbar = RegisterWindowMessage("TaskbarCreated");
    readonly Subclass proc;
    readonly Action<int> command;
    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    IconData data;
    bool paused;

    internal Tray(Action<int> command)
    {
        this.command = command;
        proc = Procedure;
        data = new IconData
        {
            Size = (uint)Marshal.SizeOf<IconData>(), Id = 1, Message = Callback, Flags = 7,
            Window = CreateWindowEx(0, "STATIC", Caption, 0x80000000, 0,0,0,0,0,0,0,0),
            Icon = LoadImage(0, Path.Combine(AppContext.BaseDirectory, "Assets", "LangWindow.ico"), 1, 24, 24, 0x10),
            Tip = "Язык окон", Info = "", InfoTitle = ""
        };
        if (data.Window == 0 || !SetWindowSubclass(data.Window, proc, 1, 0))
            throw new InvalidOperationException("Не удалось создать окно трея.");
        Shell_NotifyIcon(0, ref data);
    }

    internal void Update(bool value)
    {
        paused = value;
        data.Tip = paused ? "Язык окон · Пауза" : "Язык окон · Активно";
        Shell_NotifyIcon(1, ref data);
    }
    internal void Notify(string message)
    {
        var info = data;
        info.Flags = 16;
        info.InfoFlags = 2;
        info.InfoTitle = "Язык окон";
        info.Info = message;
        Shell_NotifyIcon(1, ref info);
    }
    nint Procedure(nint hwnd, uint msg, nint w, nint l, nuint id, nuint unused)
    {
        if (msg == taskbar) Shell_NotifyIcon(0, ref data);
        if (msg == Open || (msg == Callback && l == 0x203)) queue.TryEnqueue(() => command(1));
        if (msg == Callback && l == 0x205)
        {
            var menu = CreatePopupMenu();
            try
            {
                AppendMenu(menu, 0, 1, "Настройки");
                AppendMenu(menu, paused ? 8u : 0u, 2, "Пауза");
                AppendMenu(menu, SingleInstance.Startup ? 8u : 0u, 3, "Запускать вместе с Windows");
                AppendMenu(menu, 0x800, 0, "");
                AppendMenu(menu, 0, 4, "Выход");
                GetCursorPos(out var p);
                SetForegroundWindow(hwnd);
                int action = TrackPopupMenu(menu, 0x102, p.X, p.Y, 0, hwnd, 0);
                WindowsInput.PostMessageW(hwnd, 0, 0, 0);
                if (action > 0) queue.TryEnqueue(() => command(action));
            }
            finally { DestroyMenu(menu); }
        }
        return DefSubclassProc(hwnd, msg, w, l);
    }

    public void Dispose()
    {
        Shell_NotifyIcon(2, ref data);
        RemoveWindowSubclass(data.Window, proc, 1);
        DestroyWindow(data.Window);
        if (data.Icon != 0) DestroyIcon(data.Icon);
    }
}
