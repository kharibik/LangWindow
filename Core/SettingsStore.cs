using System.Text;
using System.Text.RegularExpressions;

namespace LangWindow.Core;

// Изменения готовятся в копии. Новое состояние становится активным после записи.
internal sealed class SettingsStore
{
    internal string FileName { get; }
    internal string Default { get; private set; } = "KEEP";
    internal Dictionary<string,string> Rules { get; private set; } = new(StringComparer.OrdinalIgnoreCase);
    internal HashSet<string> Manual { get; private set; } = new(StringComparer.OrdinalIgnoreCase);
    internal bool ReadOnly { get; private set; }
    internal string Theme { get; private set; } = "SYSTEM";
    internal string Motion { get; private set; } = "NORMAL";
    readonly List<string> extra = [];
    static readonly char[] Reserved = ['%', '=', ';', '#', '[', ']', ' '];
    internal static bool Valid(string? name) => name is {Length: > 4 and <= 255} &&
        name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
    internal static string Encode(string name)
    {
        foreach (char c in Reserved) name = name.Replace(c.ToString(), $"%{(int)c:X2}");
        return name;
    }
    static string Decode(string name)
    {
        foreach (char c in Reserved.Reverse()) name = name.Replace($"%{(int)c:X2}", c.ToString(), StringComparison.OrdinalIgnoreCase);
        return name;
    }
    internal SettingsStore(string path)
    {
        FileName = path;
        try
        {
            string section = "";
            foreach (var raw in File.ReadLines(path, new UTF8Encoding(false, true)))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(';')) continue;
                if (line.StartsWith('[') && line.EndsWith(']'))
                {
                    section = line[1..^1].ToLowerInvariant();
                    if (section is not ("general" or "rules" or "manual" or "appearance")) extra.Add(raw);
                    continue;
                }
                if (section is not ("general" or "rules" or "manual" or "appearance")) { extra.Add(raw); continue; }
                int pos = line.IndexOf('=');
                if (pos < 1) continue;
                string key = Decode(line[..pos].Trim()), value = line[(pos+1)..].Trim().ToUpperInvariant();
                if (section == "appearance" && key.Equals("Theme", StringComparison.OrdinalIgnoreCase) && value is "SYSTEM" or "LIGHT" or "DARK") Theme = value;
                if (section == "appearance" && key.Equals("Motion", StringComparison.OrdinalIgnoreCase) && value is "MAX" or "NORMAL" or "OFF") Motion = value;
                if (section == "manual" && Valid(key) && value == "1") Manual.Add(key);
                if (value is not ("EN" or "RU" or "KEEP")) continue;
                if (section == "general" && key.Equals("Default", StringComparison.OrdinalIgnoreCase)) Default = value;
                if (section == "rules" && Valid(key)) Rules[key] = value;
            }
        }
        catch (FileNotFoundException) { }
        catch (Exception ex) when (ex is IOException or DecoderFallbackException or UnauthorizedAccessException)
        {
            ReadOnly = true;
            Rules.Clear(); Manual.Clear(); Default = "KEEP";
        }
    }

    internal string Resolve(string exe, string host = "") => Rules.GetValueOrDefault(exe, Rules.GetValueOrDefault(host, Default));

    internal void Update(IEnumerable<string>? names = null, string? language = null, string? general = null,
        IEnumerable<string>? manual = null, SettingsStore? import = null, string? theme = null, string? motion = null)
    {
        if (ReadOnly || import?.ReadOnly == true) throw new IOException("Не удалось прочитать INI. Сохранение отключено.");
        var source = import ?? this;
        var rules = new Dictionary<string,string>(source.Rules, StringComparer.OrdinalIgnoreCase);
        var added = new HashSet<string>(source.Manual, StringComparer.OrdinalIgnoreCase);
        string fallback = general ?? source.Default;
        if (fallback is not ("KEEP" or "EN" or "RU") || language is not (null or "" or "KEEP" or "EN" or "RU"))
            throw new ArgumentException("Недопустимый язык.");
        foreach (string exe in names ?? [])
        {
            if (!Valid(exe)) throw new ArgumentException("Недопустимое имя EXE.");
            if (string.IsNullOrEmpty(language)) rules.Remove(exe); else rules[exe] = language;
        }
        foreach (string exe in manual ?? []) if (Valid(exe)) added.Add(exe);
        var data = new StringBuilder().AppendLine("[General]").AppendLine($"Default={fallback}").AppendLine().AppendLine("[Rules]");
        foreach (var pair in rules) data.AppendLine($"{Encode(pair.Key)}={pair.Value}");
        data.AppendLine().AppendLine("[Manual]");
        foreach (var exe in added) data.AppendLine($"{Encode(exe)}=1");
        theme ??= Theme;
        if (theme is not ("SYSTEM" or "LIGHT" or "DARK")) throw new ArgumentException("Неизвестная тема.");
        motion ??= Motion;
        if (motion is not ("MAX" or "NORMAL" or "OFF")) throw new ArgumentException("Неизвестный режим анимаций.");
        data.AppendLine().AppendLine("[Appearance]").AppendLine($"Theme={theme}").AppendLine($"Motion={motion}");
        foreach (var line in extra) data.AppendLine(line);

        string temp = FileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(Encoding.Unicode.GetPreamble());
                stream.Write(Encoding.Unicode.GetBytes(data.ToString()));
                stream.Flush(true);
            }
            if (File.Exists(FileName))
            {
                // Если резервирование не удалось, исходный файл не трогаем.
                File.Copy(FileName, FileName + ".bak", true);
                File.Move(temp, FileName, overwrite: true);
            }
            else File.Move(temp, FileName);
        }
        finally { try { File.Delete(temp); } catch (IOException) { } }
        Default = fallback; Rules = rules; Manual = added; Theme = theme; Motion = motion;
    }
}
