bool allowed(wstring const& code){
    if(code!=L"EN"&&code!=L"RU")return true;
    layouts=std::stoi(engine(LW_LAYOUTS));
    if(layouts&(code==L"RU"?2:1))return true;
    fail(hwnd,tr(L"Windows не нашла раскладку ")+code+tr(L". Добавьте клавиатуру в «Параметры» → «Время и язык» → «Язык и регион» (в Windows 10 — «Язык»). Проверьте её через Win + Пробел."));
    return false;
}
void saveRules(std::set<wstring> const& keys,wstring lang,bool clear){
    if(keys.empty()||!allowed(lang))return;
    wstring data=lang.empty()?L"RESET":lang;
    for(auto const& k:keys)data+=L"\n"+k;
    engine(LW_RULE,data);cfg.read();
    if(clear)checked.clear();
    render();
}
void ruleMenu(Button b,wstring const& key){
    MenuFlyout menu;
    for(wstring lang:{L"EN",L"RU",L"KEEP",L""}){
        if(lang.empty())menu.Items().Append(MenuFlyoutSeparator{});
        MenuFlyoutItem item;item.Text(lang.empty()?tr(L"Сбросить правило"):label(lang));
        if((cfg.rules.contains(key)?cfg.rules.at(key):L"")==lang)item.Icon(SymbolIcon(Symbol::Accept));
        item.Click([this,key,lang](auto&&,auto&&){safe([&]{saveRules({key},lang,false);});});
        menu.Items().Append(item);
    }
    menu.ShowAt(b);
}
ContentDialog question(wstring const& title,wstring const& body,wstring const& yes,wstring const& no){
    ContentDialog d;d.XamlRoot(root.XamlRoot());d.RequestedTheme(root.RequestedTheme());
    d.Title(box_value(hstring(title)));d.Content(box_value(hstring(body)));
    d.PrimaryButtonText(yes);d.CloseButtonText(no);d.DefaultButton(ContentDialogButton::Close);return d;
}
ContentDialog firstQuestion(){
    return question(tr(L"Хотите автонастройку?"),
        tr(L"Для мессенджеров и браузеров будет выбран русский язык, для редакторов кода, терминалов и игр — английский.\n\nВаши правила и язык по умолчанию сохранятся."),
        tr(L"Да"),tr(L"Нет"));
}
void finishQuestion(bool yes){
    engine(LW_FIRST,yes?L"yes":L"no");cfg.read();sync();render();warnMissing();
}
fire_and_forget requestFirst(){
    if(!cfg.first||dialog||busy||closing||!root.XamlRoot()||!IsWindowVisible(hwnd)||firstShown||cfg.readOnly)co_return;
    auto strong=get_strong();firstShown=true;Guard guard(dialog);
    try{
        auto d=firstQuestion();
        auto answer=co_await d.ShowAsync();
        if(!closing)finishQuestion(answer==ContentDialogResult::Primary);
    }catch(...){firstShown=false;if(!closing)fail(hwnd,to_message().c_str());}
}
fire_and_forget pick(bool importing){
    if(dialog||busy)co_return;
    auto strong=get_strong();Guard guard(dialog);
    try{
        vector<wchar_t> raw(65536);
        OPENFILENAMEW p{sizeof(p)};p.hwndOwner=hwnd;p.lpstrFile=raw.data();p.nMaxFile=(DWORD)raw.size();
        p.lpstrFilter=importing?(english?L"INI settings\0*.ini\0\0":L"Настройки INI\0*.ini\0\0"):
            (english?L"Applications\0*.exe\0\0":L"Приложения\0*.exe\0\0");
        p.Flags=OFN_FILEMUSTEXIST|OFN_NOCHANGEDIR|OFN_DONTADDTORECENT|OFN_EXPLORER|(importing?0:OFN_ALLOWMULTISELECT);
        if(!GetOpenFileNameW(&p)){
            if(CommDlgExtendedError())throw hresult_error(E_FAIL,tr(L"Не удалось выбрать файлы. Попробуйте выбрать меньше файлов."));
            co_return;
        }
        wstring first=raw.data();
        if(importing){
            auto count=engine(LW_INSPECT,first);
            auto d=question(tr(L"Импорт правил"),tr(L"Заменить текущие настройки? Найдено правил — ")+count+tr(L". Исходный файл останется без изменений."),tr(L"Импортировать"),tr(L"Отмена"));
            if(co_await d.ShowAsync()!=ContentDialogResult::Primary||closing)co_return;
            engine(LW_IMPORT,first);checked.clear();cfg.read();sync();warnMissing();
        }else{
            vector<fs::path> paths;
            for(auto next=raw.data()+first.size()+1;*next;next+=wcslen(next)+1)paths.push_back(fs::path(first)/next);
            if(paths.empty())paths.push_back(first);
            wstring files;for(auto& path:paths)files+=path.wstring()+L"\n";
            engine(LW_ADD,files);cfg.read();
            checked.clear();for(auto& path:paths)checked.insert(lower(path.filename().wstring()));
            navigate(0);filter.SelectedIndex(5);
        }
        if(importing)navigate(1);
        scan(importing);
    }catch(...){fail(hwnd,to_message().c_str());}
}
void loadingState(bool value){
    busy=value;
    for(auto name:{L"RefreshButton",L"Import",L"AddExe"})get<Button>(name).IsEnabled(!value);
    auto bar=get<ProgressBar>(L"Progress");bar.IsIndeterminate(value);show(bar,value);
}
fire_and_forget scan(bool full){
    if(busy||closing)co_return;
    auto strong=get_strong();apartment_context ui;
    try{
        loadingState(true);render();
        bool initial=catalog.empty();
        for(uint32_t op=full?LW_BEGIN:LW_LIVE;op<=uint32_t(full?LW_FINISH:LW_LIVE);++op){
            wstring text,message;
            co_await resume_background();
            try{text=engine(op);}catch(...){message=to_message().c_str();}
            co_await ui;
            if(closing)co_return;
            if(!message.empty())throw hresult_error(E_FAIL,hstring(message));
            if(op!=LW_BEGIN||initial)populate(text);
        }
        scanned=true;loadingState(false);render();
        if(qa)verifyUi();else requestFirst();
    }catch(...){
        if(!closing){
            auto e=to_message();loadingState(false);fail(hwnd,tr(L"Ошибка при обновлении списка. ")+wstring(e));
            if(qa)quit();
        }
    }
}
