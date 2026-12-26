using Microsoft.UI.Composition.Interactions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using System.Numerics;
using System.Runtime.InteropServices;

namespace LangWindow;

// Перелистывание по заголовку. Расстояние и скорость учитывает композитор.
internal sealed partial class TouchPager : IInteractionTrackerOwner, IDisposable
{
    readonly FrameworkElement area;
    readonly Action<int> navigate;
    readonly Microsoft.UI.Dispatching.DispatcherQueue dispatcher;
    InteractionTracker? tracker;
    VisualInteractionSource? input;
    internal TouchPager(FrameworkElement header, Action<int> navigate)
    {
        area = header;
        this.navigate = navigate;
        dispatcher = area.DispatcherQueue;
        var visual = ElementCompositionPreview.GetElementVisual(header);
        try
        {
            tracker = InteractionTracker.CreateWithOwner(visual.Compositor,this);
            tracker.MinPosition = new Vector3(-180,0,0);
            tracker.MaxPosition = new Vector3(180,0,0);
            input = VisualInteractionSource.Create(visual);
            input.PositionXSourceMode = InteractionSourceMode.EnabledWithInertia;
            input.IsPositionXRailsEnabled = true;
            tracker.InteractionSources.Add(input);
            area.PointerPressed += Touch;
        }
        catch (Exception ex) when (ex is COMException or NotSupportedException) { Dispose(); }
    }

    void Touch(object sender, PointerRoutedEventArgs args)
    {
        if (args.Pointer.PointerDeviceType != Microsoft.UI.Input.PointerDeviceType.Touch) return;
        try { input?.TryRedirectForManipulation(args.GetCurrentPoint(area)); }
        catch (COMException) { /* Контакт мог уже исчезнуть. */ }
    }
    public void InertiaStateEntered(InteractionTracker sender, InteractionTrackerInertiaStateEnteredArgs args)
    {
        var x = args.NaturalRestingPosition.X;
        if (Math.Abs(x) >= 70) dispatcher.TryEnqueue(() => { if (tracker != null) navigate(Math.Sign(x)); });
    }
    public void IdleStateEntered(InteractionTracker sender, InteractionTrackerIdleStateEnteredArgs args)
    {
        if (tracker != null && Math.Abs(sender.Position.X) > .01f) sender.TryUpdatePosition(Vector3.Zero);
    }
    public void RequestIgnored(InteractionTracker s, InteractionTrackerRequestIgnoredArgs e) {}
    public void ValuesChanged(InteractionTracker s, InteractionTrackerValuesChangedArgs e) {}
    public void InteractingStateEntered(InteractionTracker s, InteractionTrackerInteractingStateEnteredArgs e) {}
    public void CustomAnimationStateEntered(InteractionTracker s, InteractionTrackerCustomAnimationStateEnteredArgs e) {}
    public void Dispose()
    {
        area.PointerPressed -= Touch;
        var old = tracker;
        tracker = null;
        old?.InteractionSources.RemoveAll();
        input?.Dispose();
        old?.Dispose();
    }
}
