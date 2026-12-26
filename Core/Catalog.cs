using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Win32;

namespace LangWindow.Core;

internal sealed class ProgramInfo(string exe)
{
    internal string Exe { get; } = exe;
    internal string Title = Path.GetFileNameWithoutExtension(exe);
    internal string FilePath = "";
    internal string? Logo;
    internal int Score;
    internal bool Open, Running, Installed, Store;
    internal ProgramInfo Copy() => (ProgramInfo)MemberwiseClone();
}

internal sealed class Catalog
{
    internal Dictionary<string, ProgramInfo> Items { get; } = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,bool> local = new(StringComparer.OrdinalIgnoreCase);
    internal int Missed { get; private set; }

    [DllImport("user32")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32")] static extern int GetWindowLongW(nint window, int index);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(nint window, int attr, out int value, int size);
    static readonly Regex Helper = new(@"^(unins(tall)?\d*|unwise|setup|installer|msiexec|rundll32|update|squirrel)\.exe$", RegexOptions.IgnoreCase);

    internal static bool LocalPath(string? path)
    {
        if (string.IsNullOrEmpty(path) || !Regex.IsMatch(path, @"^[A-Za-z]:\\") || path[2..].Contains(':')) return false;
        try
        {
            if (new DriveInfo(path[..3]).DriveType is not (DriveType.Fixed or DriveType.Removable or DriveType.Ram)) return false;
            string current = path[..3];
            foreach (var part in path[3..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
            {
                if (part is ".." or "." || part.Contains('/')) return false;
                current = Path.Combine(current, part);
                if (((int)File.GetAttributes(current) & 0x441400) != 0) return false;
            }
            return true;
        }
        catch { return false; }
    }
    bool Local(string path)
    {
        if (!local.TryGetValue(path, out bool ok)) local[path] = ok = LocalPath(path);
        return ok;
    }

    void Safe(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or
            System.Security.SecurityException or System.ComponentModel.Win32Exception or XmlException or ArgumentException)
        { Missed++; }
    }

    internal ProgramInfo? Add(string exe, string? path = null, string? title = null, int score = 0)
    {
        if (!SettingsStore.Valid(exe) || exe.Equals("LangWindow.Native.exe", StringComparison.OrdinalIgnoreCase) ||
            exe.Equals("LangWindow.exe", StringComparison.OrdinalIgnoreCase)) return null;
        if (!Items.TryGetValue(exe, out var item)) Items.Add(exe, item = new(exe));
        if (item.FilePath == "" && !string.IsNullOrEmpty(path) && Local(path)) item.FilePath = path;
        if (score > item.Score && !string.IsNullOrWhiteSpace(title))
        {
            item.Score = score;
            item.Title = Regex.Replace(title, @"[\x00-\x1f]", " ").Trim();
        }
        return item;
    }

    bool Installed(string? raw, string? title = null, int rank = 0)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var path = Environment.ExpandEnvironmentVariables(raw.Trim().Trim('"'));
        string exe = Path.GetFileName(path);
        if (!SettingsStore.Valid(exe) || Helper.IsMatch(exe) || !Local(path) || !File.Exists(path)) return false;
        var item = Add(exe, path, title, rank);
        if (item == null) return false;
        item.Installed = true;
        return true;
    }

    void Running()
    {
        WindowsInput.EnumWindows((w, _) =>
        {
            if (!IsWindowVisible(w) || (GetWindowLongW(w, -20) & 0x80) != 0 ||
                DwmGetWindowAttribute(w, 14, out int hidden, 4) == 0 && hidden != 0) return true;
            Safe(() =>
            {
                var app = WindowsInput.Resolve(w);
                var item = Add(app.Exe);
                if (item != null) item.Open = item.Running = true;
            });
            return true;
        }, 0);
        using var me = Process.GetCurrentProcess();
        int session = me.SessionId;
        foreach (var proc in Process.GetProcesses())
        {
            using (proc)
            {
                Safe(() =>
                {
                    if (proc.Id == Environment.ProcessId || proc.SessionId != session) return;
                    string exe = proc.ProcessName + ".exe";
                    var item = Add(exe);
                    if (item == null) return;
                    item.Running = true;
                    if (item.FilePath == "" && proc.MainModule?.FileName is string path) Add(exe, path);
                });
            }
        }
    }

    void RegistryApps()
    {
        const string prefix = @"Software\Microsoft\Windows\CurrentVersion\";
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (var area in new[] { "App Paths", "Uninstall" })
        Safe(() =>
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var list = root.OpenSubKey(prefix + area);
            if (list == null) return;
            foreach (var name in list.GetSubKeyNames()) Safe(() =>
            {
                using var sub = list.OpenSubKey(name);
                if (sub == null) return;
                if (area == "App Paths") { Installed(sub.GetValue("") as string); return; }
                if (sub.GetValue("SystemComponent") is 1 || sub.GetValue("DisplayName") is not string title) return;
                var icon = Regex.Replace(sub.GetValue("DisplayIcon") as string ?? "", @",\s*-?\d+\s*$", "");
                if (Installed(icon, title, 2)) return;
                string dir = (sub.GetValue("InstallLocation") as string ?? "").Trim(' ', '"', '\\');
                if (dir.Length < 4 || !Local(dir) || !Directory.Exists(dir)) return;
                var choices = Directory.EnumerateFiles(dir, "*.exe").Where(x =>
                    !Regex.IsMatch(Path.GetFileName(x), "^(unins|setup|update|install|crash|helper)", RegexOptions.IgnoreCase)).Take(81).ToArray();
                var match = choices.FirstOrDefault(x => Path.GetFileNameWithoutExtension(x) is {Length: >= 3} stem &&
                    title.Contains(stem, StringComparison.OrdinalIgnoreCase));
                Installed(match ?? (choices.Length == 1 ? choices[0] : null), title, 2);
            });
        });
    }

    // Читается только локальная часть LinkInfo. Разрешение ссылок оболочкой не вызывается.
    internal static string? Shortcut(byte[] bytes)
    {
        if (bytes.Length < 80 || BitConverter.ToInt32(bytes) != 76) return null;
        int flags = BitConverter.ToInt32(bytes, 20);
        if ((flags & 2) == 0) return null;
        int start = 76 + ((flags & 1) != 0 ? 2 + BitConverter.ToUInt16(bytes, 76) : 0);
        if (start > bytes.Length - 28) return null;
        int size = BitConverter.ToInt32(bytes, start), header = BitConverter.ToInt32(bytes, start+4);
        if (header < 28 || header > size || size > bytes.Length - start || (bytes[start+8] & 1) == 0) return null;
        int wide = header >= 36 ? BitConverter.ToInt32(bytes, start+28) : 0;
        int offset = wide == 0 ? BitConverter.ToInt32(bytes, start+16) : wide;
        if (offset < header || offset >= size) return null;
        var encoding = wide == 0 ? Encoding.GetEncoding(0) : Encoding.Unicode;
        return encoding.GetString(bytes, start+offset, size-offset).Split('\0')[0];
    }

    void Menu(string folder, int depth = 0)
    {
        if (depth > 12 || !Local(folder)) return;
        foreach (var path in Directory.EnumerateFileSystemEntries(folder)) Safe(() =>
        {
            if (!Local(path)) return;
            if (Directory.Exists(path)) { Menu(path, depth+1); return; }
            if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || new FileInfo(path).Length > 1048576) return;
            string title = Path.GetFileNameWithoutExtension(path);
            if (!Regex.IsMatch(title, "uninstall|удал(ить|ение)|деинстал", RegexOptions.IgnoreCase))
                Installed(Shortcut(File.ReadAllBytes(path)), title, 4);
        });
    }

    void Store()
    {
        using var list = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages");
        if (list == null) return;
        foreach (var key in list.GetSubKeyNames()) Safe(() =>
        {
            using var package = list.OpenSubKey(key);
            if (package?.GetValue("PackageRootFolder") is not string dir) return;
            string file = Path.Combine(dir, "AppxManifest.xml");
            if (!Local(file) || new FileInfo(file).Length > 2097152) return;
            using var stream = File.OpenRead(file);
            using var xml = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 2097152 });
            var root = XDocument.Load(xml).Root;
            if (root == null) return;
            foreach (var node in root.Elements().Where(x => x.Name.LocalName == "Applications").Elements().Where(x => x.Name.LocalName == "Application"))
            {
                var visual = node.Elements().FirstOrDefault(x => x.Name.LocalName == "VisualElements");
                if (node.Attribute("Executable")?.Value is not string relative || visual?.Attribute("AppListEntry")?.Value == "none") continue;
                string? title = visual?.Attribute("DisplayName")?.Value;
                if (string.IsNullOrWhiteSpace(title) || title.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
                    title = package.GetValue("DisplayName") as string;
                if (title?.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase) == true) title = null;
                var item = Add(Path.GetFileName(relative), Path.Combine(dir, relative), title, 3);
                if (item == null) continue;
                item.Store = item.Installed = true;
                var logo = visual?.Attribute("Square44x44Logo")?.Value;
                if (string.IsNullOrEmpty(logo) || !logo.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || Path.IsPathRooted(logo)) continue;
                var prefix = Path.Combine(dir, logo[..^4].Replace('/', '\\'));
                foreach (string suffix in new[] {".targetsize-32_altform-unplated", ".targetsize-32", ".scale-200", ""})
                {
                    var path = prefix + suffix + ".png";
                    if (!Local(path)) continue;
                    item.Logo = path;
                    break;
                }
            }
        });
    }

    static string? SystemTitle(string exe) => exe.ToLowerInvariant() switch
    {
        "explorer.exe" => "Проводник", "cmd.exe" => "Командная строка", "powershell.exe" => "Windows PowerShell",
        "pwsh.exe" => "PowerShell", "windowsterminal.exe" => "Терминал Windows", "conhost.exe" => "Узел классической консоли",
        "applicationframehost.exe" => "Общий хост приложений Store", "notepad.exe" => "Блокнот",
        "calculatorapp.exe" => "Калькулятор", "mspaint.exe" => "Paint", "systemsettings.exe" => "Параметры Windows",
        "taskmgr.exe" => "Диспетчер задач", "regedit.exe" => "Редактор реестра", "snippingtool.exe" => "Ножницы",
        _ => null
    };

    internal void Scan(IEnumerable<string> known, Action<ProgramInfo[]>? early = null, ProgramInfo[]? previous = null)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        if (previous != null)
            foreach (var item in previous.Where(x => x.Installed))
            {
                var copy = item.Copy();
                copy.Open = copy.Running = false;
                Items[copy.Exe] = copy;
            }
        Safe(Running);
        foreach (var exe in known) Add(exe);
        if (previous == null)
        {
            Safe(RegistryApps);
            foreach (var name in new[] { "explorer.exe", "notepad.exe", "regedit.exe", @"System32\cmd.exe", @"System32\conhost.exe",
                     @"System32\WindowsPowerShell\v1.0\powershell.exe", @"System32\ApplicationFrameHost.exe" })
                Installed(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), name));
            early?.Invoke(Items.Values.Select(x => x.Copy()).ToArray());
            Safe(() => Menu(Environment.GetFolderPath(Environment.SpecialFolder.Programs)));
            Safe(() => Menu(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)));
            Safe(Store);
        }
        foreach (var item in Items.Values) Safe(() =>
        {
            if (SystemTitle(item.Exe) is string title) item.Title = title;
            else if (item.FilePath != "" && item.Score < 2 && FileVersionInfo.GetVersionInfo(item.FilePath).FileDescription is { Length: >0 } desc)
                item.Title = desc;
        });
    }
}
