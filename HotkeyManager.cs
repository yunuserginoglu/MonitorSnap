using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Input;

namespace MonitorSnap;

public sealed class HotkeyManager : IDisposable
{
    public const string MessageWindowTitle = "MonitorSnapHotkeySink";
    public const string ShowWindowMessageName = "MonitorSnap_ShowWindow_Msg";

    private sealed class MessageWindow : NativeWindow, IDisposable
    {
        private readonly Action<int> _onHotkey;
        private readonly Action? _onShowWindow;
        private readonly uint _showWindowMsg;

        public MessageWindow(Action<int> onHotkey, Action? onShowWindow, uint showWindowMsg)
        {
            _onHotkey = onHotkey;
            _onShowWindow = onShowWindow;
            _showWindowMsg = showWindowMsg;

            CreateHandle(new CreateParams
            {
                Caption = MessageWindowTitle
            });

            if (Handle != IntPtr.Zero && _showWindowMsg != 0)
            {
                NativeMethods.ChangeWindowMessageFilterEx(
                    Handle,
                    _showWindowMsg,
                    NativeMethods.MSGFLT_ALLOW,
                    IntPtr.Zero);
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_HOTKEY)
            {
                _onHotkey(m.WParam.ToInt32());
                return;
            }

            if (_showWindowMsg != 0 && m.Msg == (int)_showWindowMsg)
            {
                _onShowWindow?.Invoke();
                return;
            }

            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (Handle != IntPtr.Zero)
            {
                DestroyHandle();
            }
        }
    }

    private readonly MessageWindow _window;
    private readonly Dictionary<int, Action> _callbacks = [];
    private int _nextId = 1;
    private bool _disposed;

    public bool IsSuspended { get; private set; }
    public uint ShowWindowMessageId { get; }

    public HotkeyManager(Action? onShowWindowRequested = null)
    {
        ShowWindowMessageId = NativeMethods.RegisterWindowMessageW(ShowWindowMessageName);
        _window = new MessageWindow(OnHotkeyPressed, onShowWindowRequested, ShowWindowMessageId);
    }

    public void Suspend() => IsSuspended = true;

    public void Resume() => IsSuspended = false;

    public bool Register(string hotkeyText, Action callback, out string? error)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(callback);

        if (!TryParseHotkey(hotkeyText, out uint modifiers, out uint virtualKey, out string parseError))
        {
            error = parseError;
            return false;
        }

        int id = _nextId++;
        uint effectiveModifiers = modifiers | NativeMethods.MOD_NOREPEAT;

        if (!NativeMethods.RegisterHotKey(_window.Handle, id, effectiveModifiers, virtualKey))
        {
            int win32Error = Marshal.GetLastWin32Error();
            error = $"'{hotkeyText}' kısayolu kaydedilemedi (Win32 hata {win32Error}). Başka bir uygulama bu kısayolu kullanıyor olabilir.";
            return false;
        }

        _callbacks[id] = callback;
        error = null;
        return true;
    }

    public void UnregisterAll()
    {
        foreach (int id in _callbacks.Keys.ToList())
        {
            if (_window.Handle != IntPtr.Zero)
            {
                NativeMethods.UnregisterHotKey(_window.Handle, id);
            }
        }

        _callbacks.Clear();
        _nextId = 1;
    }

    private void OnHotkeyPressed(int id)
    {
        if (IsSuspended)
        {
            return;
        }

        if (_callbacks.TryGetValue(id, out Action? callback))
        {
            callback();
        }
    }

    public static string GetKeyDisplayLabel(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return string.Empty;
        }

        string upper = token.Trim().ToUpperInvariant();
        if (upper is "ALT" or "CTRL" or "CONTROL" or "SHIFT" or "WIN" or "WINDOWS" or "SUPER" or "META")
        {
            return upper switch
            {
                "CONTROL" => "Ctrl",
                "WINDOWS" or "SUPER" or "META" => "Win",
                _ => char.ToUpperInvariant(upper[0]) + upper[1..].ToLowerInvariant()
            };
        }

        if (upper.StartsWith("NUMPAD", StringComparison.Ordinal) && upper.Length == 7)
        {
            return $"Num {upper[6]}";
        }

        if (upper is "BACKTICK" or "GRAVE" or "TILDE" or "OEM3" or "OEMTILDE"
            or "OEM4" or "OEMOPENBRACKETS" or "OEM6" or "OEMCLOSEBRACKETS"
            or "OEM1" or "OEMSEMICOLON" or "SEMICOLON"
            or "OEM7" or "OEMQUOTES" or "QUOTE"
            or "OEM5" or "OEMPIPE" or "BACKSLASH"
            or "OEM2" or "OEMQUESTION" or "SLASH"
            or "OEMCOMMA" or "COMMA" or "OEMPERIOD" or "PERIOD"
            or "OEMMINUS" or "MINUS" or "OEMPLUS" or "EQUALS")
        {
            if (TryParseVirtualKey(token, out uint vk))
            {
                uint mapped = NativeMethods.MapVirtualKeyW(vk, NativeMethods.MAPVK_VK_TO_CHAR);
                char ch = (char)(mapped & 0xFFFF);
                if (ch > 0 && !char.IsControl(ch) && !char.IsWhiteSpace(ch))
                {
                    return char.ToUpper(ch, CultureInfo.CurrentCulture).ToString();
                }
            }
        }

        return token.Trim();
    }

    public static bool TryFormatFromWpfKey(ModifierKeys modifiers, Key key, out string formatted)
    {
        formatted = string.Empty;

        if (key is Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift
            or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.System)
        {
            return false;
        }

        var parts = new List<string>(5);
        if ((modifiers & ModifierKeys.Control) != 0) parts.Add("Ctrl");
        if ((modifiers & ModifierKeys.Shift) != 0) parts.Add("Shift");
        if ((modifiers & ModifierKeys.Alt) != 0) parts.Add("Alt");
        if ((modifiers & ModifierKeys.Windows) != 0) parts.Add("Win");

        if (parts.Count == 0)
        {
            return false;
        }

        string? keyName = MapWpfKeyToToken(key);
        if (keyName is null)
        {
            return false;
        }

        parts.Add(keyName);
        formatted = string.Join('+', parts);
        return TryParseHotkey(formatted, out _, out _, out _);
    }

    private static string? MapWpfKeyToToken(Key key)
    {
        if (key is >= Key.A and <= Key.Z)
        {
            return ((char)('A' + (key - Key.A))).ToString();
        }

        if (key is >= Key.D0 and <= Key.D9)
        {
            return ((char)('0' + (key - Key.D0))).ToString();
        }

        if (key is >= Key.NumPad0 and <= Key.NumPad9)
        {
            return $"NumPad{key - Key.NumPad0}";
        }

        if (key is >= Key.F1 and <= Key.F24)
        {
            return $"F{1 + (key - Key.F1)}";
        }

        return key switch
        {
            Key.Space => "Space",
            Key.Tab => "Tab",
            Key.Enter => "Enter",
            Key.Escape => "Esc",
            Key.Back => "Backspace",
            Key.Insert => "Insert",
            Key.Delete => "Delete",
            Key.Home => "Home",
            Key.End => "End",
            Key.PageUp => "PageUp",
            Key.PageDown => "PageDown",
            Key.Left => "Left",
            Key.Up => "Up",
            Key.Right => "Right",
            Key.Down => "Down",
            Key.Oem3 => "Backtick",
            Key.OemMinus => "Minus",
            Key.OemPlus => "Equals",
            Key.OemOpenBrackets => "Oem4",
            Key.Oem6 => "Oem6",
            Key.Oem5 => "Backslash",
            Key.Oem1 => "Semicolon",
            Key.Oem7 => "Quote",
            Key.OemComma => "Comma",
            Key.OemPeriod => "Period",
            Key.OemQuestion => "Slash",
            _ => null
        };
    }

    public static bool TryParseHotkey(string input, out uint modifiers, out uint virtualKey, out string error)
    {
        modifiers = 0;
        virtualKey = 0;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(input))
        {
            error = "Kısayol tanımı boş olamaz.";
            return false;
        }

        string[] parts = input.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            error = $"'{input}' geçersiz: en az bir modifier (Alt, Ctrl, Shift, Win) ve bir tuş gerekir.";
            return false;
        }

        string? keyToken = null;

        foreach (string rawPart in parts)
        {
            string token = rawPart.Trim();
            switch (token.ToUpperInvariant())
            {
                case "ALT":
                    modifiers |= NativeMethods.MOD_ALT;
                    break;
                case "CTRL":
                case "CONTROL":
                    modifiers |= NativeMethods.MOD_CONTROL;
                    break;
                case "SHIFT":
                    modifiers |= NativeMethods.MOD_SHIFT;
                    break;
                case "WIN":
                case "WINDOWS":
                case "SUPER":
                case "META":
                    modifiers |= NativeMethods.MOD_WIN;
                    break;
                default:
                    if (keyToken is not null)
                    {
                        error = $"'{input}' geçersiz: birden fazla ana tuş belirtildi ('{keyToken}' ve '{token}').";
                        return false;
                    }

                    keyToken = token;
                    break;
            }
        }

        if (modifiers == 0)
        {
            error = $"'{input}' geçersiz: en az bir modifier tuşu (Alt, Ctrl, Shift, Win) gerekir.";
            return false;
        }

        if (keyToken is null)
        {
            error = $"'{input}' geçersiz: modifier dışında bir ana tuş belirtilmedi.";
            return false;
        }

        if (!TryParseVirtualKey(keyToken, out virtualKey))
        {
            error = $"'{keyToken}' tanınmayan bir tuş adı.";
            return false;
        }

        return true;
    }

    private static bool TryParseVirtualKey(string token, out uint virtualKey)
    {
        virtualKey = 0;

        if (token.Length == 1)
        {
            char ch = char.ToUpperInvariant(token[0]);
            if (ch is >= 'A' and <= 'Z' or >= '0' and <= '9')
            {
                virtualKey = ch;
                return true;
            }

            switch (ch)
            {
                case '`':
                case '~':
                    virtualKey = 0xC0;
                    return true;
                case '-':
                case '_':
                    virtualKey = 0xBD;
                    return true;
                case '=':
                    virtualKey = 0xBB;
                    return true;
                case '[':
                    virtualKey = 0xDB;
                    return true;
                case ']':
                    virtualKey = 0xDD;
                    return true;
                case '\\':
                    virtualKey = 0xDC;
                    return true;
                case ';':
                    virtualKey = 0xBA;
                    return true;
                case '\'':
                    virtualKey = 0xDE;
                    return true;
                case ',':
                    virtualKey = 0xBC;
                    return true;
                case '.':
                    virtualKey = 0xBE;
                    return true;
                case '/':
                    virtualKey = 0xBF;
                    return true;
            }
        }

        if (token.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
            uint.TryParse(token[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint hexVk) &&
            hexVk is >= 0x01 and <= 0xFE)
        {
            virtualKey = hexVk;
            return true;
        }

        string upper = token.ToUpperInvariant();
        if (upper.StartsWith("NUMPAD", StringComparison.Ordinal) &&
            int.TryParse(upper[6..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int numPad) &&
            numPad is >= 0 and <= 9)
        {
            virtualKey = (uint)(0x60 + numPad);
            return true;
        }

        if (upper.StartsWith('F') &&
            int.TryParse(upper[1..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int fNum) &&
            fNum is >= 1 and <= 24)
        {
            virtualKey = (uint)(0x70 + (fNum - 1));
            return true;
        }

        switch (upper)
        {
            case "SPACE":
                virtualKey = 0x20;
                return true;
            case "TAB":
                virtualKey = 0x09;
                return true;
            case "ENTER":
            case "RETURN":
                virtualKey = 0x0D;
                return true;
            case "ESC":
            case "ESCAPE":
                virtualKey = 0x1B;
                return true;
            case "BACK":
            case "BACKSPACE":
                virtualKey = 0x08;
                return true;
            case "INSERT":
            case "INS":
                virtualKey = 0x2D;
                return true;
            case "DELETE":
            case "DEL":
                virtualKey = 0x2E;
                return true;
            case "HOME":
                virtualKey = 0x24;
                return true;
            case "END":
                virtualKey = 0x23;
                return true;
            case "PAGEUP":
            case "PGUP":
                virtualKey = 0x21;
                return true;
            case "PAGEDOWN":
            case "PGDN":
                virtualKey = 0x22;
                return true;
            case "LEFT":
                virtualKey = 0x25;
                return true;
            case "UP":
                virtualKey = 0x26;
                return true;
            case "RIGHT":
                virtualKey = 0x27;
                return true;
            case "DOWN":
                virtualKey = 0x28;
                return true;
            case "BACKTICK":
            case "GRAVE":
            case "TILDE":
            case "OEM3":
            case "OEMTILDE":
                virtualKey = 0xC0;
                return true;
            case "OEMMINUS":
            case "MINUS":
                virtualKey = 0xBD;
                return true;
            case "OEMPLUS":
            case "PLUS":
            case "EQUALS":
                virtualKey = 0xBB;
                return true;
            case "OEMOPENBRACKETS":
            case "OEM4":
                virtualKey = 0xDB;
                return true;
            case "OEMCLOSEBRACKETS":
            case "OEM6":
                virtualKey = 0xDD;
                return true;
            case "OEMPIPE":
            case "OEM5":
            case "BACKSLASH":
                virtualKey = 0xDC;
                return true;
            case "OEMSEMICOLON":
            case "OEM1":
            case "SEMICOLON":
                virtualKey = 0xBA;
                return true;
            case "OEMQUOTES":
            case "OEM7":
            case "QUOTE":
                virtualKey = 0xDE;
                return true;
            case "OEMCOMMA":
            case "COMMA":
                virtualKey = 0xBC;
                return true;
            case "OEMPERIOD":
            case "PERIOD":
                virtualKey = 0xBE;
                return true;
            case "OEMQUESTION":
            case "OEM2":
            case "SLASH":
                virtualKey = 0xBF;
                return true;
            default:
                return false;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        UnregisterAll();
        _window.Dispose();
    }
}
