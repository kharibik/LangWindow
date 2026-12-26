using LangWindow.Core;
using System.ComponentModel;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;

namespace LangWindow;

public sealed class AppRow : INotifyPropertyChanged
{
    readonly ProgramInfo item;
    readonly SettingsStore settings;
    readonly HashSet<string> checks;
    internal AppRow(ProgramInfo item, SettingsStore settings, HashSet<string> checks)
        => (this.item, this.settings, this.checks) = (item, settings, checks);
    internal ProgramInfo Info => item;
    public string Exe => item.Exe;
    public string Title => item.Title;
    public bool Selected => checks.Contains(Exe);
    public string State => item.Open ? "Открыто" : item.Running ? "В фоне" : item.Store ? "Microsoft Store" :
        settings.Manual.Contains(Exe) ? "Вручную" : item.Installed ? "Установлено" : "Правило";
    public string Language => settings.Rules.TryGetValue(Exe, out var value) ? Label(value) :
        settings.Default == "KEEP" ? "По умолчанию" : "Общий · " + settings.Default;
    public Brush LanguageBrush => Resource(settings.Rules.ContainsKey(Exe) ? "AccentTextFillColorPrimaryBrush" : "TextFillColorSecondaryBrush");
    public Brush StateBrush => Resource(item.Open ? "SystemFillColorSuccessBrush" : item.Running ? "AccentFillColorDefaultBrush" : "TextFillColorTertiaryBrush");
    internal static Func<string,Brush>? Palette;
    internal static Brush Resource(string key) => Palette?.Invoke(key) ?? (Brush)Application.Current.Resources[key];
    internal void NotifyColors()
    {
        PropertyChanged?.Invoke(this, new(nameof(StateBrush)));
        PropertyChanged?.Invoke(this, new(nameof(LanguageBrush)));
    }
    internal static string Label(string code) => code switch { "EN" => "EN  ·  Английский", "RU" => "RU  ·  Русский", _ => "Не менять" };
    public event PropertyChangedEventHandler? PropertyChanged;
    internal void NotifyChecked() => PropertyChanged?.Invoke(this, new(nameof(Selected)));
    internal void NotifyLanguage()
    {
        PropertyChanged?.Invoke(this, new(nameof(Language)));
        PropertyChanged?.Invoke(this, new(nameof(LanguageBrush)));
    }
}

internal sealed class CatalogViewModel(SettingsStore settings)
{
    internal HashSet<string> Checks { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal List<AppRow> All { get; private set; } = [];
    internal List<AppRow> Visible { get; private set; } = [];
    internal string SortBy = "";
    internal bool Descending;
    internal int Page;
    internal void SetItems(IEnumerable<ProgramInfo> items) => All = items.Select(x => new AppRow(x, settings, Checks)).ToList();

    internal void Filter(int scope, string text)
    {
        text = text.Trim();
        var rows = All.Where(r => (Page != 1 || settings.Rules.ContainsKey(r.Exe)) && (scope switch
        {
            1 => r.Info.Open, 2 => r.Info.Running, 3 => r.Info.Installed,
            4 => settings.Rules.ContainsKey(r.Exe), 5 => settings.Manual.Contains(r.Exe), _ => true
        }) && (r.Title.Contains(text, StringComparison.OrdinalIgnoreCase) || r.Exe.Contains(text, StringComparison.OrdinalIgnoreCase)));
        string Key(AppRow row) => SortBy switch
        {
            "Exe" => row.Exe, "State" => row.State, "Language" => row.Language, _ => row.Title
        };
        Visible = (SortBy == "" ? rows.OrderBy(r => r.Info.Open ? 0 : settings.Rules.ContainsKey(r.Exe) ? 1 : r.Info.Running ? 2 : 3)
                .ThenBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase)
            : Descending ? rows.OrderByDescending(Key, StringComparer.CurrentCultureIgnoreCase)
            : rows.OrderBy(Key, StringComparer.CurrentCultureIgnoreCase)).ToList();
    }
}

// Извлекаем только значок EXE. Не загружаем код приложения и не вызываем оболочку.
internal static class Icons
{
    [StructLayout(LayoutKind.Sequential)]
    struct IconInfo { public int Icon, X, Y; public nint Mask, Color; }
    [StructLayout(LayoutKind.Sequential)]
    struct Header
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, Bits;
        public uint Compression, ImageSize, X, Y, Used, Important;
    }
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, out nint icon, out uint id, uint n, uint flags);
    [DllImport("user32")] static extern bool GetIconInfo(nint icon, out IconInfo info);
    [DllImport("user32")] static extern bool DestroyIcon(nint icon);
    [DllImport("gdi32")] static extern bool DeleteObject(nint handle);
    [DllImport("gdi32")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] static extern bool DeleteDC(nint dc);
    [DllImport("gdi32")] static extern int GetDIBits(nint dc, nint bmp, uint start, uint lines, [Out] byte[] bytes, ref Header header, int color);
    static readonly Dictionary<string,Task<BitmapSource?>> Cache = new(StringComparer.OrdinalIgnoreCase);
    static readonly SemaphoreSlim Limit = new(3);

    internal static Task<BitmapSource?> Get(string path)
    {
        if (!Cache.TryGetValue(path, out var result)) Cache[path] = result = Read(path);
        return result;
    }

    static async Task<BitmapSource?> Read(string path)
    {
        if (path.Length == 0) return null;
        await Limit.WaitAsync();
        try
        {
            if (path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            {
                if (!await Task.Run(() => Catalog.LocalPath(path))) return null;
                using var input = File.OpenRead(path);
                using var source = input.AsRandomAccessStream();
                var png = new BitmapImage { DecodePixelWidth = 32 };
                await png.SetSourceAsync(source);
                return png;
            }
            var bytes = await Task.Run(() => Extract(path));
            if (bytes == null) return null;
            var bitmap = new WriteableBitmap(32,32);
            using var stream = bitmap.PixelBuffer.AsStream();
            stream.Write(bytes);
            bitmap.Invalidate();
            return bitmap;
        }
        catch { return null; }
        finally { Limit.Release(); }
    }

    static byte[]? Extract(string path)
    {
        if (!Catalog.LocalPath(path) || PrivateExtractIcons(path,0,32,32,out var icon,out _,1,0) != 1 || icon == 0) return null;
        try
        {
            if (!GetIconInfo(icon, out var info)) return null;
            var dc = CreateCompatibleDC(0);
            try
            {
                if (info.Color == 0 || dc == 0) return null;
                var desc = new Header { Size=40, Width=32, Height=-32, Planes=1, Bits=32 };
                var pixels = new byte[4096];
                return GetDIBits(dc, info.Color, 0,32,pixels, ref desc, 0) == 32 ? pixels : null;
            }
            finally
            {
                if (info.Mask != 0) DeleteObject(info.Mask);
                if (info.Color != 0) DeleteObject(info.Color);
                if (dc != 0) DeleteDC(dc);
            }
        }
        finally { DestroyIcon(icon); }
    }
}
