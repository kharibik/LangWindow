use super::*;
use std::fs;
struct Sandbox(PathBuf);
impl Sandbox {
    fn new() -> Self {
        let d = std::env::temp_dir().join(format!(
            "LangWindow.{}.{}",
            std::process::id(),
            std::thread::current().name().unwrap().replace(':', "_")
        ));
        fs::create_dir(&d).unwrap();
        Self(d)
    }
    fn path(&self) -> PathBuf {
        self.0.join("LangWindow.ini")
    }
    fn open(&self) -> Engine {
        Engine::open(self.path(), None).unwrap()
    }
}
impl Drop for Sandbox {
    fn drop(&mut self) {
        let _ = fs::remove_dir_all(&self.0);
    }
}
fn example() -> List {
    [
        "telegram",
        "chrome",
        "code",
        "pwsh",
        "dota2",
        "game-win64-shipping",
        "abc",
        "firefox",
        "cmd",
        "discord",
    ]
    .into_iter()
    .map(|s| (format!("{s}.exe"), catalog::Item::default()))
    .collect()
}
#[test]
fn ui_language_survives_reload() {
    let t = Sandbox::new();
    let mut app = t.open();
    app.update(6, "KEEP\nfirefox.exe").unwrap();
    app.update(7, "RU").unwrap();
    app.update(19, "EN").unwrap();
    let mut again = t.open();
    assert_eq!(again.settings.ui_language, "EN");
    assert_eq!(again.settings.default, "RU");
    assert_eq!(again.settings.rules["firefox.exe"], "KEEP");
    assert!(again.update(19, "xx").is_err());
    again.update(19, "RU").unwrap();
    assert_eq!(t.open().settings.ui_language, "RU");
}
#[test]
fn no_is_read_only() {
    let t = Sandbox::new();
    let path = t.path();
    let data = b"[Rules]\r\ntelegram.exe=EN\r\n";
    fs::write(&path, data).unwrap();
    t.open().first_run("no", &example()).unwrap();
    assert_eq!(fs::read(path).unwrap(), data);
    assert!(!t.open().first);
    assert!(!t.path().with_extension("ini.bak").exists());
}
#[test]
fn yes_applies_only_missing() {
    let t = Sandbox::new();
    let mut app = t.open();
    app.update(6, "KEEP\nfirefox.exe").unwrap();
    app.update(6, "RU\ncmd.exe").unwrap();
    app.update(6, "EN\ndiscord.exe").unwrap();
    let before = fs::read(t.path()).unwrap();
    assert_eq!(app.first_run("yes", &example()).unwrap(), "6");
    assert_eq!(
        fs::read(t.path().with_extension("ini.bak")).unwrap(),
        before
    );
    for (exe, v) in [
        ("chrome", "RU"),
        ("telegram", "RU"),
        ("code", "EN"),
        ("pwsh", "EN"),
        ("dota2", "EN"),
        ("firefox", "KEEP"),
        ("cmd", "RU"),
        ("discord", "EN"),
    ] {
        assert_eq!(app.settings.resolve(&format!("{exe}.exe"), ""), v)
    }
    assert!(!app.settings.rules.contains_key("abc.exe"));
    app.update(6, "RESET\ncode.exe").unwrap();
    let mut app = t.open();
    assert_eq!(app.first_run("yes", &example()).unwrap(), "0");
    assert!(!app.settings.rules.contains_key("code.exe"));
}
#[test]
fn release_migration() {
    let t = Sandbox::new();
    let old = t.0.join("old.ini");
    let bytes = if let Some(source) = std::env::var_os("LW_TEST_INI") {
        fs::read(source).unwrap()
    } else {
        b"[Rules]\nfoo.exe=RU\n[General]\nDefault=EN\n[Manual]\nx.exe=1\n[Appearance]\nMotion=OFF\nTheme=LIGHT\n".to_vec()
    };
    fs::write(&old, &bytes).unwrap();
    let original = Settings::read(&old, true).unwrap();
    let mut copy = Engine::open(t.path(), old.to_str()).unwrap();
    assert_eq!(original, copy.settings);
    assert_eq!(fs::read(t.path()).unwrap(), bytes);
    copy.update(6, "RU\nnew-test.exe").unwrap();
    assert_eq!(fs::read(&old).unwrap(), bytes);
    assert_eq!(fs::read(t.path().with_extension("ini.bak")).unwrap(), bytes);
    let next = Engine::open(t.path(), old.to_str()).unwrap();
    assert_eq!(next.settings.rules.len(), original.rules.len() + 1);
    for (k, v) in &original.rules {
        assert_eq!(next.settings.rules.get(k), Some(v));
    }
    assert_eq!(next.settings.default, original.default);
    assert_eq!(next.settings.manual, original.manual);
    assert_eq!(next.settings.motion, original.motion);
    assert_eq!(next.settings.theme, original.theme);
}
#[test]
fn transition_and_pause() {
    let mut s = Settings::blank();
    s.rules.insert("code.exe".into(), "EN".into());
    s.rules.insert("conhost.exe".into(), "RU".into());
    s.default = "RU".into();
    let mut a = monitor::Activation::default();
    assert_eq!(a.enter(&s, "CODE.exe", "", false).as_deref(), Some("EN"));
    assert_eq!(a.enter(&s, "", "", false), None);
    assert_eq!(a.enter(&s, "code.exe", "", false), None);
    assert_eq!(
        a.enter(&s, "cmd.exe", "conhost.exe", false).as_deref(),
        Some("RU")
    );
    assert_eq!(a.enter(&s, "CODE.exe", "", true), None);
    assert_eq!(a.enter(&s, "code.exe", "", false), None);
    assert_eq!(a.enter(&s, "@settings", "", false), None);
    assert_eq!(a.enter(&s, "code.exe", "", false).as_deref(), Some("EN"));
}
#[test]
fn external_changes_and_backups() {
    let t = Sandbox::new();
    let mut engine = t.open();
    engine.update(8, "DARK").unwrap();
    let previous = fs::read(t.path()).unwrap();
    fs::create_dir(t.path().with_extension("ini.bak")).unwrap();
    assert!(engine.update(7, "RU").is_err());
    assert_eq!(fs::read(t.path()).unwrap(), previous);
    fs::write(t.path(), b"[Rules]\nfoo.exe=EN").unwrap();
    assert!(engine.update(8, "LIGHT").is_err());
    assert_eq!(engine.settings.theme, "DARK");
}
#[test]
fn roundtrip_and_bulk() {
    let t = Sandbox::new();
    fs::write(
        t.path(),
        "\u{feff}[General]\nFlag=17\n[Rules]\n[Special]\nComment=abc\n",
    )
    .unwrap();
    let mut e = t.open();
    let names = (0..5000)
        .map(|i| format!("программа {i} [%]=;#.exe"))
        .collect::<Vec<_>>()
        .join("\n");
    e.update(6, &format!("EN\n{names}")).unwrap();
    let next = t.open();
    assert_eq!(e.settings.rules, next.settings.rules);
    assert_eq!(next.settings.rules.len(), 5000);
    let bytes = fs::read(t.path()).unwrap();
    let text = String::from_utf16(
        &bytes[2..]
            .chunks_exact(2)
            .map(|c| u16::from_le_bytes([c[0], c[1]]))
            .collect::<Vec<_>>(),
    )
    .unwrap();
    assert!(text.contains("Flag=17") && text.contains("Comment=abc"));
    assert!(e.update(6, "EN\nbad.exe\nnot-valid").is_err());
    assert!(!e.settings.rules.contains_key("bad.exe"));
}
#[test]
fn manifest_and_shortcuts() {
    let t = Sandbox::new();
    let mut l = List::new();
    catalog::manifest(&mut l,&t.0,"Demo",br#"<Package><Applications><Application Executable="foo.exe"><uap:VisualElements DisplayName="A &amp; B"/></Application><Application Executable="ignore.exe"><uap:VisualElements AppListEntry="none"/></Application></Applications></Package>"#);
    assert_eq!(l.len(), 1);
    assert!(l["foo.exe"].store);
    assert_eq!(l["foo.exe"].title, "A & B");
    assert!(!catalog::local(r"\\server\share\a.exe"));
    assert!(!catalog::local(r"C:\..\temp\x.exe"));
    assert!(catalog::shortcut(&[0; 80]).is_none());
    let mut b = vec![0; 104];
    b[0] = 76;
    b[20] = 2;
    b[76] = 37;
    b[80] = 28;
    b[84] = 1;
    b[92] = 28;
    b.extend(b"C:\\x.exe\0");
    assert_eq!(catalog::shortcut(&b).as_deref(), Some(r"C:\x.exe"));
}
#[test]
fn real_hooks_start_paused_and_stop() {
    let t = Sandbox::new();
    call(1, t.path().to_str().unwrap()).unwrap();
    call(15, "1").unwrap();
    assert_eq!(call(15, "").unwrap(), "1");
    call(16, "0").unwrap();
    assert!(call(16, "0").is_err());
    call(17, "").unwrap();
    call(15, "0").unwrap();
    let result = call(4, "").unwrap();
    assert!(result.contains(".exe"));
    let full = call(5, "").unwrap();
    assert!(full.contains(".exe"));
    println!(
        "Found {} programs, {} Store",
        full.lines().count(),
        cache().unwrap().values().filter(|x| x.store).count()
    );
}
