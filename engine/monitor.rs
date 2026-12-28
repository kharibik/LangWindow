use crate::{state, Result, Settings};
use std::cell::Cell;
use std::ptr::null_mut;
use std::sync::{
    atomic::{AtomicBool, Ordering},
    Mutex,
};
use std::thread::{self, JoinHandle};
use windows_sys::Win32::{
    Foundation::*,
    System::{Console::*, Threading::*},
    UI::{Accessibility::*, Input::KeyboardAndMouse::*, WindowsAndMessaging::*},
};

pub static PAUSED: AtomicBool = AtomicBool::new(false);
static CONSOLE: Mutex<()> = Mutex::new(());
static WORKER: Mutex<Option<(u32, JoinHandle<()>)>> = Mutex::new(None);
const WARN: u32 = WM_APP + 43;
pub fn process_path(pid: u32) -> String {
    unsafe {
        let handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, 0, pid);
        if handle.is_null() {
            return String::new();
        }
        let mut path = [0u16; 4096];
        let mut len = path.len() as u32;
        let ok = QueryFullProcessImageNameW(handle, 0, path.as_mut_ptr(), &mut len);
        CloseHandle(handle);
        if ok == 0 {
            String::new()
        } else {
            String::from_utf16_lossy(&path[..len as usize])
        }
    }
}
fn name(pid: u32) -> String {
    process_path(pid)
        .rsplit('\\')
        .next()
        .unwrap_or("")
        .to_lowercase()
}
unsafe fn class(w: HWND) -> String {
    let mut buf = [0u16; 256];
    let n = GetClassNameW(w, buf.as_mut_ptr(), 256);
    String::from_utf16_lossy(&buf[..n as usize]).to_lowercase()
}
unsafe fn pid(w: HWND) -> u32 {
    let mut p = 0;
    GetWindowThreadProcessId(w, &mut p);
    p
}
pub unsafe fn legacy() -> bool {
    let mut w = null_mut();
    let cname = crate::wide("AutoHotkey");
    loop {
        w = FindWindowExW(null_mut(), w, cname.as_ptr(), std::ptr::null());
        if w.is_null() {
            return false;
        }
        let mut text = [0; 2048];
        let n = GetWindowTextW(w, text.as_mut_ptr(), 2048);
        let t = String::from_utf16_lossy(&text[..n as usize]).to_lowercase();
        if t.contains("\\langwindow.ahk - autohotkey")
            || t.ends_with("\\langwindow.exe")
            || name(pid(w)) == "langwindow.exe"
        {
            return true;
        }
    }
}
unsafe fn console(w: HWND, p: u32) -> Option<String> {
    let _guard = CONSOLE.lock().ok()?;
    if !GetConsoleWindow().is_null() || AttachConsole(p) == 0 {
        return None;
    }
    struct Guard;
    impl Drop for Guard {
        fn drop(&mut self) {
            unsafe {
                FreeConsole();
            }
        }
    }
    let _detach = Guard;
    if GetConsoleWindow() != w {
        return None;
    }
    let mut ids = [0; 256];
    let len = GetConsoleProcessList(ids.as_mut_ptr(), 256);
    let mut first = None;
    for id in ids.get(..len as usize)? {
        if *id == p || *id == GetCurrentProcessId() {
            continue;
        }
        let n = name(*id);
        if n.is_empty() {
            continue;
        }
        if matches!(n.as_str(), "cmd.exe" | "powershell.exe" | "pwsh.exe") {
            return Some(n);
        }
        if first.is_none() {
            first = Some(n)
        }
    }
    first
}
pub struct Target {
    pub exe: String,
    host: String,
    w: HWND,
    pid: u32,
}
unsafe extern "system" fn child(w: HWND, param: LPARAM) -> i32 {
    let t = &mut *(param as *mut Target);
    let p = pid(w);
    if p != t.pid && class(w) == "windows.ui.core.corewindow" {
        let exe = name(p);
        if !exe.is_empty() {
            t.w = w;
            t.pid = p;
            t.exe = exe;
            return 0;
        }
    }
    1
}
pub unsafe fn resolve(w: HWND) -> Target {
    let mut t = Target {
        exe: String::new(),
        host: String::new(),
        w,
        pid: pid(w),
    };
    if t.pid == GetCurrentProcessId() {
        t.exe = "@settings".into();
        return t;
    }
    let c = class(w);
    if matches!(
        c.as_str(),
        "shell_traywnd"
            | "shell_secondarytraywnd"
            | "tasklistthumbnailwnd"
            | "multitaskingviewframe"
            | "xamlexplorerhostislandwindow"
            | "#32768"
            | "progman"
            | "workerw"
            | "tooltips_class32"
    ) {
        return t;
    }
    t.exe = name(t.pid);
    if t.exe.is_empty() {
        t.pid = 0;
        return t;
    }
    if t.exe == "applicationframehost.exe" {
        t.host = t.exe.clone();
        EnumChildWindows(w, Some(child), &mut t as *mut Target as isize);
    } else if c == "consolewindowclass" {
        t.host = "conhost.exe".into();
        if matches!(t.exe.as_str(), "conhost.exe" | "openconsole.exe") {
            t.host = t.exe.clone();
            if let Some(client) = console(w, t.pid) {
                t.exe = client
            }
        }
    }
    if matches!(
        t.exe.as_str(),
        "textinputhost.exe"
            | "inputapp.exe"
            | "shellexperiencehost.exe"
            | "shellhost.exe"
            | "lockapp.exe"
            | "systemsettingsbroker.exe"
    ) {
        t.exe.clear()
    }
    t
}
pub fn layout(lang: &str) -> Option<HKL> {
    let (id, preferred) = match lang {
        "EN" => (9, 0x04090409),
        "RU" => (25, 0x04190419),
        _ => return None,
    };
    unsafe {
        let n = GetKeyboardLayoutList(0, null_mut());
        if n <= 0 {
            return None;
        }
        let mut all = vec![null_mut(); n as usize];
        let count = GetKeyboardLayoutList(n, all.as_mut_ptr());
        all.into_iter()
            .take(count.max(0) as usize)
            .filter(|x| *x as usize & 1023 == id)
            .max_by_key(|x| *x as usize as u32 == preferred)
    }
}
#[derive(Default)]
pub struct Activation(String);
impl Activation {
    pub fn enter(&mut self, s: &Settings, exe: &str, host: &str, paused: bool) -> Option<String> {
        let exe = exe.to_lowercase();
        if exe.is_empty() || self.0 == exe {
            return None;
        }
        self.0 = exe;
        if paused || self.0 == "@settings" {
            return None;
        }
        match s.resolve(&self.0, host) {
            "KEEP" => None,
            v => Some(v.to_owned()),
        }
    }
}
unsafe fn request(t: &Target, foreground: HWND, hkl: HKL) -> bool {
    let mut p = 0;
    let thread = GetWindowThreadProcessId(t.w, &mut p);
    if thread == 0 || t.pid != p {
        return false;
    }
    let mut info = GUITHREADINFO {
        cbSize: std::mem::size_of::<GUITHREADINFO>() as u32,
        ..Default::default()
    };
    let focus = if GetGUIThreadInfo(thread, &mut info) != 0
        && !info.hwndFocus.is_null()
        && IsChild(t.w, info.hwndFocus) != 0
    {
        info.hwndFocus
    } else {
        t.w
    };
    let thread = GetWindowThreadProcessId(focus, null_mut());
    if thread == 0 || (GetKeyboardLayout(thread) as usize ^ hkl as usize) & 1023 == 0 {
        return false;
    }
    if GetForegroundWindow() != foreground {
        return false;
    }
    PostMessageW(focus, WM_INPUTLANGCHANGEREQUEST, 0, hkl as isize) != 0
}

// Поток спит в GetMessage. Единственный таймер живёт только во время стабилизации фокуса.
const FOCUS: u32 = WM_APP + 51;
const OLD: u32 = WM_APP + 52;
thread_local! {static NOTIFY:Cell<u32>=const{Cell::new(0)};}
unsafe extern "system" fn event(
    _: HWINEVENTHOOK,
    kind: u32,
    w: HWND,
    obj: i32,
    child_id: i32,
    _: u32,
    _: u32,
) {
    if w.is_null() {
        return;
    }
    let tid = NOTIFY.get();
    if kind == EVENT_SYSTEM_FOREGROUND {
        PostThreadMessageW(tid, FOCUS, 0, 0);
    } else if obj == 0 && child_id == 0 && class(w) == "autohotkey" {
        PostThreadMessageW(tid, OLD, 0, 0);
    }
}
unsafe fn watch(notify: usize, ready: std::sync::mpsc::SyncSender<u32>) {
    let tid = GetCurrentThreadId();
    NOTIFY.set(tid);
    let mut msg = MSG::default();
    PeekMessageW(&mut msg, null_mut(), 0, 0, PM_NOREMOVE);
    let h = SetWinEventHook(
        EVENT_SYSTEM_FOREGROUND,
        EVENT_SYSTEM_FOREGROUND,
        null_mut(),
        Some(event),
        0,
        0,
        WINEVENT_OUTOFCONTEXT,
    );
    if h.is_null() {
        let _ = ready.send(0);
        return;
    }
    let legacy_hook = SetWinEventHook(
        EVENT_OBJECT_CREATE,
        EVENT_OBJECT_CREATE,
        null_mut(),
        Some(event),
        0,
        0,
        WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS,
    );
    let mut current = Activation(resolve(GetForegroundWindow()).exe);
    let mut timer = 0;
    let mut retry = 0;
    let _ = ready.send(tid);
    while GetMessageW(&mut msg, null_mut(), 0, 0) > 0 {
        if msg.message == OLD && legacy() {
            PostMessageW(notify as HWND, WARN, 3, 0);
            break;
        }
        if msg.message == FOCUS {
            if timer != 0 {
                KillTimer(null_mut(), timer);
            }
            retry = 0;
            timer = SetTimer(null_mut(), 0, 45, None);
            if timer != 0 {
                continue;
            }
        } else if msg.message == WM_TIMER && msg.wParam == timer && timer != 0 {
            KillTimer(null_mut(), timer);
            timer = 0;
        } else {
            TranslateMessage(&msg);
            DispatchMessageW(&msg);
            continue;
        }
        let active = GetForegroundWindow();
        if active.is_null() {
            continue;
        }
        if legacy() {
            PostMessageW(notify as HWND, WARN, 3, 0);
            break;
        }
        let target = resolve(active);
        if (target.pid == 0 && retry < 2) || (target.exe == "applicationframehost.exe" && retry < 3)
        {
            retry += 1;
            timer = SetTimer(null_mut(), 0, if target.pid == 0 { 65 } else { 80 }, None);
            if timer != 0 {
                continue;
            }
        }
        if GetForegroundWindow() != active {
            continue;
        }
        let lang = state().ok().and_then(|s| {
            current.enter(
                &s.settings,
                &target.exe,
                &target.host,
                PAUSED.load(Ordering::Acquire),
            )
        });
        if let Some(lang) = lang {
            if let Some(hkl) = layout(&lang) {
                if !PAUSED.load(Ordering::Acquire) {
                    request(&target, active, hkl);
                }
            } else {
                PostMessageW(notify as HWND, WARN, if lang == "RU" { 2 } else { 1 }, 0);
            }
        }
    }
    if timer != 0 {
        KillTimer(null_mut(), timer);
    }
    if !legacy_hook.is_null() {
        UnhookWinEvent(legacy_hook);
    }
    UnhookWinEvent(h);
}
pub fn start(window: usize) -> Result<()> {
    let mut worker = WORKER.lock().map_err(|_| "Ошибка потока переключения")?;
    if worker.is_some() {
        return Err("Отслеживание уже включено".into());
    }
    if unsafe { legacy() } {
        return Err("Закройте предыдущую версию в трее.".into());
    }
    let (tx, rx) = std::sync::mpsc::sync_channel(1);
    let job = thread::Builder::new()
        .name("LangWindow focus".into())
        .spawn(move || unsafe { watch(window, tx) })
        .map_err(|e| e.to_string())?;
    let id = rx.recv().unwrap_or(0);
    if id == 0 {
        let _ = job.join();
        return Err("Windows не разрешила подписаться на смену окна.".into());
    }
    *worker = Some((id, job));
    Ok(())
}
pub fn stop() {
    if let Ok(mut lock) = WORKER.lock() {
        if let Some((id, h)) = lock.take() {
            unsafe {
                PostThreadMessageW(id, WM_QUIT, 0, 0);
            }
            let _ = h.join();
        }
    }
}
#[cfg(test)]
#[path = "../tests/windows.rs"]
mod windows_tests;
