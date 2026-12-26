using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace LangWindow.Core;

internal sealed class SingleInstance : IDisposable
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Value = "LangWindow_KeyboardLayout";
    static string Command => $"\"{Environment.ProcessPath}\" --tray";
    readonly Mutex mutex;
    internal bool First { get; }

    internal SingleInstance()
    {
#if INTERFACE_TEST
        // Тест рисует только окно с примерами. Не обращаемся к действующему трею.
        mutex = new Mutex(false, @"Local\LangWindow_KeyboardLayout_Preview", out bool first);
#else
        mutex = new Mutex(false, @"Local\LangWindow_KeyboardLayout_2", out bool first);
#endif
        First = first;
    }

    [DllImport("user32", CharSet = CharSet.Unicode)] internal static extern nint FindWindowEx(nint parent, nint after, string cls, string? title);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(nint window, StringBuilder b, int size);

    internal static bool LegacyPresent()
    {
        // Только служебные окна AHK. Файлы, открытые в редакторе, не учитываются.
        nint w = 0;
        while ((w = FindWindowEx(0, w, "AutoHotkey", null)) != 0)
        {
            var title = new StringBuilder(1024);
            GetWindowText(w, title, title.Capacity);
            var name = title.ToString();
            if (name.EndsWith(@"\LangWindow.exe", StringComparison.OrdinalIgnoreCase) ||
                name.Contains(@"\LangWindow.ahk - AutoHotkey", StringComparison.OrdinalIgnoreCase)) return true;
            WindowsInput.GetWindowThreadProcessId(w, out uint pid);
            if (WindowsInput.Name(pid).Equals("LangWindow.exe", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    internal static bool Startup
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(Key);
            return Command.Equals(k?.GetValue(Value) as string, StringComparison.OrdinalIgnoreCase);
        }
    }

    internal static void SetStartup(bool enabled)
    {
        using var run = Registry.CurrentUser.CreateSubKey(Key);
        if (!enabled)
        {
            if (Startup) run.DeleteValue(Value, false);
            return;
        }
        if (Command.Length > 260) throw new IOException("Перенесите программу в папку с более коротким путём.");
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            using var key = hive.OpenSubKey(Key);
            if (key == null) continue;
            foreach (var name in key.GetValueNames())
            {
                string text = (key.GetValue(name) as string ?? "").ToLowerInvariant();
                if ((hive == Registry.CurrentUser && name.Equals(Value, StringComparison.OrdinalIgnoreCase)) ||
                    text.Contains(@"\langwindow.exe") || text.Contains(@"\langwindow.ahk") || text.Contains(@"\langwindow.native.exe"))
                    throw new IOException("Сначала отключите прежний автозапуск «Языка окон». Вторую запись добавлять нельзя.");
            }
        }
        foreach (var folder in new[] { Environment.SpecialFolder.Startup, Environment.SpecialFolder.CommonStartup })
        {
            var path = Environment.GetFolderPath(folder);
            if (Directory.Exists(path) && Directory.EnumerateFiles(path).Any(x =>
                Path.GetFileName(x).Contains("LangWindow", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(x).Contains("Язык окон", StringComparison.OrdinalIgnoreCase)))
                throw new IOException("В папке автозагрузки уже есть ярлык «Языка окон».");
        }
        run.SetValue(Value, Command, RegistryValueKind.String);
    }

    public void Dispose() => mutex.Dispose();
}
