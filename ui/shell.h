static constexpr wchar_t caption[]=L"LangWindow.Native.Tray.2";
void tray(DWORD action,wstring message=L""){
    NOTIFYICONDATAW data{sizeof(data)};
    data.hWnd=trayWindow;data.uID=1;data.hIcon=icon;
    data.uFlags=NIF_ICON|NIF_TIP|NIF_MESSAGE;data.uCallbackMessage=WM_APP+1;
    wcscpy_s(data.szTip,paused?tr(L"Язык окон · Пауза"):tr(L"Язык окон · Активно"));
    if(!message.empty()){
        data.uFlags|=NIF_INFO;data.dwInfoFlags=NIIF_INFO;
        wcscpy_s(data.szInfoTitle,tr(L"Язык окон"));wcsncpy_s(data.szInfo,message.c_str(),_TRUNCATE);
    }
    bool ok=Shell_NotifyIconW(action,&data)!=FALSE;
    if(action==NIM_ADD)registered=ok;
    if(action==NIM_DELETE)registered=false;
}
void warn(wstring lang){
    if(reported.insert(lang).second&&registered)tray(NIM_MODIFY,tr(L"Добавьте раскладку ")+lang+tr(L" в разделе «Время и язык» параметров Windows. Проверьте её с помощью Win + Пробел."));
}
void warnMissing(){
    layouts=std::stoi(engine(LW_LAYOUTS));
    auto test=[this](wstring const& lang){
        if((lang==L"RU"&&!(layouts&2))||(lang==L"EN"&&!(layouts&1)))warn(lang);
    };
    test(cfg.general);
    for(auto const& [k,v]:cfg.rules)test(v);
}
void popup(){
    HMENU m=CreatePopupMenu();if(!m)return;
    AppendMenuW(m,0,1,tr(L"Настройки"));
    AppendMenuW(m,paused?MF_CHECKED:0,2,tr(L"Пауза"));
    AppendMenuW(m,autoStart()?MF_CHECKED:0,3,tr(L"Запускать вместе с Windows"));
    AppendMenuW(m,MF_SEPARATOR,0,nullptr);AppendMenuW(m,0,4,tr(L"Выход"));
    POINT point{};GetCursorPos(&point);SetForegroundWindow(trayWindow);
    int id=TrackPopupMenu(m,TPM_RETURNCMD|TPM_RIGHTBUTTON,point.x,point.y,0,trayWindow,nullptr);
    DestroyMenu(m);PostMessageW(trayWindow,WM_NULL,0,0);
    if(id)dispatch(id);
}
void dispatch(int id){
    queue.TryEnqueue([this,id]{safe([&]{
        switch(id){
            case 1:open();break;
            case 2:togglePause();break;
            case 3:toggleStartup();break;
            case 4:quit();break;
            case 5:applyTheme();break;
            case 6:warn(L"EN");break;
            case 7:warn(L"RU");break;
        }
    });});
}
static LRESULT CALLBACK proc(HWND h,UINT msg,WPARAM w,LPARAM l,UINT_PTR,DWORD_PTR raw){
    auto app=reinterpret_cast<Program*>(raw);
    if(!app->closing){
        if(h==app->trayWindow){
            if(msg==app->taskbar){app->tray(NIM_ADD);return 0;}
            if(msg==WM_APP+1){
                if(l==WM_LBUTTONDBLCLK)app->dispatch(1);
                if(l==WM_RBUTTONUP)app->safe([&]{app->popup();});
                return 0;
            }
            if(msg==WM_APP+2){app->dispatch(1);return 0;}
            if(msg==WM_APP+43){app->dispatch(w==3?4:w==2?7:6);return 0;}
        }
        if(h==app->hwnd&&(msg==WM_SETTINGCHANGE||msg==WM_SYSCOLORCHANGE||msg==WM_THEMECHANGED||msg==WM_DWMCOLORIZATIONCOLORCHANGED))app->dispatch(5);
    }
    return DefSubclassProc(h,msg,w,l);
}
void open(){
    if(!window){
        window=Window{};window.Title(tr(L"Язык окон"));
        window.as<NativeWindow>()->get_WindowHandle(&hwnd);
        auto app=window.AppWindow();
        app.SetIcon((home/L"Assets"/L"LangWindow.ico").wstring());
        MONITORINFO mi{sizeof(mi)};
        check_bool(GetMonitorInfoW(MonitorFromWindow(hwnd,MONITOR_DEFAULTTONEAREST),&mi));
        auto r=mi.rcWork;
        auto scale=[this](int value){return MulDiv(value,GetDpiForWindow(hwnd),96);};
        int width=std::min<int>(scale(1140),r.right-r.left-34),height=std::min<int>(scale(823),r.bottom-r.top-26);
        app.MoveAndResize({(int)(r.right+r.left-width)/2,(int)(r.bottom+r.top-height)/2,width,height});
        if(auto p=app.Presenter().try_as<wui::Windowing::OverlappedPresenter>()){
            p.PreferredMinimumWidth(std::min(width,scale(920)));p.PreferredMinimumHeight(std::min(height,scale(552)));
        }
        app.Closing([this](auto&&,wui::Windowing::AppWindowClosingEventArgs const& e){
            if(!closing){e.Cancel(true);window.AppWindow().Hide();}
        });
        check_bool(SetWindowSubclass(hwnd,proc,1,(DWORD_PTR)this));
        logLine("create");
        root=resource(101).as<Grid>();window.Content(root);logLine("markup");
        setup();logLine("wired");
    }
    sync();
    auto app=window.AppWindow();
    if(auto p=app.Presenter().try_as<wui::Windowing::OverlappedPresenter>();p&&p.State()==wui::Windowing::OverlappedPresenterState::Minimized)p.Restore();
    app.Show();window.Activate();
    if(!dialog)scan(!scanned);
}
void quit(){
    if(closing)return;
    closing=true;
    if(hook){engine(LW_STOP);hook=false;}
    if(debounce)debounce.Stop();
    if(registered)tray(NIM_DELETE);
    if(trayWindow){RemoveWindowSubclass(trayWindow,proc,1);DestroyWindow(trayWindow);trayWindow=nullptr;}
    if(pager){pager->dispose();pager=nullptr;}
    if(colors.value)system.ColorValuesChanged(colors);
    if(hwnd)RemoveWindowSubclass(hwnd,proc,1);
    if(window)window.Close();
    Exit();
}
void OnLaunched(LaunchActivatedEventArgs const&){
    try{
        queue=wui::Dispatching::DispatcherQueue::GetForCurrentThread();
        Resources().MergedDictionaries().Append(XamlControlsResources{});
        cfg.read();setLanguage(cfg.ui);
        if(!qa){
            trayWindow=CreateWindowExW(0,L"Static",caption,WS_POPUP,0,0,0,0,nullptr,nullptr,GetModuleHandleW(nullptr),nullptr);
            check_bool(trayWindow!=nullptr);check_bool(SetWindowSubclass(trayWindow,proc,1,(DWORD_PTR)this));
            icon=(HICON)LoadImageW(GetModuleHandleW(nullptr),MAKEINTRESOURCEW(1),IMAGE_ICON,24,24,LR_SHARED);
            tray(NIM_ADD);
            if(!registered)throw hresult_error(E_FAIL,tr(L"Не удалось создать значок в трее."));
            engine(LW_START,to_wstring((uintptr_t)trayWindow));hook=true;
            if(cfg.readOnly)tray(NIM_MODIFY,tr(L"Не удалось прочитать LangWindow.ini. Сохранение отключено."));
            warnMissing();
        }
        if(!silent)open();
    }catch(...){fail(hwnd,to_message().c_str());quit();}
}
