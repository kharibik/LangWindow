#if INTERFACE_TEST
using LangWindow.Core;
using System.Diagnostics;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;

namespace LangWindow;

// Отдельная конфигурация без автозапуска, переключателя и доступа к пользовательскому INI.
public partial class App
{
    async void RunChecks()
    {
        string directory = Environment.GetEnvironmentVariable("LANGWINDOW_PREVIEW")!;
        void Log(string message) => File.AppendAllText(Path.Combine(directory,"report.log"), message + Environment.NewLine);
        try
        {
            UnhandledException += (_, args) => Log(args.Exception.ToString());
            var store = new SettingsStore(Path.Combine(directory,Guid.NewGuid()+".ini"));
            Log("start");
            window = new MainWindow(store, _ => {}, false);
            window.Activate();
            await window.Load(true);
            await window.Check(directory, Log);
            using var self = Process.GetCurrentProcess();
            var browser = self.Modules.Cast<ProcessModule>().Where(x =>
                x.ModuleName.Contains("webview",StringComparison.OrdinalIgnoreCase) || x.ModuleName.Contains("libcef",StringComparison.OrdinalIgnoreCase));
            Log("Browser modules " + browser.Count());
            Log("OK");
        }
        catch (Exception e) { Log(e.ToString()); }
        finally { window?.Close(); instance.Dispose(); Exit(); }
    }
}

public sealed partial class MainWindow
{
    bool? testSystemDark;
    internal async Task Check(string directory, Action<string> log)
    {
        void Assert(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException(detail);
            log("OK " + detail);
        }
        async Task Shot(string name)
        {
            // RenderTargetBitmap не захватывает системную подложку DWM.
            // Снимки показывают штатный непрозрачный вариант интерфейса.
            var oldBase = OpaqueBase.Visibility;
            OpaqueBase.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
            await Task.Delay(580);
            var view = new RenderTargetBitmap();
            await view.RenderAsync(Root);
            OpaqueBase.Visibility = oldBase;
            var pixels = await view.GetPixelsAsync();
            using var stream = File.Open(Path.Combine(directory,name+".png"), FileMode.Create, FileAccess.ReadWrite);
            using var output = stream.AsRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, output);
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)view.PixelWidth, (uint)view.PixelHeight, 96, 96, pixels.ToArray());
            await encoder.FlushAsync();
            log($"rendered {name} {view.PixelWidth}x{view.PixelHeight}");
        }
        Progress.IsIndeterminate = false;
        Assert(vm.All.Count > 10, "catalog " + vm.All.Count);
        // Снимки не должны содержать реальные пути и значки сторонних приложений.
        var demo = new List<ProgramInfo>();
        foreach (var (exe,title) in new[] { ("DraftsDemo.exe","Черновики"),("ReaderDemo.exe","Читалка"),("CodeDemo.exe","Редактор кода"),
            ("NotesDemo.exe","Заметки"),("LedgerDemo.exe","Расчёты"),("FoldersDemo.exe","Папки"),("ShellDemo.exe","Командная строка"),
            ("CanvasDemo.exe","Рисование"),("LettersDemo.exe","Письма"),("PlansDemo.exe","Планы"),("ArchiveDemo.exe","Архив") })
        {
            demo.Add(new ProgramInfo(exe) { Title = title, Open = demo.Count < 2,
                Running = demo.Count < 3, Installed = true, Store = demo.Count is 3 or 4 });
        }
        Assert(demo.All(r => r.FilePath.Length == 0 && r.Logo == null), "neutral preview");
        settings.Update(["DraftsDemo.exe", "NotesDemo.exe"],"RU");
        settings.Update(["ReaderDemo.exe","CodeDemo.exe","ShellDemo.exe"], "EN");
        settings.Update(["LedgerDemo.exe"], "KEEP");
        vm.SetItems(demo);
        Render();
        await Shot("Applications");
        if (!HighContrast)
        {
            ThemePicker.SelectedIndex = 1;
            await Task.Delay(260);
            Assert(Root.ActualTheme == Microsoft.UI.Xaml.ElementTheme.Light, "light theme");
            await Shot("Light");
            ThemePicker.SelectedIndex = 2;
            await Task.Delay(260);
            Assert(Root.ActualTheme == Microsoft.UI.Xaml.ElementTheme.Dark, "dark theme");
            await Shot("Dark");
            ThemePicker.SelectedIndex = 0;
            foreach (bool dark in new[] { false, true, false })
            {
                testSystemDark = dark;
                ColorsChanged(uiSettings, EventArgs.Empty);
                await Task.Delay(170);
                Assert(Root.ActualTheme == (dark ? Microsoft.UI.Xaml.ElementTheme.Dark : Microsoft.UI.Xaml.ElementTheme.Light), "simulated system change " + dark);
            }
            testSystemDark = null;
            ApplyTheme();
            Assert(settings.Theme == "SYSTEM", "system preference");
        }
        Assert(ThemeFor("DARK",true,true) == Microsoft.UI.Xaml.ElementTheme.Default, "high contrast overrides theme");
        log("Mica " + (SystemBackdrop != null) + ", system contrast " + HighContrast);
        Search.Text = "reader";
        await Task.Delay(180);
        Assert(vm.Visible.Count == 1, "search");
        SelectAll(this, new());
        Search.Text = "Заметки";
        await Task.Delay(180);
        SelectAll(this, new());
        Assert(vm.Checks.Count == 2 && CheckedText.Text.Contains("Скрыто"), "checks across searches");
        Search.Text = "";
        Render();
        await Shot("Selected");
        SaveRules(vm.Checks.ToArray(), "KEEP", true);
        Assert(vm.Checks.Count == 0 && settings.Rules["ReaderDemo.exe"] == "KEEP","bulk");
        SaveRules(["ReaderDemo.exe"],"",false);
        Assert(!settings.Rules.ContainsKey("ReaderDemo.exe"),"reset");
        SetPage(1);
        Assert(vm.Visible.Count == settings.Rules.Count,"rules filter");
        await Shot("Rules");
        SetPage(2); SettingsNav.Focus(Microsoft.UI.Xaml.FocusState.Programmatic);
        IniPath.Text = @"%LOCALAPPDATA%\Programs\LangWindow\LangWindow.ini";
        await Shot("Preferences");
        GeneralSettings.SelectedIndex = 1;
        Assert(settings.Default == "EN" && General.SelectedIndex == 1,"default");
        Sync(true); Assert(PauseLabel.Text == "Продолжить","pause");
        SetPage(0);
        for (int i=0;i<6;i++) { Filter.SelectedIndex=i; Render(); }
        log("all filters");
        Assert(!MotionSettings.For("MAX",false).Enabled, "system animations veto");
        Assert(MotionSettings.For("MAX",true).Hover > MotionSettings.For("NORMAL",true).Hover, "motion strengths");
        log("system animation flag " + uiSettings.AnimationsEnabled);
        if (uiSettings.AnimationsEnabled)
        {
            MotionPicker.SelectedIndex = 0;
            Assert(motion.Enabled && settings.Motion == "MAX", "maximum");
            Spring(RefreshButton,motion.Hover);
            await Task.Delay(32);
            Spring(RefreshButton,motion.Down);
            await Task.Delay(40);
            Spring(RefreshButton,1);
            for (int i=0;i<9;i++) { SetPage(i%3); await Task.Delay(50); }
            MotionPicker.SelectedIndex = 2;
            Assert(!motion.Enabled && Programs.ItemContainerTransitions.Count == 0, "animations off");
            MotionPicker.SelectedIndex = 1;
            Assert(settings.Motion == "NORMAL" && motion.Enabled, "ordinary");
        }
        SetPage(0);
        await Task.Delay(420);
        Assert(new SettingsStore(settings.FileName).Motion == settings.Motion, "persisted motion");
        await Shot("AfterMotion");
    }
}
#endif
