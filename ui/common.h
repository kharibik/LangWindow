#pragma once
#include "lang.h"
#include "strings.h"
using std::to_wstring;
using namespace std::chrono_literals;
namespace comp=wui::Composition;
namespace anim=ux::Media::Animation;
namespace input=ux::Input;
namespace views=winrt::Windows::UI::ViewManagement;
namespace numerics=wf::Numerics;
using Inspect=wf::IInspectable;
using wintime=std::chrono::milliseconds;
struct __declspec(uuid("EECDBF0E-BAE9-4CB6-A68E-9598E1CB57BB")) NativeWindow: ::IUnknown{
    virtual HRESULT __stdcall get_WindowHandle(HWND*)=0;
};
fs::path home,ini,oldIni;
bool qa=false,silent=false;
int resultCode=0;
void logLine(std::string const& msg){if(qa)std::ofstream("ui.log",std::ios::app)<<msg<<std::endl;}
void fail(HWND h,wstring text){
    if(qa){logLine("ERROR "+to_string(text));resultCode=2;}
    else MessageBoxW(h,text.c_str(),tr(L"Язык окон"),MB_ICONWARNING|MB_OK);
}
wstring engine(uint32_t op,wstring const& input={}){
    std::unique_ptr<char,decltype(&lw_free)> answer(lw_call(op,to_string(input).c_str()),lw_free);
    if(!answer)throw hresult_error(E_FAIL,tr(L"Нет ответа от движка."));
    auto val=to_hstring(answer.get()+1);
    if(answer.get()[0]!='+')throw hresult_error(E_FAIL,hstring(localError(val.c_str())));
    return val.c_str();
}
vector<wstring> split(wstring const& s,wchar_t sep=L'\t'){
    vector<wstring> result;
    for(size_t begin=0;begin<s.size();){
        auto end=s.find(sep,begin);
        result.emplace_back(s.substr(begin,end-begin));
        if(end==wstring::npos)break;
        begin=end+1;
    }
    return result;
}
wstring lower(wstring s){CharLowerBuffW(s.data(),(DWORD)s.size());return s;}
wstring trim(wstring s){
    size_t i=s.find_first_not_of(L"\t\r\n ");
    return i==wstring::npos?L"":s.substr(i,s.find_last_not_of(L"\t\r\n ")-i+1);
}
Inspect resource(int id){
    auto mod=GetModuleHandleW(nullptr);auto r=FindResourceW(mod,MAKEINTRESOURCEW(id),RT_RCDATA);
    check_bool(r!=nullptr);auto buf=(char const*)LockResource(LoadResource(mod,r));
    return Markup::XamlReader::Load(to_hstring(std::string_view(buf,SizeofResource(mod,r))));
}
template<class T>T find(FrameworkElement const& parent,hstring const& name){
    auto e=parent.FindName(name);
    if(!e)throw hresult_error(E_FAIL,hstring(tr(L"Не найден элемент ")+wstring(name)));
    return e.as<T>();
}
void show(UIElement e,bool visible){e.Visibility(visible?Visibility::Visible:Visibility::Collapsed);}
struct Guard{bool& flag;bool old;Guard(bool& b):flag(b),old(b){flag=true;}~Guard(){flag=old;}};
constexpr wchar_t const* languages[]={L"KEEP",L"EN",L"RU"};
constexpr wchar_t const* themes[]={L"SYSTEM",L"LIGHT",L"DARK"};
constexpr wchar_t const* motions[]={L"MAX",L"NORMAL",L"OFF"};
int indexOf(wstring const& code,wchar_t const*const* list){return code==list[1]?1:code==list[2]?2:0;}
wstring label(wstring const& code){return code==L"RU"?tr(L"RU  ·  Русский"):code==L"EN"?tr(L"EN  ·  Английский"):tr(L"Не менять");}
struct Config{
    wstring general,theme,motion,ui;
    bool first{},readOnly{};
    std::map<wstring,wstring> rules;
    std::set<wstring> manual;
    void read(){
        auto rows=split(engine(LW_STATE),L'\n');
        auto meta=split(rows.at(0));general=meta.at(0);theme=meta.at(1);motion=meta.at(2);
        first=meta.at(3)==L"1";readOnly=meta.at(4)==L"1";ui=meta.at(5);
        rules.clear();manual.clear();
        for(size_t i=1;i<rows.size();i++){
            auto pair=split(rows[i]);
            if(pair.at(1)==L"Manual")manual.insert(pair[0]);else rules[pair[0]]=pair[1];
        }
    }
};
struct Entry{
    wstring exe,title,file,logo;int flags;
    wstring display()const{return tr(title.c_str());}
    bool open()const{return flags&1;}
    bool running()const{return flags&2;}
    bool installed()const{return flags&4;}
    wstring state(Config const& c,wstring const& key) const{
        return open()?tr(L"Открыто"):running()?tr(L"В фоне"):(flags&8)?L"Microsoft Store":c.manual.contains(key)?tr(L"Вручную"):installed()?tr(L"Установлено"):tr(L"Правило");
    }
};
wstring rule(Config const& c,wstring const& key){
    if(auto it=c.rules.find(key);it!=c.rules.end())return label(it->second);
    return c.general==L"KEEP"?tr(L"По умолчанию"):tr(L"Общий · ")+c.general;
}
wstring startupCmd(){
    wchar_t file[32768]{};check_bool(GetModuleFileNameW(nullptr,file,32768)!=0);
    return L"\""+wstring(file)+L"\" --tray";
}
constexpr wchar_t runKey[]=LR"(Software\Microsoft\Windows\CurrentVersion\Run)";
constexpr wchar_t runName[]=L"LangWindow_KeyboardLayout";
bool autoStart(){
    wchar_t current[4096]{};DWORD len=sizeof(current);
    return RegGetValueW(HKEY_CURRENT_USER,runKey,runName,RRF_RT_REG_SZ,nullptr,current,&len)==0&&lower(current)==lower(startupCmd());
}
void setStartup(bool on){
    if(qa||on==autoStart())return;
    if(on){
        if(startupCmd().size()>260)throw hresult_error(E_FAIL,tr(L"Установите программу в каталог с более коротким путём."));
        for(auto hive:{HKEY_CURRENT_USER,HKEY_LOCAL_MACHINE})for(auto mode:{KEY_WOW64_32KEY,KEY_WOW64_64KEY}){
            HKEY k{};if(RegOpenKeyExW(hive,runKey,0,KEY_READ|mode,&k)!=0)continue;
            bool exists=false;
            for(DWORD i=0;;i++){
                wchar_t name[16384]{},value[16384]{};DWORD n=16384,len=sizeof(value)-2,type=0;
                auto code=RegEnumValueW(k,i,name,&n,nullptr,&type,(BYTE*)value,&len);
                if(code==ERROR_NO_MORE_ITEMS)break;
                if(code)continue;
                auto s=lower(value);
                if(lower(name)==lower(runName)||s.find(L"\\langwindow.exe")!=wstring::npos||
                    s.find(L"\\langwindow.native.exe")!=wstring::npos||s.find(L"\\langwindow.ahk")!=wstring::npos){exists=true;break;}
            }
            RegCloseKey(k);
            if(exists)throw hresult_error(E_FAIL,tr(L"Сначала отключите прежний автозапуск «Языка окон». Вторая запись не создана."));
        }
        for(auto folder:{CSIDL_STARTUP,CSIDL_COMMON_STARTUP}){
            wchar_t path[MAX_PATH]{};
            if(FAILED(SHGetFolderPathW(nullptr,folder,nullptr,0,path))||GetDriveTypeW(fs::path(path).root_path().c_str())!=DRIVE_FIXED)continue;
            std::error_code ec;
            for(auto& f:fs::directory_iterator(path,ec)){
                auto name=lower(f.path().filename().wstring());
                if(name.find(L"langwindow")!=wstring::npos||name.find(L"язык окон")!=wstring::npos)
                    throw hresult_error(E_FAIL,tr(L"В папке автозагрузки уже есть ярлык «Языка окон»."));
            }
        }
        auto cmd=startupCmd();
        check_win32(RegSetKeyValueW(HKEY_CURRENT_USER,runKey,runName,REG_SZ,cmd.c_str(),(DWORD)(cmd.size()+1)*2));
    }else if(autoStart())check_win32(RegDeleteKeyValueW(HKEY_CURRENT_USER,runKey,runName));
}
