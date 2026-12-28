mod catalog;
mod monitor;
mod settings;
use catalog::List;
use settings::Settings;
use std::{
    collections::BTreeMap,
    ffi::{c_char, CStr, CString},
    path::{Path, PathBuf},
    sync::{atomic::Ordering, Mutex, MutexGuard, OnceLock},
};
type Result<T> = std::result::Result<T, String>;
fn wide(s: &str) -> Vec<u16> {
    s.encode_utf16().chain([0]).collect()
}
struct Engine {
    path: PathBuf,
    settings: Settings,
    first: bool,
    read_only: bool,
    files: BTreeMap<String, String>,
}
static ENGINE: OnceLock<Mutex<Option<Engine>>> = OnceLock::new();
static CACHE: OnceLock<Mutex<List>> = OnceLock::new();
fn cache() -> Result<MutexGuard<'static, List>> {
    CACHE
        .get_or_init(Default::default)
        .lock()
        .map_err(|_| "Не удалось прочитать список программ".into())
}
fn lock() -> Result<MutexGuard<'static, Option<Engine>>> {
    ENGINE
        .get_or_init(Default::default)
        .lock()
        .map_err(|_| "Ошибка состояния".into())
}
fn state() -> Result<impl std::ops::Deref<Target = Engine>> {
    struct Handle(MutexGuard<'static, Option<Engine>>);
    impl std::ops::Deref for Handle {
        type Target = Engine;
        fn deref(&self) -> &Engine {
            self.0.as_ref().unwrap()
        }
    }
    let guard = lock()?;
    if guard.is_none() {
        return Err("Движок не запущен".into());
    }
    Ok(Handle(guard))
}
fn suggest(exe: &str, path: &str) -> Option<&'static str> {
    let lower = exe.to_lowercase();
    let stem = lower.strip_suffix(".exe")?;
    for line in include_str!("groups.txt").lines() {
        let mut p = line.split('|');
        let lang = p.next()?;
        p.next()?;
        if p.any(|item| item == stem) {
            return Some(lang);
        }
    }
    let p = path.to_lowercase();
    if stem.ends_with("-win64-shipping")
        || [
            r"\steamapps\common\",
            r"\gog games\",
            r"\xboxgames\",
            r"\epic games\",
        ]
        .iter()
        .any(|d| p.contains(d))
    {
        if ![
            "crash",
            "helper",
            "setup",
            "install",
            "unins",
            "updater",
            "anticheat",
            "redist",
            "service",
            "launcher",
            "reporter",
        ]
        .iter()
        .any(|x| stem.contains(x))
        {
            return Some("EN");
        }
    }
    None
}
impl Engine {
    fn open(path: PathBuf, old: Option<&str>) -> Result<Self> {
        if let Some(old) = old.filter(|p| !p.is_empty()) {
            settings::migrate(&path, Path::new(old))?
        }
        let first = !path
            .with_extension("first-run")
            .try_exists()
            .map_err(|e| e.to_string())?;
        let (settings, read_only) = match Settings::read(&path, false) {
            Ok(settings) => (settings, false),
            Err(_) => (Settings::blank(), true),
        };
        Ok(Self {
            path,
            settings,
            first,
            read_only,
            files: Default::default(),
        })
    }
    fn describe(&self) -> String {
        let s = &self.settings;
        let mut out = format!(
            "{}\t{}\t{}\t{}\t{}\t{}\n",
            s.default, s.theme, s.motion, self.first as u8, self.read_only as u8, s.ui_language
        );
        for (k, v) in &s.rules {
            out += &format!("{k}\t{v}\n")
        }
        for k in &s.manual {
            out += &format!("{k}\tManual\n")
        }
        out
    }
    fn commit(&mut self, mut next: Settings) -> Result<()> {
        if self.read_only {
            return Err("Не удалось прочитать INI. Сохранение отключено.".into());
        }
        if next != self.settings {
            next.commit(&self.path)?;
            self.settings = next
        }
        Ok(())
    }
    fn first_run(&mut self, answer: &str, apps: &List) -> Result<String> {
        if !self.first {
            return Ok("0".into());
        }
        let mut n = 0;
        if answer == "yes" {
            let mut s = self.settings.clone();
            for (exe, item) in apps {
                if s.rules.contains_key(exe) {
                    continue;
                }
                if let Some(lang) = suggest(exe, &item.path) {
                    s.rules.insert(exe.clone(), lang.to_owned());
                    n += 1
                }
            }
            self.commit(s)?;
        } else if answer != "no" {
            return Err("Ответ не выбран".into());
        }
        settings::replace(&self.path.with_extension("first-run"), answer.as_bytes())?;
        self.first = false;
        Ok(n.to_string())
    }
    fn update(&mut self, op: u32, data: &str) -> Result<String> {
        let mut s = self.settings.clone();
        let mut files = self.files.clone();
        match op {
            6 => {
                let mut lines = data.lines();
                let lang = lines.next().unwrap_or("");
                if !settings::language(lang) && lang != "RESET" {
                    return Err("Неверная раскладка".into());
                }
                for exe in lines {
                    if !settings::valid(exe) {
                        return Err("Недопустимое имя EXE".into());
                    }
                    if lang == "RESET" {
                        s.rules.remove(&exe.to_lowercase());
                    } else {
                        s.rules.insert(exe.to_lowercase(), lang.into());
                    }
                }
            }
            7 if settings::language(data) => s.default = data.into(),
            8 if matches!(data, "LIGHT" | "DARK" | "SYSTEM") => s.theme = data.into(),
            9 if matches!(data, "NORMAL" | "MAX" | "OFF") => s.motion = data.into(),
            19 if matches!(data, "RU" | "EN" | "SYSTEM") => s.ui_language = data.into(),
            10 => {
                for path in data.lines() {
                    let exe = path.rsplit('\\').next().unwrap_or("").to_lowercase();
                    if !catalog::local(path)
                        || !settings::valid(&exe)
                        || !Path::new(path).is_file()
                        || matches!(exe.as_str(), "langwindow.exe" | "langwindow.native.exe")
                    {
                        return Err("Выберите локальные исполняемые файлы приложений.".into());
                    }
                    s.manual.insert(exe.clone());
                    files.insert(exe, path.into());
                }
            }
            11 | 12 => {
                if !catalog::local(data) {
                    return Err("Укажите локальный INI.".into());
                }
                let import = Settings::read(Path::new(data), true)?;
                if op == 11 {
                    return Ok(import.rules.len().to_string());
                }
                s.rules = import.rules;
                s.manual = import.manual;
                s.default = import.default;
                files.retain(|name, _| s.manual.contains(name));
            }
            _ => return Err("Недопустимый параметр".into()),
        }
        self.commit(s)?;
        self.files = files;
        Ok(String::new())
    }
}
// Сканирование не удерживает блокировку правил и не мешает переключать раскладку.
fn scan(op: u32) -> Result<String> {
    let mut list = if op == 4 {
        List::new()
    } else {
        cache()?.clone()
    };
    if op != 5 {
        list.retain(|_, r| r.installed);
        for r in list.values_mut() {
            r.running = false;
            r.open = false;
        }
        catalog::running(&mut list);
        if op == 4 {
            catalog::registry(&mut list)
        }
    } else {
        catalog::extra(&mut list)
    }
    {
        let s = state()?;
        catalog::known(&mut list, &s.settings, &s.files)
    }
    if op != 4 {
        catalog::titles(&mut list)
    }
    let result = catalog::dump(&list);
    *cache()? = list;
    Ok(result)
}
fn call(op: u32, input: &str) -> Result<String> {
    match op {
        1 => {
            let mut p = input.lines();
            let path = p.next().ok_or("Не указан путь")?;
            let engine = Engine::open(path.into(), p.next())?;
            *lock()? = Some(engine);
            cache()?.clear();
            Ok(String::new())
        }
        2 => Ok(state()?.describe()),
        3..=5 => scan(op),
        6..=12 | 19 => lock()?.as_mut().ok_or("Нет настроек")?.update(op, input),
        13 => {
            let apps = cache()?.clone();
            lock()?
                .as_mut()
                .ok_or("Нет настроек")?
                .first_run(input, &apps)
        }
        14 => Ok(((monitor::layout("EN").is_some() as u8)
            + 2 * (monitor::layout("RU").is_some() as u8))
            .to_string()),
        15 => {
            if !input.is_empty() {
                monitor::PAUSED.store(input == "1", Ordering::Release)
            }
            Ok((monitor::PAUSED.load(Ordering::Acquire) as u8).to_string())
        }
        16 => monitor::start(input.parse().map_err(|_| "Нет окна для уведомлений")?)
            .map(|_| String::new()),
        17 => {
            monitor::stop();
            Ok(String::new())
        }
        18 => Ok((unsafe { monitor::legacy() } as u8).to_string()),
        _ => Err("Неизвестный вызов".into()),
    }
}
#[no_mangle]
pub extern "C" fn lw_abi() -> u32 {
    1
}
/// # Safety
/// data должен указывать на доступную NUL-терминированную строку UTF-8.
#[no_mangle]
pub unsafe extern "C" fn lw_call(op: u32, data: *const c_char) -> *mut c_char {
    let response = std::panic::catch_unwind(|| {
        if data.is_null() {
            return Err("Отсутствует строка".into());
        }
        call(
            op,
            CStr::from_ptr(data).to_str().map_err(|_| "Ошибка UTF-8")?,
        )
    });
    let text = match response {
        Ok(Ok(s)) => format!("+{s}"),
        Ok(Err(e)) => format!("!{e}"),
        Err(_) => "!Ошибка движка".into(),
    };
    CString::new(text.replace('\0', " ")).unwrap().into_raw()
}
/// # Safety
/// value — результат lw_call, который ещё не освобождали.
#[no_mangle]
pub unsafe extern "C" fn lw_free(value: *mut c_char) {
    if !value.is_null() {
        drop(CString::from_raw(value))
    }
}
#[cfg(test)]
#[path = "../tests/engine.rs"]
mod tests;
