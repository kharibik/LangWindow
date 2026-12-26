using LangWindow.Core;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Storage.Pickers;
using Windows.Graphics;
using VirtualKey = Windows.System.VirtualKey;
using WinRT.Interop;

namespace LangWindow;

public sealed partial class MainWindow : Window
{
    readonly SettingsStore settings;
    readonly CatalogViewModel vm;
    readonly Action<int> command;
    readonly DispatcherQueueTimer debounce;
    static readonly string[] Languages = ["KEEP","EN","RU"];
    bool syncing, busy, ready;
    string[] pendingFiles = [];
    bool dialogPending;

    internal MainWindow(SettingsStore store, Action<int> command, bool paused)
    {
        settings = store;
        vm = new(store);
        this.command = command;
        InitializeComponent();
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "LangWindow.ico"));
        var display = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        var area = display.WorkArea;
        double scale = GetDpiForWindow(WindowNative.GetWindowHandle(this)) / 96d;
        int w = Math.Min((int)(1140 * scale), area.Width - 34);
        int h = Math.Min((int)(823 * scale), area.Height - 26);
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width-w)/2, area.Y+(area.Height-h)/2, w, h));
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.PreferredMinimumWidth = Math.Min(w,(int)(920 * scale));
            p.PreferredMinimumHeight = Math.Min(h,(int)(552 * scale));
        }
        debounce = DispatcherQueue.CreateTimer();
        debounce.Interval = TimeSpan.FromMilliseconds(90);
        debounce.IsRepeating = false;
        debounce.Tick += (_, _) => Render();
        General.ItemsSource = Languages.Select(AppRow.Label).ToArray();
        GeneralSettings.ItemsSource = Languages.Select(AppRow.Label).ToArray();
        Filter.SelectedIndex = 0;
        IniPath.Text = store.FileName;
        Root.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(OnKey), true);
        Root.Loaded += (_, _) =>
        {
            Search.Focus(FocusState.Programmatic);
            if (store.ReadOnly) Alert("Не удалось прочитать LangWindow.ini. Сохранение отключено.");
        };
        InitTheme();
        InitMotion();
        SetPage(0);
        Sync(paused);
        ready = true;
    }

    [System.Runtime.InteropServices.DllImport("user32")] static extern uint GetDpiForWindow(nint hwnd);
    static Visibility ShowIf(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    internal void Sync(bool paused)
    {
        syncing = true;
        try
        {
            General.SelectedIndex = GeneralSettings.SelectedIndex = Array.IndexOf(Languages, settings.Default);
            StateDot.Fill = AppRow.Resource(paused ? "SystemFillColorCautionBrush" : "SystemFillColorSuccessBrush");
            StateText.Text = paused ? "Пауза" : "Активно";
            PauseIcon.Glyph = paused ? "\uE768" : "\uE769";
            PauseLabel.Text = paused ? "Продолжить" : "Пауза";
            AutoStart.IsOn = SingleInstance.Startup;
        }
        finally { syncing = false; }
    }

    internal async Task Load(bool full)
    {
        if (busy) return;
        busy = true;
        RefreshButton.IsEnabled = false;
        Progress.Visibility = Visibility.Visible;
        Progress.IsIndeterminate = true;
        var known = settings.Rules.Keys.Union(settings.Manual).ToArray();
        var previous = !full && vm.All.Count != 0 ? vm.All.Select(r => r.Info.Copy()).ToArray() : null;
        var list = new Catalog();
        var queue = DispatcherQueue;
        try
        {
            await Task.Run(() => list.Scan(known, first => queue.TryEnqueue(() =>
            {
                if (busy && vm.All.Count == 0) { vm.SetItems(first); Render(); }
            }), previous));
            foreach (var exe in settings.Manual.Union(settings.Rules.Keys)) list.Add(exe);
            foreach (var file in pendingFiles) list.Add(Path.GetFileName(file), file);
            pendingFiles = [];
            vm.SetItems(list.Items.Values);
            vm.Checks.IntersectWith(list.Items.Keys);
        }
        catch (Exception ex) { Alert("Не удалось полностью обновить список. " + ex.Message); }
        finally
        {
            busy = false;
            Progress.IsIndeterminate = false;
            Progress.Visibility = Visibility.Collapsed;
            RefreshButton.IsEnabled = true;
            Render();
        }
    }

    void Render()
    {
        if (!ready) return;
        vm.Filter(Filter.SelectedIndex, Search.Text);
        PresentRows(vm.Visible);
        Count.Text = vm.Visible.Count.ToString();
        Empty.Text = busy ? "Ищем приложения…" : Search.Text.Trim() != "" ? "Нет совпадений" :
            vm.Page == 1 ? "У вас пока нет правил" : "В этой группе нет приложений";
        Empty.Visibility = ShowIf(vm.Visible.Count == 0);
        Counts();
    }
    void Counts()
    {
        int count = vm.Checks.Count, visible = vm.Visible.Count(x => x.Selected), hidden = count-visible;
        AllBox.IsChecked = visible == 0 ? false : visible == vm.Visible.Count ? true : null;
        AllBox.IsEnabled = AllButton.IsEnabled = vm.Visible.Count != 0;
        ClearButton.IsEnabled = count > 0;
        CheckedText.Text = count == 0 ? $"Правил задано  ·  {settings.Rules.Count}" :
            $"Выбрано  ·  {count}" + (hidden > 0 ? $"    Скрыто  ·  {hidden}" : "");
        DefaultPane.Visibility = ShowIf(count == 0);
        ApplyBar.Visibility = ShowIf(count > 0);
    }

    void SetPage(int page)
    {
        int from = vm.Page;
        BeginNavigation(from, page);
        vm.Page = page;
        var buttons = new[] {AppsNav, RulesNav, SettingsNav};
        var markers = new[] {AppsMark, RulesMark, SettingsMark};
        for (int i=0; i<3; i++)
        {
            markers[i].Visibility = ShowIf(page == i);
            buttons[i].Background = AppRow.Resource(page == i ? "SubtleFillColorSecondaryBrush" : "SubtleFillColorTransparentBrush");
        }
        Heading.Text = page switch { 0 => "Приложения", 1 => "Мои правила", _ => "Настройки" };
        CountPill.Visibility = Tools.Visibility = Table.Visibility = Footer.Visibility = SearchBar.Visibility = ShowIf(page != 2);
        Preferences.Visibility = ShowIf(page == 2);
        if (page != 2)
        {
            Search.Text = "";
            Filter.SelectedIndex = page == 1 ? 4 : 0;
            Filter.IsEnabled = page == 0;
            Render();
        }
        EndNavigation(from,page);
    }

    void Navigate(object sender, RoutedEventArgs args) => SetPage(int.Parse((string)((Button)sender).Tag));
    void HideWindow(object sender, RoutedEventArgs args) => AppWindow.Hide();
    void OnKey(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape && !dialogPending && !Filter.IsDropDownOpen && !General.IsDropDownOpen && !GeneralSettings.IsDropDownOpen)
        { e.Handled = true; AppWindow.Hide(); }
    }
    void TogglePause(object sender, RoutedEventArgs args) => command(2);
    void StartupToggled(object sender, RoutedEventArgs args) { if (ready && !syncing) command(3); }
    async void Refresh(object sender, RoutedEventArgs args) => await Load(true);
    void FilterChanged(object sender, SelectionChangedEventArgs args) => Render();
    void SearchChanged(object sender, TextChangedEventArgs args)
    {
        if (!ready) return;
        debounce.Stop(); debounce.Start();
    }
    void Sort(object sender, RoutedEventArgs args)
    {
        string key = (string)((Button)sender).Tag;
        vm.Descending = vm.SortBy == key && !vm.Descending;
        vm.SortBy = key;
        Render();
    }
    static AppRow? Row(object sender) => (sender as FrameworkElement)?.DataContext as AppRow;
    void MarkRow(object sender, RoutedEventArgs args)
    {
        if (Row(sender) is not AppRow row) return;
        SetCheck(row, ((CheckBox)sender).IsChecked == true);
        Counts();
    }
    void DoubleRow(object sender, DoubleTappedRoutedEventArgs args)
    {
        for (var element = args.OriginalSource as DependencyObject; element != null && !ReferenceEquals(element, sender); element = VisualTreeHelper.GetParent(element))
            if (element is CheckBox or Button) return;
        if (Row(sender) is not AppRow row) return;
        SetCheck(row, !row.Selected);
        Counts();
    }
    void SetCheck(AppRow row, bool value)
    {
        if (value) vm.Checks.Add(row.Exe); else vm.Checks.Remove(row.Exe);
        row.NotifyChecked();
    }
    void SelectAll(object sender, RoutedEventArgs args)
    {
        foreach (var row in vm.Visible) SetCheck(row, true);
        Counts();
    }
    void CheckAll(object sender, RoutedEventArgs args)
    {
        bool value = vm.Visible.Any(x => !x.Selected);
        foreach (var row in vm.Visible) SetCheck(row, value);
        Counts();
    }
    void ClearChecks(object sender, RoutedEventArgs args)
    {
        vm.Checks.Clear();
        foreach (var row in vm.All) row.NotifyChecked();
        Counts();
    }
    void RuleMenu(object sender, RoutedEventArgs args)
    {
        if (Row(sender) is not AppRow row) return;
        var flyout = new MenuFlyout();
        foreach (var value in new[] {"EN","RU","KEEP",""})
        {
            if (value == "") flyout.Items.Add(new MenuFlyoutSeparator());
            var item = new MenuFlyoutItem { Text = value == "" ? "Сбросить правило" : AppRow.Label(value) };
            if (settings.Rules.GetValueOrDefault(row.Exe, "") == value) item.Icon = new SymbolIcon(Symbol.Accept);
            item.Click += (_, _) => SaveRules([row.Exe], value, false);
            flyout.Items.Add(item);
        }
        flyout.ShowAt((Button)sender);
    }

    bool Allowed(string value)
    {
        if (value is not ("EN" or "RU") || WindowsInput.Layouts().ContainsKey(value)) return true;
        Alert($"Windows не нашла раскладку {value}. Добавьте клавиатуру в «Параметры» → «Время и язык» → «Язык и регион» (в Windows 10 — «Язык»). Затем проверьте её через Win + Пробел.");
        return false;
    }

    void Apply(object sender, RoutedEventArgs args) => SaveRules(vm.Checks.ToArray(), (string)((Button)sender).Tag, true);
    void SaveRules(string[] names, string language, bool clear)
    {
        if (!Allowed(language)) return;
        try
        {
            settings.Update(names, language);
            if (clear) ClearChecks(this, new RoutedEventArgs());
            foreach (var row in vm.All) row.NotifyLanguage();
            if (vm.Page == 1 || Filter.SelectedIndex == 4 || vm.SortBy == "Language") Render(); else Counts();
        }
        catch (Exception ex) { SaveError(ex); }
    }
    void DefaultChanged(object sender, SelectionChangedEventArgs args)
    {
        if (!ready || syncing || sender is not ComboBox box || box.SelectedIndex < 0) return;
        string lang = Languages[box.SelectedIndex];
        if (settings.Default == lang) return;
        try
        {
            if (Allowed(lang)) settings.Update(general: lang);
            foreach (var row in vm.All) row.NotifyLanguage();
        }
        catch (Exception ex) { SaveError(ex); }
        finally { Sync(StateText.Text == "Пауза"); }
    }
    void SaveError(Exception ex) => Alert("Настройки не сохранены. Проверьте права на запись INI и резервной копии. " + ex.Message);

    FileOpenPicker Picker(string extension)
    {
        var picker = new FileOpenPicker();
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
        picker.FileTypeFilter.Add(extension);
        return picker;
    }
    async void AddExe(object sender, RoutedEventArgs args)
    {
        try
        {
            var files = await Picker(".exe").PickMultipleFilesAsync();
            if (files.Count == 0) return;
            var paths = files.Select(x => x.Path).Where(x => Catalog.LocalPath(x) && SettingsStore.Valid(Path.GetFileName(x))).ToArray();
            if (paths.Length != files.Count) { Alert("Выберите обычные локальные файлы EXE."); return; }
            var names = paths.Select(x => Path.GetFileName(x)!).ToArray();
            settings.Update(manual:names);
            pendingFiles = paths;
            vm.Checks.Clear(); vm.Checks.UnionWith(names);
            SetPage(0);
            Filter.SelectedIndex = 5;
            await Load(false);
        }
        catch (Exception ex) { SaveError(ex); }
    }

    async void Import(object sender, RoutedEventArgs args)
    {
        try
        {
            var file = await Picker(".ini").PickSingleFileAsync();
            if (file == null) return;
            if (!Catalog.LocalPath(file.Path)) { Alert("Выберите INI на локальном диске."); return; }
            var source = new SettingsStore(file.Path);
            if (source.ReadOnly || !File.ReadLines(file.Path).Any(x => x.Trim().Equals("[Rules]",StringComparison.OrdinalIgnoreCase)))
            { Alert("Не удалось прочитать правила «Языка окон»."); return; }
            var answer = await Dialog("Импорт правил", $"Заменить текущие настройки? Найдено правил — {source.Rules.Count}. Исходный файл останется без изменений.", "Импортировать");
            if (answer != ContentDialogResult.Primary) return;
            settings.Update(import:source);
            Sync(StateText.Text == "Пауза");
            vm.Checks.Clear();
            await Load(true);
            SetPage(1);
        }
        catch (Exception ex) { SaveError(ex); }
    }

    async void Alert(string text) => await Dialog("Язык окон", text, "");
    async Task<ContentDialogResult> Dialog(string title, string text, string confirm)
    {
        if (dialogPending || Root.XamlRoot == null) return ContentDialogResult.None;
        dialogPending = true;
        try
        {
            var dialog = new ContentDialog { Title = title, Content = text, XamlRoot = Root.XamlRoot, RequestedTheme = Root.RequestedTheme,
                PrimaryButtonText = confirm, CloseButtonText = confirm == "" ? "Понятно" : "Отмена" };
            return await dialog.ShowAsync();
        }
        finally { dialogPending = false; }
    }
    void IconChanged(FrameworkElement sender, DataContextChangedEventArgs args) => SetIcon((Image)sender);
    void IconLoaded(object sender, RoutedEventArgs args) => SetIcon((Image)sender);
    async void SetIcon(Image image)
    {
        image.Source = null;
        if (VisualTreeHelper.GetParent(image) is not Grid parent || parent.Children[0] is not FontIcon fallback) return;
        fallback.Visibility = Visibility.Visible;
        if (image.DataContext is not AppRow row) return;
        var bitmap = await Icons.Get(row.Info.Logo ?? row.Info.FilePath);
        if (bitmap == null && row.Info.Logo != null) bitmap = await Icons.Get(row.Info.FilePath);
        if (image.DataContext == row && bitmap != null)
        {
            image.Source = bitmap;
            fallback.Visibility = Visibility.Collapsed;
        }
    }
}
