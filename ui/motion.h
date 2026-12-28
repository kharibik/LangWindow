#pragma once
namespace interactions=comp::Interactions;
using Preview=Hosting::ElementCompositionPreview;
struct Motion{
    float damping,hover,down,cardHover,cardDown;
    int period,enter,exit;
    bool enabled()const{return enter!=0;}
    static Motion get(wstring const& preference,bool allowed){
        if(!allowed||preference==L"OFF")return {1,1,1,1,1,1,0,0};
        if(preference==L"MAX")return {.48f,1.046f,.928f,1.012f,.98f,245,285,155};
        return {.72f,1.022f,.957f,1.006f,.99f,186,180,95};
    }
    void spring(FrameworkElement e,float factor)const{
        if(!e)return;
        auto v=Preview::GetElementVisual(e);
        if(!enabled()){v.StopAnimation(L"Scale");v.Scale({1,1,1});return;}
        v.CenterPoint({float(e.ActualWidth()/2),float(e.ActualHeight()/2),0});
        auto a=v.Compositor().CreateSpringVector3Animation();
        a.DampingRatio(damping);a.Period(wintime(period));
        a.FinalValue(numerics::float3{factor,factor,1});
        a.StopBehavior(comp::AnimationStopBehavior::LeaveCurrentValue);
        v.StartAnimation(L"Scale",a);
    }
    void fade(UIElement e)const{
        auto v=Preview::GetElementVisual(e);
        v.StopAnimation(L"Opacity");v.Opacity(1);
        if(!enabled()){
            Preview::SetImplicitShowAnimation(e,nullptr);
            Preview::SetImplicitHideAnimation(e,nullptr);
            return;
        }
        auto a=v.Compositor().CreateScalarKeyFrameAnimation();
        a.Target(L"Opacity");a.InsertKeyFrame(0,0);a.InsertKeyFrame(1,1);a.Duration(wintime(enter));
        Preview::SetImplicitShowAnimation(e,a);
        auto b=v.Compositor().CreateScalarKeyFrameAnimation();
        b.Target(L"Opacity");b.InsertExpressionKeyFrame(0,L"this.StartingValue");b.InsertKeyFrame(1,0);b.Duration(wintime(exit));
        Preview::SetImplicitHideAnimation(e,b);
    }
    void footer(UIElement e)const{
        auto v=Preview::GetElementVisual(e);
        if(!enabled()){v.ImplicitAnimations(nullptr);return;}
        auto a=v.Compositor().CreateVector3KeyFrameAnimation();
        a.Target(L"Offset");a.InsertExpressionKeyFrame(1,L"this.FinalValue");a.Duration(wintime(enter));
        auto set=v.Compositor().CreateImplicitAnimationCollection();
        set.Insert(L"Offset",a);v.ImplicitAnimations(set);
    }
    void listFade(UIElement e)const{
        auto v=Preview::GetElementVisual(e);
        v.StopAnimation(L"Opacity");v.Opacity(1);
        if(enabled()){
            auto a=v.Compositor().CreateScalarKeyFrameAnimation();
            a.InsertKeyFrame(0,.68f);a.InsertKeyFrame(1,1);a.Duration(wintime(enter));v.StartAnimation(L"Opacity",a);
        }
    }
};
// Касание перенаправляется только с заголовка. Таблица прокручивается независимо.
struct Pager : implements<Pager,interactions::IInteractionTrackerOwner>{
    std::function<void(int)> navigate;
    wui::Dispatching::DispatcherQueue queue{nullptr};
    interactions::InteractionTracker tracker{nullptr};
    interactions::VisualInteractionSource source{nullptr};
    void start(FrameworkElement header,std::function<void(int)> change){
        queue=header.DispatcherQueue();navigate=std::move(change);
        auto v=Preview::GetElementVisual(header);
        tracker=interactions::InteractionTracker::CreateWithOwner(v.Compositor(),*this);
        tracker.MinPosition({-180,0,0});tracker.MaxPosition({180,0,0});
        source=interactions::VisualInteractionSource::Create(v);
        source.PositionXSourceMode(interactions::InteractionSourceMode::EnabledWithInertia);
        source.IsPositionXRailsEnabled(true);tracker.InteractionSources().Add(source);
        header.PointerPressed([weak=get_weak()](auto const& sender,input::PointerRoutedEventArgs const& e){
            if(auto self=weak.get();self&&self->source&&e.Pointer().PointerDeviceType()==wui::Input::PointerDeviceType::Touch)
                try{self->source.TryRedirectForManipulation(e.GetCurrentPoint(sender.template as<UIElement>()));}catch(hresult_error const&){}
        });
    }
    void dispose(){
        navigate=nullptr;
        if(tracker)tracker.InteractionSources().RemoveAll();
        source=nullptr;tracker=nullptr;
    }
    void InertiaStateEntered(interactions::InteractionTracker const&,interactions::InteractionTrackerInertiaStateEnteredArgs const& args){
        float x=args.NaturalRestingPosition().x;
        if(std::abs(x)>=70)queue.TryEnqueue([weak=get_weak(),x]{if(auto self=weak.get();self&&self->navigate)self->navigate(x>0?1:-1);});
    }
    void IdleStateEntered(interactions::InteractionTracker const& t,interactions::InteractionTrackerIdleStateEnteredArgs const&){
        if(std::abs(t.Position().x)>.01f)t.TryUpdatePosition({0,0,0});
    }
    // Остальные события интерфейса владельца не меняют выбранный раздел.
    void ValuesChanged(interactions::InteractionTracker const&,interactions::InteractionTrackerValuesChangedArgs const&)noexcept{}
    void RequestIgnored(interactions::InteractionTracker const&,interactions::InteractionTrackerRequestIgnoredArgs const&)noexcept{}
    void InteractingStateEntered(interactions::InteractionTracker const&,interactions::InteractionTrackerInteractingStateEnteredArgs const&)noexcept{}
    void CustomAnimationStateEntered(interactions::InteractionTracker const&,interactions::InteractionTrackerCustomAnimationStateEnteredArgs const&)noexcept{}
};
