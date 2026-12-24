using System.Runtime.InteropServices;

namespace PixToMe;

/// <summary>Registers one system-wide hotkey and raises <see cref="Pressed"/> when it is used.</summary>
internal sealed class HotkeyManager : NativeWindow, IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const int HotkeyId = 0x5052;
    private const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_NOREPEAT = 0x4000;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private bool registered;

    public event Action? Pressed;

    public HotkeyManager() => CreateHandle(new CreateParams());

    /// <summary>Returns false when another app already owns this combination.</summary>
    public bool Register(Keys modifiers, Keys key)
    {
        Unregister();
        uint mods = MOD_NOREPEAT;
        if (modifiers.HasFlag(Keys.Alt)) mods |= MOD_ALT;
        if (modifiers.HasFlag(Keys.Control)) mods |= MOD_CONTROL;
        if (modifiers.HasFlag(Keys.Shift)) mods |= MOD_SHIFT;
        registered = RegisterHotKey(Handle, HotkeyId, mods, (uint)key);
        return registered;
    }

    public void Unregister()
    {
        if (!registered) return;
        UnregisterHotKey(Handle, HotkeyId);
        registered = false;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY && (int)m.WParam == HotkeyId)
            Pressed?.Invoke();
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        Unregister();
        DestroyHandle();
    }
}

internal static class HotkeyText
{
    public static string Format(Keys modifiers, Keys key)
    {
        var parts = new List<string>();
        if (modifiers.HasFlag(Keys.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(Keys.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(Keys.Shift)) parts.Add("Shift");
        if (key != Keys.None) parts.Add(KeyName(key));
        return string.Join(" + ", parts);
    }

    public static bool IsModifierKey(Keys key) =>
        key is Keys.ShiftKey or Keys.ControlKey or Keys.Menu or Keys.LWin or Keys.RWin
            or Keys.LShiftKey or Keys.RShiftKey or Keys.LControlKey or Keys.RControlKey or Keys.LMenu or Keys.RMenu;

    /// <summary>Keys that are fine as a hotkey on their own, without Ctrl/Alt/Shift.</summary>
    public static bool WorksAlone(Keys key) =>
        key is >= Keys.F1 and <= Keys.F24 or Keys.Pause or Keys.Scroll;

    private static string KeyName(Keys key) => key switch
    {
        >= Keys.D0 and <= Keys.D9 => ((char)('0' + (key - Keys.D0))).ToString(),
        >= Keys.NumPad0 and <= Keys.NumPad9 => "Num " + (key - Keys.NumPad0),
        Keys.Pause => "Pause",
        Keys.Scroll => "Scroll Lock",
        Keys.Oemtilde => "`",
        Keys.OemMinus => "-",
        Keys.Oemplus => "=",
        _ => key.ToString(),
    };
}
