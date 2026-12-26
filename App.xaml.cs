using LangWindow.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Runtime.InteropServices;

namespace LangWindow;

public partial class App : Application
{
    [DllImport("user32", CharSet=CharSet.Unicode)]
    static extern int MessageBox(nint owner, string message, string title, uint flags);
    readonly SingleInstance instance = new();
    readonly HashSet<string> reported = [];
    SettingsStore settings = null!;
    ForegroundMonitor monitor = null!;
    Tray tray = null!;
    MainWindow? window;
    bool closing;

    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // Деинсталлятор удаляет только собственную команду Run. При обновлении
        // этот режим не вызывается, INI и выбор пользователя сохраняются.
        if (Environment.GetCommandLineArgs().Contains("--remove-own-startup"))
        {
            try { SingleInstance.SetStartup(false); }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException) { }
            instance.Dispose(); Exit(); return;
        }
        bool silent = Environment.GetCommandLineArgs().Contains("--tray");
        if (!instance.First)
        {
            nint hwnd = SingleInstance.FindWindowEx(0, 0, "Static", Tray.Caption);
            if (!silent && hwnd != 0) WindowsInput.PostMessageW(hwnd, Tray.Open, 0, 0);
            instance.Dispose(); Exit(); return;
        }
        if (SingleInstance.LegacyPresent())
        {
            if (!silent) MessageBox(0, "Сначала выберите «Выход» в трее предыдущей версии «Языка окон». Одновременно два переключателя не запускаются.", "Язык окон", 48);
            instance.Dispose(); Exit(); return;
        }
#if INTERFACE_TEST
        RunChecks();
#else
        settings = new(Path.Combine(AppContext.BaseDirectory, "LangWindow.ini"));
        tray = new Tray(Command);
        monitor = new ForegroundMonitor(settings) { Missing = Warn, LegacyDetected = Shutdown };
        if (!silent) Show();
        if (settings.ReadOnly) tray.Notify("Не удалось прочитать LangWindow.ini. Запись отключена.");
        var loaded = WindowsInput.Layouts();
        foreach (var lang in settings.Rules.Values.Append(settings.Default).Distinct())
            if (lang != "KEEP" && !loaded.ContainsKey(lang)) Warn(lang);
#endif
    }
    void Warn(string lang)
    {
        if (reported.Add(lang)) tray.Notify($"Добавьте раскладку {lang} в разделе «Время и язык» параметров Windows. Проверьте её с помощью Win + Пробел.");
    }
    void Command(int action)
    {
        try
        {
            switch (action)
            {
                case 1: Show(); break;
                case 2: monitor.Paused = !monitor.Paused; tray.Update(monitor.Paused); break;
                case 3: SingleInstance.SetStartup(!SingleInstance.Startup); break;
                case 4: Shutdown(); return;
            }
        }
        catch (Exception ex) { MessageBox(0, ex.Message, "Язык окон", 48); }
        window?.Sync(monitor.Paused);
    }

    async void Show()
    {
        if (window == null)
        {
            window = new MainWindow(settings, Command, monitor.Paused);
            window.AppWindow.Closing += (_, e) =>
            {
                if (!closing) { e.Cancel = true; window.AppWindow.Hide(); }
            };
        }
        window.Sync(monitor.Paused);
        if (window.AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter { State: Microsoft.UI.Windowing.OverlappedPresenterState.Minimized } p) p.Restore();
        window.AppWindow.Show();
        window.Activate();
        await window.Load(false);
    }

    void Shutdown()
    {
        if (closing) return;
        closing = true;
        monitor.Dispose();
        tray.Dispose();
        window?.Close();
        instance.Dispose();
        Exit();
    }
}
