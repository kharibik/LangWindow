// Методы Program. Разметка и параметры движения взяты из v2.0.3.
hstring nav(int i){return i==0?L"AppsNav":i==1?L"RulesNav":L"SettingsNav";}
Border mark(int i){return get<Border>(i==0?L"AppsMark":i==1?L"RulesMark":L"SettingsMark");}
void navigate(int next){
    bool moving=ready&&motion.enabled()&&page!=next&&root.XamlRoot();
    if(moving){
        resetPointer();
        try{
            if(connection)connection.Cancel();
            auto service=anim::ConnectedAnimationService::GetForCurrentView();
            service.DefaultDuration(wintime(motion.enter));
            connection=service.PrepareToAnimate(L"section",mark(page));
            connection.Configuration(anim::DirectConnectedAnimationConfiguration{});
        }catch(hresult_error const&){connection=nullptr;}
    }
    page=next;
    for(int i=0;i<3;i++){
        show(mark(i),page==i);
        get<Button>(nav(i)).Background(paint(page==i?L"NavShade":L"NavClear"));
    }
    get<TextBlock>(L"Heading").Text(page==0?tr(L"Приложения"):page==1?tr(L"Мои правила"):tr(L"Настройки"));
    for(auto key:{L"CountPill",L"Tools",L"Table",L"Footer",L"SearchBar"})show(get<UIElement>(key),page!=2);
    show(get<ScrollViewer>(L"Preferences"),page==2);
    if(page!=2){
        Guard guard(syncing);
        search.Text(L"");filter.SelectedIndex(page==1?4:0);filter.IsEnabled(page==0);
        if(ready)render();
    }
    // Между разделами перемещается только маркер. PageBody остаётся на месте.
    if(moving&&connection)try{connection.TryStart(mark(page));}catch(hresult_error const&){connection=nullptr;}
}
void applyMotion(){
    Guard guard(syncing);
    bool allow=system.AnimationsEnabled();
    auto box=get<ComboBox>(L"MotionPicker");box.IsEnabled(allow);box.SelectedIndex(allow?indexOf(cfg.motion,motions):2);
    show(get<TextBlock>(L"MotionHint"),!allow);
    auto next=Motion::get(cfg.motion,allow);
    if(ready&&motion.enter==next.enter)return;
    motion=next;resetPointer();
    if(connection){connection.Cancel();connection=nullptr;}
    anim::TransitionCollection transitions;
    if(motion.enabled()){
        transitions.Append(anim::AddDeleteThemeTransition{});
        transitions.Append(anim::ReorderThemeTransition{});
    }
    list.ItemContainerTransitions(transitions);
    for(auto name:{L"ApplyBar",L"DefaultPane",L"CountPill",L"Preferences",L"Table"})motion.fade(get<UIElement>(name));
    motion.footer(get<UIElement>(L"Footer"));
    auto v=Preview::GetElementVisual(list);v.StopAnimation(L"Opacity");v.Opacity(1);
}
FrameworkElement hit(input::PointerRoutedEventArgs const& e){
    FrameworkElement card{nullptr};
    if(!motion.enabled())return card;
    for(auto n=e.OriginalSource().try_as<DependencyObject>();n&&n!=root;n=Media::VisualTreeHelper::GetParent(n)){
        if(auto b=n.try_as<Button>())return b.IsEnabled()?b:Button{nullptr};
        if(auto r=n.try_as<ListViewItem>())return r;
        if(auto border=n.try_as<Border>();border&&border!=get<Border>(L"Table")&&border.Style()==root.Resources().Lookup(box_value(L"Card")).as<Style>())card=border;
    }
    return card;
}
void resetPointer(){
    if(hot)motion.spring(hot,1);
    if(pressed&&pressed!=hot)motion.spring(pressed,1);
    hot=pressed=nullptr;
}
void hover(FrameworkElement e){
    if(hot==e)return;
    if(hot&&hot!=pressed)motion.spring(hot,1);
    hot=e;
    if(hot&&hot!=pressed)motion.spring(hot,hot.try_as<Button>()?motion.hover:motion.cardHover);
}
void watchPress(Button b){
    b.RegisterPropertyChangedCallback(Primitives::ButtonBase::IsPressedProperty(),[this](DependencyObject const& obj,auto&&){
        safe([&]{
            auto button=obj.as<Button>();if(!motion.enabled())return;
            if(button.IsPressed()){hover(button);pressed=button;motion.spring(button,motion.down);}
            else if(pressed==button){pressed=nullptr;motion.spring(button,hot==button?motion.hover:1);}
        });
    });
    b.PointerEntered([this](auto const& sender,auto&&){safe([&]{if(motion.enabled()&&!pressed)hover(sender.template as<Button>());});});
    b.PointerExited([this](auto const& sender,auto&&){safe([&]{if(hot==sender.template as<Button>())hover(nullptr);});});
}
void initAppearance(){
    auto listen=[this](int action){
        return input::PointerEventHandler([this,action](auto&&,input::PointerRoutedEventArgs const& e){
            safe([&]{
                if(!motion.enabled())return;
                if(action==0){if(!pressed)hover(hit(e));}
                else if(action==1){
                    hover(hit(e));pressed=hot;
                    if(pressed)motion.spring(pressed,pressed.try_as<Button>()?motion.down:motion.cardDown);
                }else if(action==2){
                    resetPointer();
                    if(e.Pointer().PointerDeviceType()==wui::Input::PointerDeviceType::Mouse)hover(hit(e));
                }
                else resetPointer();
            });
        });
    };
    root.PointerMoved(listen(0));
    root.PointerPressed(listen(1));
    root.PointerReleased(listen(2));
    root.PointerCanceled(listen(3));
    root.PointerCaptureLost(listen(3));
    root.PointerExited([this](auto&&,auto&&){safe([&]{resetPointer();});});
    window.Activated([this](auto&&,WindowActivatedEventArgs const& e){safe([&]{
        if(e.WindowActivationState()==WindowActivationState::Deactivated)resetPointer();else applyMotion();
    });});
    root.Loaded([this](auto&&,auto&&){
        safe([this]{
            if(!pager)try{
                pager=make_self<Pager>();
                pager->start(get<FrameworkElement>(L"SwipeHeader"),[this](int dx){
                    if(!dialog)safe([&]{navigate(std::clamp(page+dx,0,2));});
                });
            }catch(hresult_error const&){if(pager)pager->dispose();pager=nullptr;}
            applyTheme();search.Focus(FocusState::Programmatic);
        });
    });
    root.ActualThemeChanged([this](auto&&,auto&&){queue.TryEnqueue([this]{safe([this]{palette();});});});
    colors=system.ColorValuesChanged([weak=get_weak(),q=queue](auto&&,auto&&){
        q.TryEnqueue([weak]{if(auto self=weak.get())self->safe([&]{self->applyTheme();});});
    });
}
bool contrast(){
    HIGHCONTRASTW hc{sizeof(hc)};
    return SystemParametersInfoW(SPI_GETHIGHCONTRAST,sizeof(hc),&hc,0)&&(hc.dwFlags&HCF_HIGHCONTRASTON);
}
void palette(){
    if(!root)return;
    for(int i=0;i<3;i++)get<Button>(nav(i)).Background(paint(i==page?L"NavShade":L"NavClear"));
    get<Shapes::Ellipse>(L"StateDot").Fill(paint(paused?L"CautionInk":L"SuccessInk"));
    refreshRows();
    BOOL isDark=root.ActualTheme()==ElementTheme::Dark;
    bool hc=contrast();
    if(!hc&&FAILED(DwmSetWindowAttribute(hwnd,20,&isDark,sizeof(isDark))))DwmSetWindowAttribute(hwnd,19,&isDark,sizeof(isDark));
    if(!wui::Windowing::AppWindowTitleBar::IsCustomizationSupported())return;
    auto bar=window.AppWindow().TitleBar();
    if(hc){bar.ResetToDefault();return;}
    auto color=[this](hstring k){return paint(k).as<Media::SolidColorBrush>().Color();};
    auto fg=color(L"MainInk"),bg=color(L"OpaqueBase"),inactive=color(L"SecondaryInk"),accent=color(L"SystemAccent");
    bar.ForegroundColor(fg);bar.ButtonForegroundColor(fg);bar.BackgroundColor(bg);bar.ButtonBackgroundColor(bg);
    bar.InactiveForegroundColor(inactive);bar.ButtonInactiveForegroundColor(inactive);
    bar.InactiveBackgroundColor(bg);bar.ButtonInactiveBackgroundColor(bg);
    accent.A=46;bar.ButtonHoverBackgroundColor(accent);
}
void applyTheme(){
    if(!root)return;
    Guard guard(syncing);
    bool hc=contrast();
    auto fg=system.GetColorValue(views::UIColorType::Foreground);
    bool dark=cfg.theme==L"DARK"||(cfg.theme==L"SYSTEM"&&5*fg.G+2*fg.R+fg.B>1024);
    root.RequestedTheme(hc?ElementTheme::Default:dark?ElementTheme::Dark:ElementTheme::Light);
    get<ComboBox>(L"ThemePicker").IsEnabled(!hc);
    try{
        if(!hc&&comp::SystemBackdrops::MicaController::IsSupported()){
            if(!window.SystemBackdrop())window.SystemBackdrop(Media::MicaBackdrop{});
        }else window.SystemBackdrop(nullptr);
    }catch(hresult_error const&){window.SystemBackdrop(nullptr);}
    show(get<Border>(L"OpaqueBase"),qa||!window.SystemBackdrop());
    applyMotion();palette();
}
