use crate::{monitor, settings, wide};
use quick_xml::{
    events::{BytesStart, Event},
    Reader,
};
use std::{
    collections::BTreeMap,
    fs,
    path::{Path, PathBuf},
    ptr::{null, null_mut},
};
use windows_sys::Win32::{
    Foundation::*,
    Globalization::*,
    Graphics::Dwm::*,
    Storage::FileSystem::*,
    System::{Diagnostics::ToolHelp::*, Registry::*, RemoteDesktop::*},
    UI::{Shell::*, WindowsAndMessaging::*},
};

#[derive(Default, Clone)]
pub struct Item {
    pub exe: String,
    pub title: String,
    pub path: String,
    pub logo: String,
    pub open: bool,
    pub running: bool,
    pub installed: bool,
    pub store: bool,
    score: u8,
}
pub type List = BTreeMap<String, Item>;
fn clean(x: &str) -> String {
    x.replace(['\r', '\n', '\t', '\0'], " ")
}
pub fn dump(list: &List) -> String {
    use std::fmt::Write;
    let mut out = String::new();
    for r in list.values() {
        let bits = r.open as u8 + 2 * r.running as u8 + 4 * r.installed as u8 + 8 * r.store as u8;
        let _ = writeln!(
            out,
            "{}\t{}\t{}\t{}\t{}\t.",
            r.exe,
            clean(&r.title),
            bits,
            clean(&r.path),
            clean(&r.logo)
        );
    }
    out
}
pub fn local(path: &str) -> bool {
    let b = path.as_bytes();
    if b.len() < 3
        || !b[0].is_ascii_alphabetic()
        || &b[1..3] != b":\\"
        || path[3..].contains([':', '/', '\0'])
    {
        return false;
    }
    let mut current = path[..3].to_owned();
    if !matches!(unsafe { GetDriveTypeW(wide(&current).as_ptr()) }, 2 | 3 | 6) {
        return false;
    }
    for piece in path[3..].split('\\').filter(|s| !s.is_empty()) {
        if matches!(piece, "." | "..") || piece.ends_with(['.', ' ']) {
            return false;
        }
        if current.len() > 3 {
            current.push('\\')
        }
        current.push_str(piece);
        if unsafe { GetFileAttributesW(wide(&current).as_ptr()) } & 0x441400 != 0 {
            return false;
        }
    }
    true
}
fn add<'a>(
    list: &'a mut List,
    exe: &str,
    path: &str,
    title: &str,
    rank: u8,
) -> Option<&'a mut Item> {
    let key = exe.to_lowercase();
    if !settings::valid(exe) || matches!(key.as_str(), "langwindow.exe" | "langwindow.native.exe") {
        return None;
    }
    let r = list.entry(key).or_insert_with(|| Item {
        exe: exe.into(),
        title: exe[..exe.len() - 4].into(),
        ..Default::default()
    });
    if r.path.is_empty() && local(path) {
        r.path = path.into()
    }
    if rank > r.score
        && !title.trim().is_empty()
        && !title.starts_with("ms-resource:")
        && !title.starts_with('@')
    {
        r.title = title.trim().to_owned();
        r.score = rank;
    }
    Some(r)
}
fn installed(list: &mut List, raw: &str, title: &str, rank: u8) -> bool {
    let path = raw.trim().trim_matches('"');
    let exe = path.rsplit('\\').next().unwrap_or("");
    let k = exe.to_lowercase();
    if !settings::valid(exe)
        || k.starts_with("unins")
        || matches!(
            k.as_str(),
            "unwise.exe"
                | "setup.exe"
                | "installer.exe"
                | "msiexec.exe"
                | "rundll32.exe"
                | "update.exe"
                | "squirrel.exe"
        )
        || !local(path)
        || !Path::new(path).is_file()
    {
        return false;
    }
    if let Some(item) = add(list, exe, path, title, rank) {
        item.installed = true;
        true
    } else {
        false
    }
}
fn utf16(raw: &[u16]) -> String {
    String::from_utf16_lossy(&raw[..raw.iter().position(|c| *c == 0).unwrap_or(raw.len())])
}
unsafe extern "system" fn visible(w: HWND, arg: isize) -> i32 {
    if IsWindowVisible(w) == 0 || GetWindowLongW(w, GWL_EXSTYLE) as u32 & WS_EX_TOOLWINDOW != 0 {
        return 1;
    }
    let mut cloak = 0u32;
    DwmGetWindowAttribute(w, 14, (&mut cloak as *mut u32).cast(), 4);
    if cloak == 0 {
        let app = monitor::resolve(w);
        if let Some(item) = add(&mut *(arg as *mut List), &app.exe, "", "", 0) {
            item.open = true;
            item.running = true;
        }
    }
    1
}
pub fn running(list: &mut List) {
    unsafe {
        EnumWindows(Some(visible), list as *mut List as isize);
        let snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if snap == INVALID_HANDLE_VALUE {
            return;
        }
        let mut me = 0;
        ProcessIdToSessionId(std::process::id(), &mut me);
        let mut e = PROCESSENTRY32W {
            dwSize: std::mem::size_of::<PROCESSENTRY32W>() as u32,
            ..Default::default()
        };
        let mut ok = Process32FirstW(snap, &mut e);
        while ok != 0 {
            let mut session = 0;
            let id = e.th32ProcessID;
            if id != std::process::id()
                && ProcessIdToSessionId(id, &mut session) != 0
                && me == session
            {
                if let Some(item) = add(
                    list,
                    &utf16(&e.szExeFile),
                    &monitor::process_path(id),
                    "",
                    0,
                ) {
                    item.running = true
                }
            }
            ok = Process32NextW(snap, &mut e);
        }
        CloseHandle(snap);
    }
}
struct Key(HKEY);
impl Drop for Key {
    fn drop(&mut self) {
        unsafe {
            RegCloseKey(self.0);
        }
    }
}
impl Key {
    fn open(root: HKEY, sub: &str, flags: u32) -> Option<Self> {
        let mut h = null_mut();
        if unsafe { RegOpenKeyExW(root, wide(sub).as_ptr(), 0, KEY_READ | flags, &mut h) } == 0 {
            Some(Self(h))
        } else {
            None
        }
    }
    fn value(&self, field: &str) -> String {
        let mut bytes = 16384;
        let mut data = [0u16; 8192];
        if unsafe {
            RegGetValueW(
                self.0,
                null(),
                wide(field).as_ptr(),
                RRF_RT_REG_SZ | RRF_RT_REG_EXPAND_SZ,
                null_mut(),
                data.as_mut_ptr().cast(),
                &mut bytes,
            )
        } == 0
        {
            utf16(&data)
        } else {
            String::new()
        }
    }
    fn system(&self) -> bool {
        let mut n = 0u32;
        let mut len = 4;
        unsafe {
            RegGetValueW(
                self.0,
                null(),
                wide("SystemComponent").as_ptr(),
                RRF_RT_REG_DWORD,
                null_mut(),
                (&mut n as *mut u32).cast(),
                &mut len,
            ) == 0
                && n == 1
        }
    }
    fn each(root: HKEY, path: &str, view: u32, mut f: impl FnMut(Key)) {
        let Some(k) = Self::open(root, path, view) else {
            return;
        };
        for i in 0.. {
            let mut buf = [0u16; 512];
            let mut len = 512;
            if unsafe {
                RegEnumKeyExW(
                    k.0,
                    i,
                    buf.as_mut_ptr(),
                    &mut len,
                    null(),
                    null_mut(),
                    null_mut(),
                    null_mut(),
                )
            } != 0
            {
                break;
            }
            if let Some(child) = Self::open(k.0, &utf16(&buf), view) {
                f(child)
            }
        }
    }
}
pub fn registry(list: &mut List) {
    for root in [HKEY_CURRENT_USER, HKEY_LOCAL_MACHINE] {
        for view in [KEY_WOW64_32KEY, KEY_WOW64_64KEY] {
            Key::each(
                root,
                r"Software\Microsoft\Windows\CurrentVersion\App Paths",
                view,
                |k| {
                    installed(list, &k.value(""), "", 0);
                },
            );
            Key::each(
                root,
                r"Software\Microsoft\Windows\CurrentVersion\Uninstall",
                view,
                |k| {
                    let title = k.value("DisplayName");
                    if title.is_empty() || k.system() {
                        return;
                    }
                    let icon = k.value("DisplayIcon");
                    let path = icon
                        .rsplit_once(',')
                        .filter(|(_, n)| n.trim().parse::<i32>().is_ok())
                        .map(|x| x.0)
                        .unwrap_or(&icon);
                    if installed(list, path, &title, 2) {
                        return;
                    }
                    let raw = k.value("InstallLocation");
                    let dir = raw.trim_matches([' ', '"', '\\']);
                    if dir.len() < 4 || !local(dir) {
                        return;
                    }
                    let Ok(files) = fs::read_dir(dir) else { return };
                    let choices: Vec<_> = files
                        .flatten()
                        .filter(|e| {
                            let name = e.file_name().to_string_lossy().to_lowercase();
                            settings::valid(&name)
                                && !["unins", "setup", "update", "install", "crash", "helper"]
                                    .iter()
                                    .any(|s| name.starts_with(s))
                        })
                        .take(81)
                        .collect();
                    if let Some(item) = choices.iter().find(|e| {
                        let exe = e.file_name().to_string_lossy().to_lowercase();
                        let stem = exe.trim_end_matches(".exe");
                        choices.len() == 1
                            || (stem.len() >= 3 && title.to_lowercase().contains(stem))
                    }) {
                        installed(list, &item.path().to_string_lossy(), &title, 2);
                    }
                },
            );
        }
    }
    if let Ok(win) = std::env::var("SystemRoot") {
        for s in [
            "explorer.exe",
            "regedit.exe",
            "notepad.exe",
            r"System32\cmd.exe",
            r"System32\conhost.exe",
            r"System32\WindowsPowerShell\v1.0\powershell.exe",
            r"System32\ApplicationFrameHost.exe",
        ] {
            installed(list, &format!(r"{win}\{s}"), "", 0);
        }
    }
}
// Только LinkInfo.LocalBasePath. Не вызываем ShellLink.Resolve, в том числе для сетевых целей.
pub fn shortcut(b: &[u8]) -> Option<String> {
    let read =
        |pos: usize| Some(u32::from_le_bytes(b.get(pos..pos + 4)?.try_into().ok()?) as usize);
    if read(0)? != 76 || read(20)? & 2 == 0 {
        return None;
    }
    let start = 76
        + if read(20)? & 1 == 1 {
            2 + (read(76)? & 0xffff)
        } else {
            0
        };
    let size = read(start)?;
    let header = read(start + 4)?;
    if header < 28 || header > size || start + size > b.len() || read(start + 8)? & 1 == 0 {
        return None;
    }
    let wide = if header >= 36 { read(start + 28)? } else { 0 };
    let off = if wide == 0 { read(start + 16)? } else { wide };
    if off < header || off >= size {
        return None;
    }
    let data = &b[start + off..start + size];
    if wide != 0 {
        return Some(utf16(
            &data
                .chunks_exact(2)
                .map(|p| u16::from_le_bytes([p[0], p[1]]))
                .take_while(|c| *c != 0)
                .collect::<Vec<_>>(),
        ));
    }
    let bytes = data.split(|n| *n == 0).next()?;
    let mut chars = vec![0u16; bytes.len()];
    let n = unsafe {
        MultiByteToWideChar(
            0,
            0,
            bytes.as_ptr(),
            bytes.len() as i32,
            chars.as_mut_ptr(),
            chars.len() as i32,
        )
    };
    Some(utf16(&chars[..n as usize]))
}
fn menu(list: &mut List, dir: &Path, depth: u8) {
    if depth > 12 || !local(&dir.to_string_lossy()) {
        return;
    }
    let Ok(items) = fs::read_dir(dir) else { return };
    for e in items.flatten() {
        let path = e.path();
        if !local(&path.to_string_lossy()) {
            continue;
        }
        if path.is_dir() {
            menu(list, &path, depth + 1);
            continue;
        }
        let Some(stem) = path.file_stem() else {
            continue;
        };
        let title = stem.to_string_lossy();
        if !path.to_string_lossy().to_lowercase().ends_with(".lnk")
            || e.metadata().map_or(true, |m| m.len() > 1048576)
            || ["uninstall", "удалить", "удаление", "деинстал"]
                .iter()
                .any(|s| title.to_lowercase().contains(s))
        {
            continue;
        }
        if let Some(raw) = fs::read(path.as_path()).ok().and_then(|b| shortcut(&b)) {
            installed(list, &raw, &title, 4);
        }
    }
}
fn attr(node: &BytesStart<'_>, name: &[u8]) -> String {
    node.attributes()
        .flatten()
        .find(|a| a.key.local_name().as_ref() == name)
        .and_then(|a| {
            a.decoded_and_normalized_value(quick_xml::XmlVersion::Implicit1_0, node.decoder())
                .ok()
                .map(|s| s.into_owned())
        })
        .unwrap_or_default()
}
pub fn manifest(list: &mut List, dir: &Path, title: &str, xml: &[u8]) {
    let mut input = Reader::from_reader(xml);
    let mut app = None;
    let mut entries = vec![];
    let mut scope = false;
    loop {
        let ev = match input.read_event() {
            Ok(Event::Eof) => break,
            Ok(Event::DocType(_)) | Err(_) => return,
            Ok(e) => e,
        };
        match &ev {
            Event::Start(node) | Event::Empty(node) => {
                match node.local_name().as_ref() {
                    b"Applications" => scope = true,
                    b"Application" if scope => {
                        app = Some((
                            attr(node, b"Executable"),
                            title.to_string(),
                            String::new(),
                            false,
                        ))
                    }
                    b"VisualElements" => {
                        if let Some((_, label, icon, skip)) = &mut app {
                            let display = attr(node, b"DisplayName");
                            if !display.is_empty() && !display.starts_with("ms-resource:") {
                                *label = display
                            }
                            *icon = attr(node, b"Square44x44Logo");
                            *skip = attr(node, b"AppListEntry") == "none";
                        }
                    }
                    _ => {}
                }
                if matches!(ev, Event::Empty(_)) && node.local_name().as_ref() == b"Application" {
                    entries.extend(app.take())
                }
            }
            Event::End(node) if node.local_name().as_ref() == b"Application" => {
                entries.extend(app.take())
            }
            Event::End(node) if node.local_name().as_ref() == b"Applications" => scope = false,
            _ => {}
        }
    }
    for (exe, label, icon, skip) in entries {
        let file = exe.replace('/', "\\");
        if skip || file.contains(['%', ':']) || file.starts_with('\\') {
            continue;
        }
        let path = dir.join(&file);
        let Some(item) = add(
            list,
            file.rsplit('\\').next().unwrap_or(""),
            &path.to_string_lossy(),
            &label,
            3,
        ) else {
            continue;
        };
        item.store = true;
        item.installed = true;
        if icon.to_lowercase().ends_with(".png")
            && !icon.starts_with(['\\', '/'])
            && !icon.contains(':')
        {
            let stem = icon[..icon.len() - 4].replace('/', "\\");
            for suffix in [
                ".targetsize-32_altform-unplated",
                ".targetsize-32",
                ".scale-200",
                "",
            ] {
                let p = dir.join(format!("{stem}{suffix}.png"));
                if local(&p.to_string_lossy()) && p.is_file() {
                    item.logo = p.to_string_lossy().into_owned();
                    break;
                }
            }
        }
    }
}
pub fn extra(list: &mut List) {
    for csidl in [CSIDL_PROGRAMS, CSIDL_COMMON_PROGRAMS] {
        let mut path = [0; 260];
        if unsafe { SHGetFolderPathW(null_mut(), csidl as i32, null_mut(), 0, path.as_mut_ptr()) }
            == 0
        {
            menu(list, Path::new(&utf16(&path)), 0)
        }
    }
    Key::each(
        HKEY_CURRENT_USER,
        r"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages",
        0,
        |key| {
            let dir = PathBuf::from(key.value("PackageRootFolder"));
            let file = dir.join("AppxManifest.xml");
            if !local(&file.to_string_lossy())
                || file.metadata().map_or(true, |m| m.len() > 2097152)
            {
                return;
            }
            if let Ok(data) = fs::read(file) {
                manifest(list, &dir, &key.value("DisplayName"), &data);
            }
        },
    );
}
fn description(path: &str) -> Option<String> {
    if path.is_empty() {
        return None;
    }
    unsafe {
        let file = wide(path);
        let size = GetFileVersionInfoSizeW(file.as_ptr(), null_mut());
        if size == 0 || size > 4 * 1024 * 1024 {
            return None;
        }
        let mut data = vec![0u32; (size as usize).div_ceil(4)];
        if GetFileVersionInfoW(file.as_ptr(), 0, size, data.as_mut_ptr().cast()) == 0 {
            return None;
        }
        let mut p = null_mut();
        let mut n = 0;
        if VerQueryValueW(
            data.as_ptr().cast(),
            wide(r"\VarFileInfo\Translation").as_ptr(),
            &mut p,
            &mut n,
        ) == 0
            || n < 4
            || p.is_null()
        {
            return None;
        }
        let id = p.cast::<u16>();
        let field = format!(
            r"\StringFileInfo\{:04x}{:04x}\FileDescription",
            id.read_unaligned(),
            id.add(1).read_unaligned()
        );
        if VerQueryValueW(data.as_ptr().cast(), wide(&field).as_ptr(), &mut p, &mut n) == 0
            || p.is_null()
            || n < 2
            || n > 4096
        {
            return None;
        }
        Some(utf16(std::slice::from_raw_parts(
            p.cast::<u16>(),
            n as usize,
        )))
    }
}
pub fn known(list: &mut List, s: &settings::Settings, files: &BTreeMap<String, String>) {
    for exe in s.manual.iter().chain(s.rules.keys()) {
        let path = files.get(exe).map(String::as_str).unwrap_or("");
        add(list, exe, path, "", 0);
    }
}
pub fn titles(list: &mut List) {
    for (k, item) in list.iter_mut() {
        let label = match k.as_str() {
            "explorer.exe" => "Проводник",
            "cmd.exe" => "Командная строка",
            "powershell.exe" => "Windows PowerShell",
            "pwsh.exe" => "PowerShell",
            "windowsterminal.exe" => "Терминал Windows",
            "conhost.exe" => "Узел классической консоли",
            "applicationframehost.exe" => "Общий хост приложений Store",
            "notepad.exe" => "Блокнот",
            "calculatorapp.exe" => "Калькулятор",
            "mspaint.exe" => "Paint",
            "systemsettings.exe" => "Параметры Windows",
            "taskmgr.exe" => "Диспетчер задач",
            "regedit.exe" => "Редактор реестра",
            "snippingtool.exe" => "Ножницы",
            _ => "",
        };
        if !label.is_empty() {
            item.title = label.into()
        } else if item.score < 2 {
            if let Some(desc) = description(&item.path) {
                item.title = desc;
            }
        }
    }
}
