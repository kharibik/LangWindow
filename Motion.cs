using System.Collections.ObjectModel;
using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;

namespace LangWindow;

public sealed partial class MainWindow
{
    static readonly string[] MotionKeys = ["MAX","NORMAL","OFF"];
    MotionSettings motion;
    bool updatingMotion;
    FrameworkElement? hot, pressed;
    TouchPager? pager;
    ConnectedAnimation? connection;
    ObservableCollection<AppRow> displayed = [];
    static Visual VisualOf(UIElement element) => ElementCompositionPreview.GetElementVisual(element);

    void InitMotion()
    {
        Root.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(PointerMove), true);
        Root.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(PointerDown), true);
        Root.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(PointerUp), true);
        Root.AddHandler(UIElement.PointerCanceledEvent, new PointerEventHandler(CancelPointer), true);
        Root.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler(CancelPointer), true);
        Root.PointerExited += CancelPointer;
        Activated += (_,args) =>
        {
            if (args.WindowActivationState == WindowActivationState.Deactivated) ResetPointer();
            else ApplyMotion();
        };
        Root.Loaded += (_,_) =>
        {
            // Горизонтальный жест по заголовку переключает раздел. Список остаётся
            // вертикальным, по-прежнему работает колесо мыши и нет перестановки EXE вручную.
            pager ??= new TouchPager(SwipeHeader, delta =>
            {
                if (disposed || dialogPending) return;
                int next = Math.Clamp(vm.Page + delta, 0, 2);
                if (next != vm.Page) SetPage(next);
            });
        };
        Closed += (_,_) => pager?.Dispose();
        Programs.ItemsSource = displayed;
        ApplyMotion();
    }

    void MotionSelected(object sender, SelectionChangedEventArgs args)
    {
        if (!ready || updatingMotion || MotionPicker.SelectedIndex < 0) return;
        try { settings.Update(motion: MotionKeys[MotionPicker.SelectedIndex]); }
        catch (Exception ex) { SaveError(ex); }
        ApplyMotion();
    }
    void ApplyMotion()
    {
        bool enabled = uiSettings.AnimationsEnabled;
        updatingMotion = true;
        MotionPicker.IsEnabled = enabled;
        MotionHint.Visibility = ShowIf(!enabled);
        MotionPicker.SelectedIndex = enabled ? Array.IndexOf(MotionKeys,settings.Motion) : 2;
        updatingMotion = false;
        var next = MotionSettings.For(settings.Motion,enabled);
        if (next == motion) return;
        motion = next;
        ResetPointer();
        connection?.Cancel();
        connection = null;
        Programs.ItemContainerTransitions = motion.Enabled
            ? new TransitionCollection { new AddDeleteThemeTransition(), new ReorderThemeTransition() }
            : new TransitionCollection();
        foreach (var target in new FrameworkElement[] {ApplyBar, DefaultPane, CountPill, Preferences, Table})
        {
            var visual = VisualOf(target);
            visual.StopAnimation("Opacity");
            visual.Opacity = 1;
            var compositor = visual.Compositor;
            if (motion.Enabled)
            {
                var show = compositor.CreateScalarKeyFrameAnimation();
                show.Target = "Opacity";
                show.InsertKeyFrame(0,0);
                show.InsertKeyFrame(1,1);
                show.Duration = TimeSpan.FromMilliseconds(motion.Enter);
                var hide = compositor.CreateScalarKeyFrameAnimation();
                hide.Target = "Opacity";
                hide.InsertExpressionKeyFrame(0,"this.StartingValue");
                hide.InsertKeyFrame(1,0);
                hide.Duration = TimeSpan.FromMilliseconds(motion.Exit);
                ElementCompositionPreview.SetImplicitShowAnimation(target,show);
                ElementCompositionPreview.SetImplicitHideAnimation(target,hide);
            }
            else
            {
                ElementCompositionPreview.SetImplicitShowAnimation(target,null);
                ElementCompositionPreview.SetImplicitHideAnimation(target,null);
            }
        }
        ElementCompositionPreview.SetIsTranslationEnabled(PageBody,true);
        var body = VisualOf(PageBody);
        body.Properties.StopAnimation("Translation");
        body.Properties.InsertVector3("Translation",Vector3.Zero);
        VisualOf(Programs).StopAnimation("Opacity");
        VisualOf(Programs).Opacity = 1;
        var footer = VisualOf(Footer);
        if (motion.Enabled)
        {
            var offset = footer.Compositor.CreateVector3KeyFrameAnimation();
            offset.InsertExpressionKeyFrame(1,"this.FinalValue");
            offset.Target = "Offset";
            offset.Duration = TimeSpan.FromMilliseconds(motion.Enter);
            var effects = footer.Compositor.CreateImplicitAnimationCollection();
            effects["Offset"] = offset;
            footer.ImplicitAnimations = effects;
        }
        else footer.ImplicitAnimations = null;
    }

    // Не создаём обработчиков на каждую виртуализованную строку.
    FrameworkElement? Hit(PointerRoutedEventArgs args)
    {
        if (!motion.Enabled) return null;
        FrameworkElement? card = null;
        for (var node = args.OriginalSource as DependencyObject; node != null && node != Root; node = VisualTreeHelper.GetParent(node))
        {
            if (node is Button btn) return btn.IsEnabled ? btn : null;
            if (node is ListViewItem row) return row;
            if (node is Border panel && panel.Style == Root.Resources["Card"] as Style && panel != Table)
                card = panel;
        }
        return card;
    }

    void Spring(FrameworkElement? element, float factor)
    {
        if (element == null) return;
        var visual = VisualOf(element);
        if (!motion.Enabled)
        {
            visual.StopAnimation("Scale");
            visual.Scale = Vector3.One;
            return;
        }
        visual.CenterPoint = new((float)element.ActualWidth/2, (float)element.ActualHeight/2, 0);
        // Не задаём InitialValue. Композитор подхватит фактическое значение в момент прерывания.
        var spring = visual.Compositor.CreateSpringVector3Animation();
        spring.DampingRatio = motion.Damping;
        spring.Period = TimeSpan.FromMilliseconds(motion.Period);
        spring.FinalValue = new Vector3(factor,factor,1);
        spring.StopBehavior = AnimationStopBehavior.LeaveCurrentValue;
        visual.StartAnimation("Scale",spring);
    }
    void Enter(FrameworkElement? value)
    {
        if (hot == value) return;
        if (hot != pressed) Spring(hot,1);
        hot = value;
        if (hot != pressed) Spring(hot,hot is Button ? motion.Hover : motion.CardHover);
    }
    void PointerMove(object sender, PointerRoutedEventArgs e)
    {
        if (motion.Enabled && pressed == null) Enter(Hit(e));
    }
    void PointerDown(object sender, PointerRoutedEventArgs e)
    {
        if (!motion.Enabled) return;
        Enter(Hit(e));
        pressed = hot;
        Spring(pressed, pressed is Button ? motion.Down : motion.CardDown);
    }
    void PointerUp(object sender, PointerRoutedEventArgs e)
    {
        if (pressed == null) return;
        var previous = pressed;
        pressed = null;
        hot = null;
        Spring(previous,1);
        if (e.Pointer.PointerDeviceType == Microsoft.UI.Input.PointerDeviceType.Mouse) Enter(Hit(e));
    }
    void CancelPointer(object sender, PointerRoutedEventArgs e) => ResetPointer();
    void ResetPointer()
    {
        Spring(pressed,1);
        if (hot != pressed) Spring(hot,1);
        pressed = hot = null;
    }
    FrameworkElement Marker(int page) => page == 0 ? AppsMark : page == 1 ? RulesMark : SettingsMark;
    void BeginNavigation(int from, int page)
    {
        if (!ready || page == from || !motion.Enabled || Root.XamlRoot == null) return;
        ResetPointer();
        connection?.Cancel();
        connection = null;
        try
        {
            var service = ConnectedAnimationService.GetForCurrentView();
            service.DefaultDuration = TimeSpan.FromMilliseconds(motion.Enter);
            connection = service.PrepareToAnimate("section",Marker(from));
            connection.Configuration = new DirectConnectedAnimationConfiguration();
        }
        catch (System.Runtime.InteropServices.COMException) { connection = null; }
    }
    void EndNavigation(int from, int page)
    {
        if (!ready || page == from || !motion.Enabled || Root.XamlRoot == null) return;
        try { connection?.TryStart(Marker(page)); }
        catch (System.Runtime.InteropServices.COMException) { connection = null; }
        var visual = VisualOf(PageBody);
        ElementCompositionPreview.SetIsTranslationEnabled(PageBody,true);
        var move = visual.Compositor.CreateVector3KeyFrameAnimation();
        move.InsertExpressionKeyFrame(0,"this.StartingValue");
        move.InsertKeyFrame(.26f,new Vector3(Math.Sign(page-from)*motion.Travel,0,0));
        move.InsertKeyFrame(1,Vector3.Zero);
        move.Duration = TimeSpan.FromMilliseconds(motion.Enter);
        visual.Properties.StartAnimation("Translation",move);
    }

    void PresentRows(List<AppRow> rows)
    {
        if (displayed.SequenceEqual(rows)) return;
        ResetPointer();
        // Локальные изменения передаются по одному. Для большой смены выдачи
        // заменяем источник разом, чтобы не создавать тысячи событий и контейнеров.
        if (!motion.Enabled || displayed.Count == 0 || Math.Abs(displayed.Count-rows.Count)>64 ||
            !displayed.Intersect(rows).Any())
        {
            displayed = new(rows);
            Programs.ItemsSource = displayed;
            if (motion.Enabled && Root.XamlRoot != null)
            {
                var surface = VisualOf(Programs);
                var fade = surface.Compositor.CreateScalarKeyFrameAnimation();
                fade.InsertKeyFrame(0,.68f);
                fade.InsertKeyFrame(1,1);
                fade.Duration = TimeSpan.FromMilliseconds(motion.Enter);
                surface.StartAnimation("Opacity",fade);
            }
            return;
        }
        var keep = rows.ToHashSet();
        for (int i=displayed.Count-1;i>=0;i--)
            if (!keep.Contains(displayed[i])) displayed.RemoveAt(i);
        for (int i=0;i<rows.Count;i++)
        {
            if (i<displayed.Count && rows[i] == displayed[i]) continue;
            int at = displayed.IndexOf(rows[i]);
            if (at < 0) displayed.Insert(i,rows[i]);
            else displayed.Move(at,i);
        }
    }
}
