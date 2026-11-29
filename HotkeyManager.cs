using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace SSSPen;

public sealed class HotkeyManager : IDisposable
{
    private readonly IntPtr _hwnd;
    private readonly HwndSource _source;
    private readonly Dictionary<int, Action> _actions = new();
    private int _nextId = 1;

    public HotkeyManager(Window window)
    {
        _hwnd = new WindowInteropHelper(window).EnsureHandle();
        _source = HwndSource.FromHwnd(_hwnd);
        _source.AddHook(WndProc);
    }

    public bool Register(string combo, Action action)
    {
        if (!TryParse(combo, out uint mods, out uint vk))
            return false;

        int id = _nextId++;
        if (!Native.RegisterHotKey(_hwnd, id, mods | Native.MOD_NOREPEAT, vk))
            return false;

        _actions[id] = action;
        return true;
    }

    public void UnregisterAll()
    {
        foreach (int id in _actions.Keys)
            Native.UnregisterHotKey(_hwnd, id);
        _actions.Clear();
    }

    public static bool TryParse(string combo, out uint mods, out uint vk)
    {
        mods = 0;
        vk = 0;
        if (string.IsNullOrWhiteSpace(combo))
            return false;

        foreach (string raw in combo.Split('+'))
        {
            string t = raw.Trim();
            switch (t.ToLowerInvariant())
            {
                case "ctrl": mods |= Native.MOD_CONTROL; break;
                case "alt": mods |= Native.MOD_ALT; break;
                case "shift": mods |= Native.MOD_SHIFT; break;
                case "win": mods |= Native.MOD_WIN; break;
                default:
                {
                    if (!HotkeyFormat.TryParseKey(t, out Key key))
                        return false;
                    int v = KeyInterop.VirtualKeyFromKey(key);
                    if (v == 0)
                        return false;
                    vk = (uint)v;
                    break;
                }
            }
        }
        return vk != 0;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (_actions.TryGetValue(id, out var action))
            {
                action();
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        UnregisterAll();
        _source.RemoveHook(WndProc);
    }
}

/// <summary>Как клавиши выглядят в настройках: "1" вместо "D1", "PrintScreen" вместо "Snapshot".</summary>
public static class HotkeyFormat
{
    public static string KeyName(Key key)
    {
        if (key == Key.Snapshot) return "PrintScreen";   // Snapshot и PrintScreen — одна и та же клавиша
        if (key >= Key.D0 && key <= Key.D9) return ((int)key - (int)Key.D0).ToString();
        if (key >= Key.NumPad0 && key <= Key.NumPad9) return "Num" + ((int)key - (int)Key.NumPad0);
        return key.ToString();
    }

    public static bool TryParseKey(string text, out Key key)
    {
        string t = text.Trim();
        if (t.Length == 1 && t[0] >= '0' && t[0] <= '9')
        {
            key = (Key)((int)Key.D0 + (t[0] - '0'));
            return true;
        }
        if (t.Length == 4 && t.StartsWith("Num", StringComparison.OrdinalIgnoreCase) && t[3] >= '0' && t[3] <= '9')
        {
            key = (Key)((int)Key.NumPad0 + (t[3] - '0'));
            return true;
        }
        return Enum.TryParse(t, true, out key);
    }

    /// <summary>Приводит строку к единому виду: Ctrl+Alt+Shift+Win+Клавиша ("Ctrl+Alt+D1" -> "Ctrl+Alt+1").</summary>
    public static string Normalize(string? combo)
    {
        if (string.IsNullOrWhiteSpace(combo)) return "";

        bool ctrl = false, alt = false, shift = false, win = false;
        Key? main = null;
        foreach (string raw in combo.Split('+'))
        {
            string t = raw.Trim();
            switch (t.ToLowerInvariant())
            {
                case "ctrl": ctrl = true; break;
                case "alt": alt = true; break;
                case "shift": shift = true; break;
                case "win": win = true; break;
                default:
                    if (!TryParseKey(t, out Key k)) return combo.Trim();
                    main = k;
                    break;
            }
        }
        if (main == null) return combo.Trim();

        var parts = new System.Collections.Generic.List<string>();
        if (ctrl) parts.Add("Ctrl");
        if (alt) parts.Add("Alt");
        if (shift) parts.Add("Shift");
        if (win) parts.Add("Win");
        parts.Add(KeyName(main.Value));
        return string.Join("+", parts);
    }
}
