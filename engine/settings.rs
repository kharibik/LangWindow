use crate::Result;
use std::collections::{BTreeMap, BTreeSet};
use std::fs::{self, OpenOptions};
use std::io::Write;
use std::path::{Path, PathBuf};

pub fn valid(name: &str) -> bool {
    name.len() > 4
        && name.encode_utf16().count() <= 255
        && name.to_ascii_lowercase().ends_with(".exe")
        && !name.chars().any(|c| c < ' ' || r#"<>:"/\|?*"#.contains(c))
}
const ESC: [char; 7] = ['%', '=', ';', '#', '[', ']', ' '];
fn encode(key: &str) -> String {
    ESC.iter().fold(key.to_owned(), |s, c| {
        s.replace(*c, &format!("%{:02X}", *c as u32))
    })
}
fn decode(key: &str) -> String {
    ESC.iter().rev().fold(key.to_owned(), |s, c| {
        let seq = format!("%{:02X}", *c as u32);
        s.replace(&seq, &c.to_string())
            .replace(&seq.to_lowercase(), &c.to_string())
    })
}
pub fn language(s: &str) -> bool {
    matches!(s, "EN" | "RU" | "KEEP")
}

#[derive(Clone, Debug, PartialEq)]
pub struct Settings {
    pub rules: BTreeMap<String, String>,
    pub manual: BTreeSet<String>,
    pub default: String,
    pub theme: String,
    pub motion: String,
    pub ui_language: String,
    original: Option<Vec<u8>>,
    lines: Vec<String>,
}
fn text(bytes: &[u8]) -> Result<String> {
    if bytes.starts_with(&[255, 254]) || bytes.starts_with(&[254, 255]) {
        if bytes.len() % 2 != 0 {
            return Err("Оборванный файл UTF-16".into());
        }
        let chars: Vec<_> = bytes[2..]
            .chunks_exact(2)
            .map(|p| {
                if bytes[0] == 255 {
                    u16::from_le_bytes([p[0], p[1]])
                } else {
                    u16::from_be_bytes([p[0], p[1]])
                }
            })
            .collect();
        return String::from_utf16(&chars).map_err(|_| "Повреждён UTF-16".into());
    }
    std::str::from_utf8(bytes)
        .map(|s| s.trim_start_matches('\u{feff}').to_owned())
        .map_err(|_| "Неизвестная кодировка INI".into())
}
fn load(path: &Path) -> Result<Option<Vec<u8>>> {
    match fs::read(path) {
        Ok(b) => Ok(Some(b)),
        Err(e) if e.kind() == std::io::ErrorKind::NotFound => Ok(None),
        Err(e) => Err(e.to_string()),
    }
}
fn section(s: &str) -> Option<String> {
    let s = s.trim();
    Some(s.strip_prefix('[')?.strip_suffix(']')?.to_lowercase())
}
fn entry(s: &str) -> Option<(String, String)> {
    if s.trim_start().starts_with(';') {
        return None;
    }
    let (a, b) = s.split_once('=')?;
    Some((
        decode(a.trim()).to_lowercase(),
        b.trim().to_ascii_uppercase(),
    ))
}
impl Settings {
    pub fn blank() -> Self {
        Self {
            rules: BTreeMap::new(),
            manual: BTreeSet::new(),
            default: "KEEP".into(),
            theme: "SYSTEM".into(),
            motion: "NORMAL".into(),
            ui_language: "SYSTEM".into(),
            original: None,
            lines: Vec::new(),
        }
    }
    pub fn read(path: &Path, import: bool) -> Result<Self> {
        let original = load(path)?;
        if import && original.is_none() {
            return Err("Нет файла для импорта".to_owned());
        }
        let data = text(original.as_deref().unwrap_or_default())?;
        let mut me = Self {
            original,
            lines: data.lines().map(String::from).collect(),
            ..Self::blank()
        };
        let mut sec = String::new();
        let mut found = false;
        for line in &me.lines {
            if let Some(name) = section(line) {
                sec = name;
                found |= sec == "rules";
                continue;
            }
            let Some((key, value)) = entry(line) else {
                continue;
            };
            match sec.as_str() {
                "rules" if valid(&key) && language(&value) => {
                    me.rules.insert(key, value);
                }
                "manual" if valid(&key) && value == "1" => {
                    me.manual.insert(key);
                }
                "general" if key == "default" && language(&value) => me.default = value,
                "appearance"
                    if key == "uilanguage" && matches!(value.as_str(), "RU" | "EN" | "SYSTEM") =>
                {
                    me.ui_language = value
                }
                "appearance"
                    if key == "theme" && matches!(value.as_str(), "LIGHT" | "DARK" | "SYSTEM") =>
                {
                    me.theme = value
                }
                "appearance"
                    if key == "motion" && matches!(value.as_str(), "OFF" | "MAX" | "NORMAL") =>
                {
                    me.motion = value
                }
                _ => {}
            }
        }
        if import && !found {
            return Err("В INI нет раздела [Rules]".into());
        }
        Ok(me)
    }
    pub fn resolve(&self, name: &str, host: &str) -> &str {
        self.rules
            .get(&name.to_lowercase())
            .or_else(|| self.rules.get(&host.to_lowercase()))
            .unwrap_or(&self.default)
    }
    // Неизвестные секции, параметры и комментарии остаются в исходных секциях.
    fn serialize(&self) -> Vec<u8> {
        let mut groups = vec![
            ("General", vec![format!("Default={}", self.default)]),
            (
                "Rules",
                self.rules
                    .iter()
                    .map(|(k, v)| format!("{}={v}", encode(k)))
                    .collect(),
            ),
            (
                "Manual",
                self.manual
                    .iter()
                    .map(|k| format!("{}=1", encode(k)))
                    .collect(),
            ),
            (
                "Appearance",
                vec![
                    format!("Theme={}", self.theme),
                    format!("Motion={}", self.motion),
                    format!("UiLanguage={}", self.ui_language),
                ],
            ),
        ];
        let mut out = vec![];
        let mut sec = String::new();
        for line in &self.lines {
            if let Some(name) = section(line) {
                sec = name;
                out.push(line.clone());
                if let Some(i) = groups
                    .iter()
                    .position(|(key, _)| key.eq_ignore_ascii_case(&sec))
                {
                    out.extend(groups.remove(i).1);
                }
                continue;
            }
            if let Some((key, val)) = entry(line) {
                let known = match sec.as_str() {
                    "rules" => valid(&key) && language(&val),
                    "manual" => valid(&key) && val == "1",
                    "general" => key == "default",
                    "appearance" => matches!(key.as_str(), "theme" | "motion" | "uilanguage"),
                    _ => false,
                };
                if known {
                    continue;
                }
            }
            out.push(line.clone());
        }
        for (name, lines) in groups {
            if !out.is_empty() {
                out.push("".into())
            }
            out.push(format!("[{name}]"));
            out.extend(lines);
        }
        std::iter::once(0xfeff)
            .chain((out.join("\r\n") + "\r\n").encode_utf16())
            .flat_map(u16::to_le_bytes)
            .collect()
    }
    pub fn commit(&mut self, path: &Path) -> Result<()> {
        if load(path)? != self.original {
            return Err("INI изменён другой программой. Откройте «Язык окон» заново.".into());
        }
        let data = self.serialize();
        if let Some(old) = &self.original {
            replace(&path.with_extension("ini.bak"), old)
                .map_err(|e| format!("Не удалось создать резервную копию. {e}"))?;
        }
        replace(path, &data)?;
        self.original = Some(data);
        Ok(())
    }
}
pub fn replace(path: &Path, bytes: &[u8]) -> Result<()> {
    let mut name = path.as_os_str().to_os_string();
    name.push(format!(".{}.tmp", std::process::id()));
    let temp = PathBuf::from(name);
    let mut file = OpenOptions::new()
        .create_new(true)
        .write(true)
        .open(&temp)
        .map_err(|e| e.to_string())?;
    let result = (|| -> std::io::Result<()> {
        file.write_all(bytes)?;
        file.sync_all()?;
        drop(file);
        fs::rename(&temp, path)
    })();
    if result.is_err() {
        let _ = fs::remove_file(temp);
    }
    result.map_err(|e| e.to_string())
}
// Перенос выполняется один раз, без записи в прежний каталог.
pub fn migrate(new: &Path, old: &Path) -> Result<()> {
    if new != old
        && !new.try_exists().map_err(|e| e.to_string())?
        && old.try_exists().map_err(|e| e.to_string())?
    {
        let settings = Settings::read(old, false)?;
        if let Some(bytes) = settings.original {
            replace(new, &bytes)?
        }
    }
    Ok(())
}
