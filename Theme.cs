using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System.Runtime.InteropServices;
using Windows.UI.ViewManagement;
using WinRT.Interop;

namespace LangWindow;

public sealed partial class MainWindow
{
    readonly UISettings uiSettings = new();
    // Событие AccessibilitySettings.HighContrastChanged недоступно в части
    // unpackaged-процессов. Слушаем стандартные сообщения окна Windows.
    delegate nint ThemeCallback(nint hwnd, uint msg, nint w, nint l, nuint id, nuint data);
    ThemeCallback? onSystemChange;
    [DllImport("comctl32")] static extern bool SetWindowSubclass(nint hwnd, ThemeCallback proc, nuint id, nuint data);
    [DllImport("comctl32")] static extern bool RemoveWindowSubclass(nint hwnd, ThemeCallback proc, nuint id);
    [DllImport("comctl32")] static extern nint DefSubclassProc(nint hwnd, uint msg, nint w, nint l);
    [StructLayout(LayoutKind.Sequential)] struct ContrastInfo { public uint Size, Flags; public nint Scheme; }
    [DllImport("user32")] static extern bool SystemParametersInfoW(uint code, uint size, ref ContrastInfo info, uint flags);
    static bool HighContrast
    {
        get
        {
            var info = new ContrastInfo { Size = (uint)Marshal.SizeOf<ContrastInfo>() };
            return SystemParametersInfoW(0x42,info.Size,ref info,0) && (info.Flags & 1) != 0;
        }
    }
    static readonly string[] ThemeKeys = ["SYSTEM", "LIGHT", "DARK"];
    bool disposed, applying;
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(nint hwnd, uint key, ref int value, uint size);

    Brush PaletteBrush(string key) => key switch
    {
        "SubtleFillColorSecondaryBrush" => NavShade.Background,
        "SubtleFillColorTransparentBrush" => NavClear.Background,
        "SystemFillColorSuccessBrush" => SuccessInk.Background,
        "SystemFillColorCautionBrush" => CautionInk.Background,
        "TextFillColorSecondaryBrush" => SecondaryInk.Background,
        "TextFillColorTertiaryBrush" => TertiaryInk.Background,
        "AccentTextFillColorPrimaryBrush" => AccentInk.Background,
        "AccentFillColorDefaultBrush" => AccentFill.Background,
        _ => MainInk.Background
    };

    void InitTheme()
    {
        ThemePicker.SelectedIndex = Array.IndexOf(ThemeKeys,settings.Theme);
        AppRow.Palette = PaletteBrush;
        Root.ActualThemeChanged += ThemeChanged;
        Root.Loaded += (_,_) => ApplyTheme();
        uiSettings.ColorValuesChanged += ColorsChanged;
        nint hwnd = WindowNative.GetWindowHandle(this);
        onSystemChange = (window,msg,w,l,id,data) =>
        {
            if (msg is 0x001A or 0x031A or 0x0320 or 0x0015) themeQueue.TryEnqueue(ApplyTheme);
            return DefSubclassProc(window,msg,w,l);
        };
        SetWindowSubclass(hwnd,onSystemChange,37,0);
        Closed += (_,_) =>
        {
            disposed = true;
            AppRow.Palette = null;
            Root.ActualThemeChanged -= ThemeChanged;
            uiSettings.ColorValuesChanged -= ColorsChanged;
            RemoveWindowSubclass(hwnd,onSystemChange,37);
        };
        ApplyTheme();
    }

    void ThemeSelected(object sender, SelectionChangedEventArgs args)
    {
        int index = ThemePicker.SelectedIndex;
        if (!ready || index < 0 || ThemeKeys[index] == settings.Theme) return;
        try { settings.Update(theme: ThemeKeys[index]); ApplyTheme(); }
        catch (Exception ex) { ThemePicker.SelectedIndex = Array.IndexOf(ThemeKeys,settings.Theme); SaveError(ex); }
    }

    void ColorsChanged(UISettings sender, object args) => themeQueue.TryEnqueue(ApplyTheme);

    readonly Microsoft.UI.Dispatching.DispatcherQueue themeQueue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
    void ThemeChanged(FrameworkElement sender, object args) => themeQueue.TryEnqueue(RefreshPalette);

    internal static ElementTheme ThemeFor(string key, bool highContrast, bool systemDark) =>
        highContrast ? ElementTheme.Default : key switch
        { "LIGHT" => ElementTheme.Light, "DARK" => ElementTheme.Dark, _ => systemDark ? ElementTheme.Dark : ElementTheme.Light };

    bool SystemDark
    {
        get
        {
#if INTERFACE_TEST
            if (testSystemDark.HasValue) return testSystemDark.Value;
#endif
            var foreground = uiSettings.GetColorValue(UIColorType.Foreground);
            return 5 * foreground.G + 2 * foreground.R + foreground.B > 8 * 128;
        }
    }

    void ApplyTheme()
    {
        if (disposed || applying) return;
        applying = true;
        try
        {
            bool contrast = HighContrast;
            if (ready) ApplyMotion();
            Root.RequestedTheme = ThemeFor(settings.Theme, contrast, SystemDark);
            ThemePicker.IsEnabled = !contrast;
            try
            {
                if (!contrast && MicaController.IsSupported()) SystemBackdrop ??= new MicaBackdrop();
                else SystemBackdrop = null;
            }
            catch (Exception ex) when (ex is COMException or NotSupportedException) { SystemBackdrop = null; }
            OpaqueBase.Visibility = ShowIf(SystemBackdrop == null);
            RefreshPalette();
            themeQueue.TryEnqueue(RefreshPalette);
        }
        finally { applying = false; }
    }

    void RefreshPalette()
    {
        if (disposed) return;
        var nav = new[] {AppsNav, RulesNav, SettingsNav};
        for (int i=0; i<nav.Length; i++)
            nav[i].Background = i == vm.Page ? NavShade.Background : NavClear.Background;
        StateDot.Fill = StateText.Text == "Пауза" ? CautionInk.Background : SuccessInk.Background;
        foreach (var row in vm.All) row.NotifyColors();

        // Для Win10 со стандартным заголовком сохраняется системная рамка DWM.
        var handle = WindowNative.GetWindowHandle(this);
        int dark = Root.ActualTheme == ElementTheme.Dark ? 1 : 0;
        if (!HighContrast && DwmSetWindowAttribute(handle,20,ref dark,4) != 0)
            DwmSetWindowAttribute(handle,19,ref dark,4);
        if (!AppWindowTitleBar.IsCustomizationSupported()) return;
        var bar = AppWindow.TitleBar;
        if (HighContrast) { bar.ResetToDefault(); return; }
        if (MainInk.Background is SolidColorBrush fg && OpaqueBase.Background is SolidColorBrush bg)
        {
            bar.ForegroundColor = bar.ButtonForegroundColor = fg.Color;
            bar.BackgroundColor = bar.ButtonBackgroundColor = bg.Color;
            if (SecondaryInk.Background is SolidColorBrush secondary)
                bar.InactiveForegroundColor = bar.ButtonInactiveForegroundColor = secondary.Color;
            bar.InactiveBackgroundColor = bar.ButtonInactiveBackgroundColor = bg.Color;
            if (SystemAccent.Background is SolidColorBrush accent)
                bar.ButtonHoverBackgroundColor = Windows.UI.Color.FromArgb(46,accent.Color.R,accent.Color.G,accent.Color.B);
        }
    }
}
