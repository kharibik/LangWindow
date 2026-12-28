#pragma once
#include <stdint.h>
#ifdef __cplusplus
extern "C" {
#endif
/* ABI 1. Владение результатом у DLL. Освобождать lw_free один раз.
   UTF-8, NUL в конце. Первая буква + означает успех, ! означает текст ошибки.
   Поля разделены табуляциями, записи — LF. Имена EXE и пути не содержат их. */
enum LwOp {
    LW_INIT=1,      /* новый INI LF предыдущий INI (необязательно) */
    LW_STATE=2,     /* default theme motion first readonly uiLanguage, далее EXE язык/Manual */
    LW_LIVE=3,      /* обновить процессы, использовать кэш установленных */
    LW_BEGIN=4,     /* фоновые процессы, реестр, системные программы */
    LW_FINISH=5,    /* ярлыки, Store, названия. Записи: exe title flags file png . */
    LW_RULE=6,      /* EN/RU/KEEP/RESET затем LF и список EXE */
    LW_DEFAULT=7, LW_THEME=8, LW_MOTION=9,
    LW_ADD=10,      /* список локальных путей */
    LW_INSPECT=11, LW_IMPORT=12,
    LW_FIRST=13,    /* yes или no */
    LW_LAYOUTS=14,  /* маска 1 EN, 2 RU */
    LW_PAUSE=15,    /* 1, 0, пусто — прочитать */
    LW_START=16,    /* HWND в десятичной записи, уведомление WM_APP+43 */
    LW_STOP=17, LW_LEGACY=18, LW_UI_LANGUAGE=19 /* SYSTEM, RU, EN */
};
__declspec(dllimport) uint32_t __cdecl lw_abi(void);
__declspec(dllimport) char* __cdecl lw_call(uint32_t op, const char* data);
__declspec(dllimport) void __cdecl lw_free(char* result);
#ifdef __cplusplus
}
#endif
