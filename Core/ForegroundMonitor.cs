using Microsoft.UI.Dispatching;

namespace LangWindow.Core;

internal sealed class ForegroundMonitor : IDisposable
{
    readonly SettingsStore settings;
    readonly DispatcherQueueTimer delay, poll;
    readonly WindowsInput.EventProc callback;
    readonly nint hook;
    nint previous;
    int retries;
    readonly ActivationPolicy activation;
    internal bool Paused { get; set; }
    internal Action<string>? Missing { get; init; }
    internal Action? LegacyDetected { get; init; }

    internal ForegroundMonitor(SettingsStore store)
    {
        settings = store;
        var dispatcher = DispatcherQueue.GetForCurrentThread();
        delay = dispatcher.CreateTimer();
        delay.IsRepeating = false;
        delay.Tick += (_, _) => Check();
        poll = dispatcher.CreateTimer();
        previous = WindowsInput.GetForegroundWindow();
        activation = new(WindowsInput.Resolve(previous).Exe);
        callback = (_, _, window, _, _, _, _) =>
        {
            if (window != 0) dispatcher.TryEnqueue(() => Changed(window));
        };
        hook = WindowsInput.SetWinEventHook(3, 3, 0, callback, 0, 0, 0);
        // В штатном режиме нет опроса раскладки. Редкая проверка нужна для запуска
        // прежнего EXE в обратном порядке, в том числе в скрытом режиме.
        poll.Interval = TimeSpan.FromMilliseconds(hook == 0 ? 130 : 2000);
        poll.Tick += (_, _) =>
        {
            if (SingleInstance.LegacyPresent()) { LegacyDetected?.Invoke(); return; }
            if (hook != 0) return;
            var hwnd = WindowsInput.GetForegroundWindow();
            if (hwnd != 0 && hwnd != previous) Changed(hwnd);
        };
        poll.Start();
    }
    void Changed(nint hwnd) { previous = hwnd; retries = 0; Schedule(45); }
    void Schedule(int milliseconds)
    {
        delay.Stop();
        delay.Interval = TimeSpan.FromMilliseconds(milliseconds);
        delay.Start();
    }
    void Check()
    {
        if (SingleInstance.LegacyPresent()) { LegacyDetected?.Invoke(); return; }
        var hwnd = WindowsInput.GetForegroundWindow();
        if (hwnd == 0) return;
        var app = WindowsInput.Resolve(hwnd);
        if (app.Exe == "")
        {
            if (app.Pid == 0 && retries++ < 2) Schedule(65);
            return;
        }
        if (app.Exe.Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase) && retries++ < 3)
        { Schedule(80); return; }
        if (hwnd != WindowsInput.GetForegroundWindow() || !activation.Enter(app.Exe,Paused)) return;
        string lang = settings.Resolve(app.Exe, app.Host);
        if (WindowsInput.Request(app, lang, hwnd) == ChangeResult.Missing) Missing?.Invoke(lang);
    }
    public void Dispose()
    {
        delay.Stop(); poll.Stop();
        if (hook != 0) WindowsInput.UnhookWinEvent(hook);
        GC.KeepAlive(callback);
    }
}
