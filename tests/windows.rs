// Проверяем настоящую очередь Win32. Окно принадлежит тесту, сообщение забирается до DispatchMessage.
use super::*;
#[test]
fn language_request_goes_to_own_window_once() {
    unsafe {
        let w = CreateWindowExW(
            0,
            crate::wide("Static").as_ptr(),
            crate::wide("LangWindow QA").as_ptr(),
            WS_POPUP,
            0,
            0,
            20,
            20,
            null_mut(),
            null_mut(),
            null_mut(),
            std::ptr::null(),
        );
        assert!(!w.is_null());
        let target = Target {
            w,
            pid: std::process::id(),
            exe: "qa.exe".into(),
            host: String::new(),
        };
        let mut msg = MSG::default();
        let same = GetKeyboardLayout(0);
        let fg = GetForegroundWindow();
        assert!(!request(&target, fg, same));
        let other = if same as usize & 1023 == 9 {
            "RU"
        } else {
            "EN"
        };
        let Some(lang) = layout(other) else {
            DestroyWindow(w);
            println!("No second EN/RU layout, skipped positive message test");
            return;
        };
        assert!(!request(&target, w, lang));
        assert!(request(&target, GetForegroundWindow(), lang));
        assert_ne!(
            PeekMessageW(
                &mut msg,
                w,
                WM_INPUTLANGCHANGEREQUEST,
                WM_INPUTLANGCHANGEREQUEST,
                PM_REMOVE
            ),
            0
        );
        assert_eq!(msg.lParam, lang as isize);
        assert_eq!(
            PeekMessageW(
                &mut msg,
                w,
                WM_INPUTLANGCHANGEREQUEST,
                WM_INPUTLANGCHANGEREQUEST,
                PM_REMOVE
            ),
            0
        );
        DestroyWindow(w);
        println!("WM_INPUTLANGCHANGEREQUEST delivered only to test HWND");
    }
}
