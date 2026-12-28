#include "pch.h"
#include "common.h"
#include "motion.h"

struct Program : ApplicationT<Program,Markup::IXamlMetadataProvider>{
    XamlTypeInfo::XamlControlsXamlMetaDataProvider provider;
    Markup::IXamlType GetXamlType(winrt::Windows::UI::Xaml::Interop::TypeName const& n){return provider.GetXamlType(n);}
    Markup::IXamlType GetXamlType(hstring const& n){return provider.GetXamlType(n);}
    com_array<Markup::XmlnsDefinition> GetXmlnsDefinitions(){return provider.GetXmlnsDefinitions();}

    Config cfg;
    Window window{nullptr};HWND hwnd{},trayWindow{};
    Grid root{nullptr};ListView list{nullptr};TextBox search{nullptr};ComboBox filter{nullptr};
    wui::Dispatching::DispatcherQueue queue{nullptr};
    wui::Dispatching::DispatcherQueueTimer debounce{nullptr};
    wf::Collections::IObservableVector<Inspect> source{nullptr};
    std::map<wstring,Entry> catalog;
    std::set<wstring> checked,reported;
    vector<wstring> visible;
    int page=0,layouts=0;
    wstring sortBy;
    bool descending=false,busy=false,ready=false,syncing=false,closing=false,paused=false;
    bool dialog=false,hook=false,registered=false,scanned=false,firstShown=false;
    Motion motion{};
    com_ptr<Pager> pager;
    FrameworkElement hot{nullptr},pressed{nullptr};
    anim::ConnectedAnimation connection{nullptr};
    views::UISettings system;
    event_token colors{};
    HICON icon{};
    UINT taskbar=RegisterWindowMessageW(L"TaskbarCreated");
    template<class T>T get(hstring name){return ::find<T>(root,name);}
    template<class F>void safe(F fn){
        if(closing)return;
        try{fn();}
        catch(...){
            auto message=to_message();
            fail(hwnd,message.c_str());
            if(root&&ready)try{cfg.read();sync();}catch(...){}
        }
    }
    template<class F>void click(hstring key,F fn){
        auto b=get<Primitives::ButtonBase>(key);
        if(auto button=b.try_as<Button>())watchPress(button);
        b.Click([this,fn](auto&&,auto&&){safe(fn);});
    }
    Media::Brush paint(hstring name){return get<Border>(name).Background();}
    void sync(){
        Guard guard(syncing);
        paused=engine(LW_PAUSE)==L"1";
        for(auto name:{L"General",L"GeneralSettings"})get<ComboBox>(name).SelectedIndex(indexOf(cfg.general,languages));
        get<ComboBox>(L"ThemePicker").SelectedIndex(indexOf(cfg.theme,themes));
        get<ComboBox>(L"LanguagePicker").SelectedIndex(indexOf(cfg.ui,uiLanguages));
        get<TextBlock>(L"StateText").Text(paused?tr(L"На паузе"):tr(L"Активно"));
        get<Shapes::Ellipse>(L"StateDot").Fill(paint(paused?L"CautionInk":L"SuccessInk"));
        get<FontIcon>(L"PauseIcon").Glyph(paused?L"\uE768":L"\uE769");
        get<TextBlock>(L"PauseLabel").Text(paused?tr(L"Продолжить"):tr(L"Пауза"));
        get<ToggleSwitch>(L"AutoStart").IsOn(autoStart());
    }
    void togglePause(){
        paused=engine(LW_PAUSE,paused?L"0":L"1")==L"1";
        if(registered)tray(NIM_MODIFY);
        if(root)sync();
    }
    void toggleStartup(){setStartup(!autoStart());if(root)sync();}
    void setup(){
        list=get<ListView>(L"Programs");search=get<TextBox>(L"Search");filter=get<ComboBox>(L"Filter");
        list.ItemTemplate(resource(102).as<DataTemplate>());
        list.ContainerContentChanging({this,&Program::onContainer});
        auto bitmap=Media::Imaging::BitmapImage{};
        bitmap.DecodePixelWidth(128);
        bitmap.UriSource(wf::Uri(L"file:///"+(home/L"Assets"/L"LangWindow.png").generic_wstring()));
        get<Image>(L"Brand").Source(bitmap);
        get<ComboBox>(L"LanguagePicker").SelectionChanged([this](auto&&,auto&&){
            if(ready&&!syncing)safe([this]{
                int i=get<ComboBox>(L"LanguagePicker").SelectedIndex();
                if(i>=0&&i<3&&cfg.ui!=uiLanguages[i]){
                    engine(LW_UI_LANGUAGE,uiLanguages[i]);cfg.read();localize();
                }
            });
        });
        for(auto name:{L"General",L"GeneralSettings"}){
            auto box=get<ComboBox>(name);
            box.SelectionChanged([this](auto const& sender,auto&&){
                int i=sender.template as<ComboBox>().SelectedIndex();
                if(!ready||syncing||i<0)return;
                safe([&]{wstring lang=languages[i];if(lang!=cfg.general&&allowed(lang)){
                    engine(LW_DEFAULT,lang);cfg.read();render();
                }sync();});
            });
        }
        auto theme=get<ComboBox>(L"ThemePicker"),movement=get<ComboBox>(L"MotionPicker");
        theme.SelectionChanged([this](auto&&,auto&&){
            if(ready&&!syncing)safe([this]{
                int i=get<ComboBox>(L"ThemePicker").SelectedIndex();
                if(i>=0){engine(LW_THEME,themes[i]);cfg.read();applyTheme();}
            });
        });
        movement.SelectionChanged([this](auto&&,auto&&){
            if(ready&&!syncing)safe([this]{
                int i=get<ComboBox>(L"MotionPicker").SelectedIndex();
                if(i>=0){engine(LW_MOTION,motions[i]);cfg.read();applyMotion();}
            });
        });
        get<TextBlock>(L"IniPath").Text(ini.wstring());
        get<ToggleSwitch>(L"AutoStart").Toggled([this](auto&&,auto&&){
            if(ready&&!syncing)safe([this]{toggleStartup();});
        });
        click(L"TogglePause",[this]{togglePause();});
        click(L"HideWindow",[this]{window.AppWindow().Hide();});
        click(L"AddExe",[this]{pick(false);});
        click(L"Import",[this]{pick(true);});
        click(L"RefreshButton",[this]{scan(true);});
        for(int i=0;i<3;i++)click(nav(i),[this,i]{navigate(i);});
        for(auto key:{L"Title",L"Exe",L"State",L"Language"})click(hstring(wstring(L"Sort")+key),[this,key]{
            descending=sortBy==key&&!descending;sortBy=key;render();
        });
        click(L"AllButton",[this]{chooseAll(true);});click(L"AllBox",[this]{
            chooseAll(std::any_of(visible.begin(),visible.end(),[&](auto& k){return !checked.contains(k);}));
        });
        click(L"ClearButton",[this]{checked.clear();refreshRows();counts();});
        for(auto lang:{L"EN",L"RU",L"KEEP",L""})click(hstring(wstring(L"Apply")+lang),[this,lang]{saveRules(checked,lang,true);});
        debounce=queue.CreateTimer();debounce.IsRepeating(false);debounce.Interval(90ms);
        debounce.Tick([this](auto&&,auto&&){safe([this]{render();});});
        search.TextChanged([this](auto&&,auto&&){if(ready&&!syncing){debounce.Stop();debounce.Start();}});
        filter.SelectionChanged([this](auto&&,auto&&){if(ready&&!syncing)safe([this]{render();});});
        root.PreviewKeyDown([this](auto&&,input::KeyRoutedEventArgs const& args){
            if(args.Key()==Windows::System::VirtualKey::Escape&&!dialog&&!filter.IsDropDownOpen()&&
              !get<ComboBox>(L"General").IsDropDownOpen()&&!get<ComboBox>(L"GeneralSettings").IsDropDownOpen()){
                args.Handled(true);window.AppWindow().Hide();
            }
        });
        initAppearance();
        localize();applyTheme();navigate(0);ready=true;
    }
#include "localize.h"
#include "appearance.h"
#include "table.h"
#include "commands.h"
#include "shell.h"
#include "../tests/ui.h"
};

int WINAPI wWinMain(HINSTANCE,HINSTANCE,PWSTR raw,int){
    auto args=wstring(raw);
    qa=args==L"--self-test";
    silent=args==L"--tray";
    HANDLE mutex=nullptr;
    try{
        wchar_t file[32768]{};GetModuleFileNameW(nullptr,file,32768);home=fs::path(file).parent_path();
        if(args==L"--remove-own-startup"){setStartup(false);return 0;}
        if(lw_abi()!=1)throw hresult_error(E_FAIL,tr(L"Несовместимая версия lang_engine.dll."));
        if(qa){
            auto cwd=fs::current_path();
            if(!cwd.filename().wstring().starts_with(L"qa-")||!fs::exists(cwd/L"original.ini")||fs::exists(cwd/L"copy.ini"))return 5;
            ini=cwd/L"copy.ini";oldIni=cwd/L"original.ini";
        }else{
            mutex=CreateMutexW(nullptr,FALSE,LR"(Local\LangWindow_KeyboardLayout_2)");
            if(!mutex)throw_last_error();
            if(GetLastError()==ERROR_ALREADY_EXISTS){
                if(!silent){
                    auto other=FindWindowW(L"Static",L"LangWindow.Native.Tray.2");
                    if(other)PostMessageW(other,WM_APP+2,0,0);
                    else fail(nullptr,tr(L"Сначала завершите другую версию «Языка окон» через меню трея."));
                }
                CloseHandle(mutex);return 3;
            }
            if(engine(LW_LEGACY)==L"1"){
                if(!silent)fail(nullptr,tr(L"Закройте версию AutoHotkey в трее."));
                CloseHandle(mutex);return 3;
            }
            ini=home/L"LangWindow.ini";
            wchar_t folder[MAX_PATH]{};check_hresult(SHGetFolderPathW(nullptr,CSIDL_LOCAL_APPDATA,nullptr,0,folder));
            oldIni=fs::path(folder)/L"Programs"/L"LangWindow"/L"LangWindow.ini";
        }
        engine(LW_INIT,ini.wstring()+L"\n"+oldIni.wstring());
        init_apartment(apartment_type::single_threaded);
        Application::Start([](auto&&){make<Program>();});
    }catch(...){fail(nullptr,to_message().c_str());resultCode=1;}
    if(mutex)CloseHandle(mutex);
    return resultCode;
}
