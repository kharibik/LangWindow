// Виртуализация принадлежит ListView. Обновляются только реализованные контейнеры.
std::map<wstring,Media::ImageSource> icons;
std::set<wstring> loading;
vector<std::pair<wstring,wstring>> requests;
int activeIcons=0;
static vector<uint8_t> extract(wstring const& file){
    vector<uint8_t> bytes;
    HICON icon{};UINT id{};
    if(file.empty()||PrivateExtractIconsW(file.c_str(),0,32,32,&icon,&id,1,0)!=1||!icon)return bytes;
    ICONINFO info{};
    if(GetIconInfo(icon,&info)){
        auto dc=CreateCompatibleDC(nullptr);
        if(dc&&info.hbmColor){
            BITMAPINFO header{};
            header.bmiHeader={sizeof(BITMAPINFOHEADER),32,-32,1,32,BI_RGB};
            bytes.resize(4096);
            if(GetDIBits(dc,info.hbmColor,0,32,bytes.data(),&header,DIB_RGB_COLORS)!=32)bytes.clear();
        }
        if(dc)DeleteDC(dc);
        if(info.hbmColor)DeleteObject(info.hbmColor);
        if(info.hbmMask)DeleteObject(info.hbmMask);
    }
    DestroyIcon(icon);return bytes;
}
void loadIcons(){
    while(activeIcons<3&&!requests.empty()&&!closing){
        auto [key,file]=requests.back();requests.pop_back();
        activeIcons++;readIcon(key,file);
    }
}
fire_and_forget readIcon(wstring path,wstring file){
    auto strong=get_strong();apartment_context ui;
    Media::ImageSource image{nullptr};
    try{
        if(path!=file){
            try{
                auto png=Media::Imaging::BitmapImage{};png.DecodePixelWidth(32);
                auto sourceFile=co_await Windows::Storage::StorageFile::GetFileFromPathAsync(path);
                auto stream=co_await sourceFile.OpenReadAsync();
                co_await png.SetSourceAsync(stream);image=png;
            }catch(hresult_error const&){}
        }
        if(!image&&!file.empty()){
            co_await resume_background();
            vector<uint8_t> pixels;
            try{pixels=extract(file);}catch(...){}
            co_await ui;
            if(!pixels.empty()){
                Media::Imaging::WriteableBitmap bitmap(32,32);
                auto buf=bitmap.PixelBuffer();memcpy(buf.data(),pixels.data(),pixels.size());
                bitmap.Invalidate();image=bitmap;
            }
        }
    }catch(...){}
    if(closing)co_return;
    icons.insert_or_assign(path,image);loading.erase(path);activeIcons--;
    safe([&]{refreshRows(true);loadIcons();});
}
void setImage(Grid grid,Entry const& entry){
    auto image=::find<Image>(grid,L"Logo");
    auto fallback=::find<FontIcon>(grid,L"Fallback");
    auto key=entry.logo.empty()?entry.file:entry.logo;
    auto it=icons.find(key);
    Media::ImageSource src=it==icons.end()?Media::ImageSource{nullptr}:it->second;
    if(image.Source()!=src)image.Source(src);
    show(fallback,!src);
    if(!key.empty()&&it==icons.end()&&loading.insert(key).second){
        requests.emplace_back(key,entry.file);loadIcons();
    }
}
static wstring tag(FrameworkElement e){return unbox_value_or<hstring>(e.Tag(),L"").c_str();}
void bind(Grid grid,wstring const& key,bool imageOnly=false){
    if(!grid||!catalog.contains(key))return;
    auto const& item=catalog.at(key);
    if(imageOnly){setImage(grid,item);return;}
    auto box=::find<CheckBox>(grid,L"Check");auto menu=::find<Button>(grid,L"Rule");
    if(!grid.Tag()){
        watchPress(menu);
        box.Click([this](auto const& sender,auto&&){
            safe([&]{auto b=sender.template as<CheckBox>();toggle(tag(b),b.IsChecked().Value());});
        });
        menu.Click([this](auto const& sender,auto&&){
            safe([&]{auto b=sender.template as<Button>();ruleMenu(b,tag(b));});
        });
        grid.DoubleTapped([this](auto const& sender,input::DoubleTappedRoutedEventArgs const& e){
            safe([&]{
                auto row=sender.template as<Grid>();
                for(auto n=e.OriginalSource().try_as<DependencyObject>();n&&n!=row;n=Media::VisualTreeHelper::GetParent(n))
                    if(n.try_as<CheckBox>()||n.try_as<Button>())return;
                auto key=tag(row);toggle(key,!checked.contains(key));e.Handled(true);
            });
        });
    }
    auto value=box_value(hstring(key));grid.Tag(value);box.Tag(value);menu.Tag(value);
    box.IsChecked(checked.contains(key));
    Automation::AutomationProperties::SetName(box,item.display());
    Automation::AutomationProperties::SetName(menu,item.exe);
    auto title=::find<TextBlock>(grid,L"Title"),exe=::find<TextBlock>(grid,L"Exe");
    title.Text(item.display());exe.Text(item.exe);
    ToolTipService::SetToolTip(title,box_value(hstring(item.display())));ToolTipService::SetToolTip(exe,box_value(hstring(item.exe)));
    ::find<TextBlock>(grid,L"State").Text(item.state(cfg,key));
    ::find<Shapes::Ellipse>(grid,L"Dot").Fill(paint(item.open()?L"SuccessInk":item.running()?L"AccentFill":L"TertiaryInk"));
    auto lang=::find<TextBlock>(grid,L"Language");
    lang.Text(rule(cfg,key));lang.Foreground(paint(cfg.rules.contains(key)?L"AccentInk":L"SecondaryInk"));
    setImage(grid,item);
}
void refreshRows(bool imageOnly=false){
    if(!list||!list.ItemsPanelRoot())return;
    for(auto el:list.ItemsPanelRoot().Children()){
        if(auto item=el.try_as<ListViewItem>()){
            auto grid=item.ContentTemplateRoot().try_as<Grid>();
            if(grid)bind(grid,unbox_value_or<hstring>(item.Content(),L"").c_str(),imageOnly);
        }
    }
}
void onContainer(ListViewBase const&,ContainerContentChangingEventArgs const& e){
    if(e.InRecycleQueue())return;
    safe([&]{
        auto item=e.ItemContainer();
        if(auto grid=item.ContentTemplateRoot().try_as<Grid>()){
            bind(grid,unbox_value_or<hstring>(e.Item(),L"").c_str());
        }else if(!item.Tag()){
            item.Tag(box_value(true));
            item.Loaded([this](auto const& sender,auto&&){
                safe([&]{
                    auto row=sender.template as<ListViewItem>();
                    if(auto grid=row.ContentTemplateRoot().try_as<Grid>())bind(grid,unbox_value_or<hstring>(row.Content(),L"").c_str());
                });
            });
        }
    });
}
void counts(){
    size_t n=0;
    for(auto& k:visible)n+=checked.contains(k);
    auto all=get<CheckBox>(L"AllBox");
    if(n==0||n==visible.size())all.IsChecked(n!=0);else all.IsChecked(nullptr);
    all.IsEnabled(!visible.empty());get<Button>(L"AllButton").IsEnabled(!visible.empty());
    get<Button>(L"ClearButton").IsEnabled(!checked.empty());
    wstring text=checked.empty()?tr(L"Правил задано  ·  ")+to_wstring(cfg.rules.size()):tr(L"Выбрано  ·  ")+to_wstring(checked.size());
    if(n<checked.size())text+=tr(L"    Скрыто  ·  ")+to_wstring(checked.size()-n);
    get<TextBlock>(L"CheckedText").Text(text);
    show(get<Grid>(L"DefaultPane"),checked.empty());show(get<StackPanel>(L"ApplyBar"),!checked.empty());
}
void toggle(wstring const& key,bool value){
    if(!catalog.contains(key))return;
    if(value)checked.insert(key);else checked.erase(key);
    refreshRows();counts();
}
void chooseAll(bool value){
    for(auto& key:visible)if(value)checked.insert(key);else checked.erase(key);
    refreshRows();counts();
}
void present(vector<wstring> keys){
    if(visible!=keys||!source){
        resetPointer();
        std::set<wstring> keep(keys.begin(),keys.end());
        bool swap=!motion.enabled()||visible.empty()||std::abs((int)keys.size()-(int)visible.size())>64||
            std::none_of(visible.begin(),visible.end(),[&](auto& k){return keep.contains(k);});
        if(swap){
            vector<Inspect> values;values.reserve(keys.size());
            for(auto& key:keys)values.push_back(box_value(hstring(key)));
            source=single_threaded_observable_vector<Inspect>(std::move(values));
            list.ItemsSource(source);
            if(root.XamlRoot())motion.listFade(list);
        }else{
            for(size_t j=visible.size();j>0;--j)if(!keep.contains(visible[j-1])){
                source.RemoveAt((uint32_t)j-1);visible.erase(visible.begin()+j-1);
            }
            for(uint32_t i=0;i<keys.size();i++){
                if(i<visible.size()&&keys[i]==visible[i])continue;
                auto it=std::find(visible.begin()+i,visible.end(),keys[i]);
                if(it!=visible.end()){source.RemoveAt((uint32_t)(it-visible.begin()));visible.erase(it);}
                visible.insert(visible.begin()+i,keys[i]);source.InsertAt(i,box_value(hstring(keys[i])));
            }
        }
        visible=std::move(keys);
    }
    refreshRows();
}
void render(){
    if(!ready)return;
    wstring needle=lower(trim(search.Text().c_str()));int scope=filter.SelectedIndex();
    vector<wstring> keys;std::map<wstring,wstring> sort;
    for(auto& [key,r]:catalog){
        if(((page==1||scope==4)&&!cfg.rules.contains(key))||(scope==1&&!r.open())||(scope==2&&!r.running())||
            (scope==3&&!r.installed())||(scope==5&&!cfg.manual.contains(key)))continue;
        if(!needle.empty()&&key.find(needle)==wstring::npos&&lower(r.display()).find(needle)==wstring::npos)continue;
        keys.push_back(key);
        sort[key]=sortBy==L"Exe"?r.exe:sortBy==L"State"?r.state(cfg,key):sortBy==L"Language"?rule(cfg,key):r.display();
    }
    auto rank=[&](auto& k){return catalog.at(k).open()?0:cfg.rules.contains(k)?1:catalog.at(k).running()?2:3;};
    std::stable_sort(keys.begin(),keys.end(),[&](auto const& a,auto const& b){
        if(sortBy.empty()&&rank(a)!=rank(b))return rank(a)<rank(b);
        int delta=CompareStringEx(LOCALE_NAME_USER_DEFAULT,NORM_IGNORECASE,sort.at(a).c_str(),-1,sort.at(b).c_str(),-1,nullptr,nullptr,0);
        return descending?delta==CSTR_GREATER_THAN:delta==CSTR_LESS_THAN;
    });
    present(std::move(keys));
    get<TextBlock>(L"Count").Text(to_wstring(visible.size()));
    auto empty=get<TextBlock>(L"Empty");
    empty.Text(busy?tr(L"Ищем приложения…"):!needle.empty()?tr(L"Нет совпадений"):page==1?tr(L"У вас пока нет правил"):tr(L"В этой группе нет приложений"));
    show(empty,visible.empty());counts();
}
void populate(wstring const& rows){
    std::map<wstring,Entry> next;
    for(auto& line:split(rows,L'\n')){
        auto f=split(line);if(f.size()!=6)throw hresult_error(E_FAIL,tr(L"Ошибка ответа каталога."));
        next[lower(f[0])]={f[0],f[1],f[3],f[4],std::stoi(f[2])};
    }
    catalog=std::move(next);std::erase_if(checked,[this](auto& key){return !catalog.contains(key);});render();
}
