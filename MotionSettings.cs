namespace LangWindow;

// Единый набор коэффициентов. Периоды и длительности в миллисекундах.
internal readonly record struct MotionSettings(bool Enabled, float Damping, int Period,
    float Hover, float Down, float CardHover, float CardDown, int Enter, int Exit, int Travel)
{
    internal static MotionSettings For(string preference, bool allowed) =>
        !allowed || preference == "OFF" ? new(false, 1, 1, 1, 1, 1, 1, 0, 0, 0) :
        preference == "MAX" ? new(true, .48f, 245, 1.046f, .928f, 1.012f, .98f, 285, 155, 23)
                            : new(true, .72f, 186, 1.022f, .957f, 1.006f, .99f, 180, 95, 12);
}
