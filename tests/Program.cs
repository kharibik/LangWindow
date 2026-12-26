using System.Runtime.InteropServices;
using LangWindow.Core;

// Сравнение на тестовых окнах. Повышенные права не запрашиваются.
static class Probe
{
    [DllImport("advapi32")] static extern bool OpenProcessToken(nint proc, uint access, out nint token);
    [DllImport("advapi32")] static extern bool GetTokenInformation(nint token, int type, out int result, int size, out int count);
    [DllImport("kernel32")] static extern bool CloseHandle(nint handle);
    [DllImport("kernel32")] static extern nint OpenProcess(uint access, bool inherit, int id);
    [DllImport("user32")] static extern bool IsWindowVisible(nint window);

    static bool? Elevated(int pid)
    {
        var process = OpenProcess(0x1000, false, pid);
        if (process == 0) return null;
        try
        {
            if (!OpenProcessToken(process, 8, out nint token)) return null;
            try { return GetTokenInformation(token, 20, out int value, 4, out _) ? value != 0 : null; }
            finally { CloseHandle(token); }
        }
        finally { CloseHandle(process); }
    }

    static void Main(string[] args)
    {
        if (args is ["--verify", var path]) { Checks.Run(path); return; }
        if (args is ["--legacy"]) { Console.WriteLine($"Legacy running = {SingleInstance.LegacyPresent()}"); return; }
        foreach (var item in WindowsInput.Layouts()) Console.WriteLine($"{item.Key} {item.Value:X}");
        if (args.Length == 0)
        {
            WindowsInput.EnumWindows((w, state) =>
            {
                WindowsInput.GetWindowThreadProcessId(w, out uint pid);
                if (IsWindowVisible(w) && Elevated((int)pid) == true)
                    Console.WriteLine($"Elevated {w} {WindowsInput.Name(pid)}");
                return true;
            }, 0);
            return;
        }
        foreach (string value in args)
        {
            nint hwnd = (nint)long.Parse(value);
            AppTarget target = WindowsInput.Resolve(hwnd);
            nint focus = WindowsInput.Focus(target.Window);
            uint thread = WindowsInput.GetWindowThreadProcessId(focus, out _);
            nint before = WindowsInput.GetKeyboardLayout(thread);
            string key = (before & 1023) == 9 ? "RU" : "EN";
            bool? elevated = Elevated((int)target.Pid);
            bool fixture = target.Exe.ToLowerInvariant() is "calculatorapp.exe" or "calc.exe" or "inputfixture.exe" or "consolefixture.exe";
            Console.Write($"{target.Exe} {WindowsInput.ClassName(hwnd)} {target.Host} elevated={elevated} {hwnd} {focus} {before:X}");
            if (elevated == true)
            {
                bool sent = WindowsInput.PostMessageW(focus, 0x50, 0, before);
                Console.WriteLine($" same-layout access test = {sent}, error {Marshal.GetLastWin32Error()}");
                continue;
            }
            if (!fixture) { Console.WriteLine(" skipped"); continue; }
            var result = WindowsInput.Request(target, key, WindowsInput.GetForegroundWindow());
            Thread.Sleep(260);
            var after = WindowsInput.GetKeyboardLayout(thread);
            Console.Write($" {key} {result} {after:X}");
            if (before != after)
            {
                WindowsInput.PostMessageW(focus, 0x50, 0, before);
                Thread.Sleep(200);
                Console.Write($" restored={WindowsInput.GetKeyboardLayout(thread):X}");
            }
            Console.WriteLine();
        }
    }
}
