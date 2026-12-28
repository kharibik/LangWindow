// Проверки проходят без подписки на чужие окна и без основного INI.
wf::IAsyncAction settle(){
    apartment_context ui;
    co_await resume_after(520ms);co_await ui;root.UpdateLayout();
}
wf::IAsyncAction capture(FrameworkElement element,std::string name){
    co_await settle();
    Media::Imaging::RenderTargetBitmap bitmap;
    co_await bitmap.RenderAsync(element);
    auto pixels=co_await bitmap.GetPixelsAsync();
    auto size=std::to_string(bitmap.PixelWidth())+"x"+std::to_string(bitmap.PixelHeight());
    std::ofstream(name+"-"+size+".raw",std::ios::binary).write((char const*)pixels.data(),pixels.Length());
    logLine(name+" "+size);
}
void expect(bool pass,char const* text){
    if(!pass)throw hresult_error(E_FAIL,to_hstring(text));
}
fire_and_forget verifyUi(){
    auto strong=get_strong();
    try{
        expect(!hook&&!registered&&cfg.first,"isolated settings");
        auto language=get<ComboBox>(L"LanguagePicker");
        language.SelectedIndex(1);
        expect(!english&&window.Title()==L"Язык окон","Russian display language");
        logLine("apps "+std::to_string(catalog.size())+" rules "+std::to_string(cfg.rules.size()));
        co_await capture(root,"apps");
        expect(!visible.empty(),"app list");
        auto container=list.ContainerFromIndex(0).as<ListViewItem>();
        auto row=container.ContentTemplateRoot().as<Grid>();
        expect(!::find<TextBlock>(row,L"Title").Text().empty(),"row binding");
        auto original=visible.front();
        list.ScrollIntoView(source.GetAt(source.Size()-1));
        co_await settle();
        auto last=list.ContainerFromIndex((int)visible.size()-1).as<ListViewItem>();
        expect(tag(last.ContentTemplateRoot().as<Grid>())==visible.back(),"virtualization");
        list.ScrollIntoView(source.GetAt(0));
        co_await settle();
        for(int scope=0;scope<=5;scope++){
            filter.SelectedIndex(scope);
            for(auto& k:visible){
                auto& item=catalog.at(k);
                expect(scope==0||(scope==1&&item.open())||(scope==2&&item.running())||
                    (scope==3&&item.installed())||(scope==4&&cfg.rules.contains(k))||
                    (scope==5&&cfg.manual.contains(k)),"scope");
            }
        }
        filter.SelectedIndex(0);
        search.Text(catalog.at(original).exe);co_await settle();
        expect(std::find(visible.begin(),visible.end(),original)!=visible.end(),"exe search");
        chooseAll(true);expect(checked.size()==visible.size(),"check all");chooseAll(false);
        search.Text(L"");co_await settle();
        expect(visible.size()==catalog.size(),"clear filter");
        auto d=firstQuestion();auto result=d.ShowAsync();co_await settle();
        co_await capture(d,"question");d.Hide();co_await result;
        auto before=cfg.rules;
        finishQuestion(true);
        for(auto& [key,v]:before)expect(cfg.rules.at(key)==v,"overwritten rule");
        expect(!cfg.first,"first run persisted");
        logLine("auto +"+std::to_string(cfg.rules.size()-before.size()));
        auto first=visible.front();toggle(first,true);
        search.Text(L"lw-impossible-42-x-qa");render();
        expect(visible.empty()&&checked.contains(first),"selection");
        search.Text(L"");render();co_await capture(root,"selected");
        saveRules(checked,L"KEEP",true);
        expect(cfg.rules.at(first)==L"KEEP"&&checked.empty(),"batch");
        auto body=get<Grid>(L"PageBody");
        auto x=[&]{return body.TransformToVisual(root).TransformPoint({0,0}).X;};
        // Запрашиваем visual заранее. На первом кадре WinUI ещё применяет Margin.
        auto visual=Preview::GetElementVisual(body);
        co_await settle();
        auto baseline=x();auto baseVisual=visual.Offset().x;
        logLine("PageBody baseline "+std::to_string(baseline)+" visual "+std::to_string(baseVisual));
        auto inspectPosition=[&]{
            auto dx=x()-baseline;auto visualDx=visual.Offset().x-baseVisual;
            logLine("PageBody X delta "+std::to_string(dx)+" visual "+std::to_string(visualDx));
            expect(std::abs(dx)<.1f&&std::abs(visualDx)<.1f,"page shifted");
        };
        navigate(1);root.UpdateLayout();inspectPosition();
        apartment_context ui;
        co_await resume_after(50ms);co_await ui;inspectPosition();
        co_await capture(root,"rules");inspectPosition();
        expect(visible.size()==cfg.rules.size(),"rules");
        saveRules({first},L"",false);expect(!cfg.rules.contains(first),"reset");
        navigate(2);root.UpdateLayout();inspectPosition();
        co_await resume_after(62ms);co_await ui;inspectPosition();
        togglePause();expect(paused,"pause");togglePause();expect(!paused,"resume");
        get<ComboBox>(L"ThemePicker").SelectedIndex(1);
        get<ComboBox>(L"MotionPicker").SelectedIndex(2);
        co_await capture(root,"settings");
        auto priorRules=cfg.rules;auto priorLayout=cfg.general;
        language.SelectedIndex(2);
        expect(english&&window.Title()==L"LangWindow"&&cfg.ui==L"EN","English display language");
        expect(get<TextBlock>(L"Heading").Text()==L"Settings"&&get<TextBlock>(L"LanguageLabel").Text()==L"Display language","English settings");
        expect(cfg.rules==priorRules&&cfg.general==priorLayout,"display language changed input rules");
        co_await capture(root,"EnglishSettings");
        auto englishPrompt=firstQuestion();
        expect(englishPrompt.PrimaryButtonText()==L"Yes"&&englishPrompt.CloseButtonText()==L"No","English dialog");
        auto op=englishPrompt.ShowAsync();co_await settle();
        co_await capture(englishPrompt,"EnglishQuestion");englishPrompt.Hide();co_await op;
        expect(!motion.enabled(),"motion off");
        get<ComboBox>(L"ThemePicker").SelectedIndex(2);navigate(0);
        co_await capture(root,"dark");
        expect(get<TextBlock>(L"Heading").Text()==L"Apps"&&search.PlaceholderText()==L"Search by name or EXE","English apps");
        expect(get<Image>(L"Brand").Source().as<Media::Imaging::BitmapImage>().PixelWidth()>0,"brand image");
        language.SelectedIndex(1);
        expect(!english&&get<TextBlock>(L"Heading").Text()==L"Приложения","back to Russian");
        inspectPosition();
        window.AppWindow().Hide();expect(!IsWindowVisible(hwnd),"hide");
        window.AppWindow().Show();co_await settle();expect(IsWindowVisible(hwnd),"restore");
        logLine("filters, search, scroll, selection, reset, pause, hide/restore OK");
        logLine("PASS");
    }catch(...){fail(hwnd,to_message().c_str());}
    quit();
}
