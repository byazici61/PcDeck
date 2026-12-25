using System.Runtime.InteropServices;

namespace PcDeck;

/// <summary>Klavye kısayollarını (örn. "ctrl+shift+m") Windows'a gönderir.</summary>
public static class InputSender
{
    static readonly Dictionary<string, ushort> Named = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ctrl"] = 0x11, ["control"] = 0x11, ["shift"] = 0x10, ["alt"] = 0x12,
        ["win"] = 0x5B, ["windows"] = 0x5B, ["super"] = 0x5B,
        ["enter"] = 0x0D, ["return"] = 0x0D, ["esc"] = 0x1B, ["escape"] = 0x1B, ["tab"] = 0x09,
        ["space"] = 0x20, ["backspace"] = 0x08, ["delete"] = 0x2E, ["del"] = 0x2E,
        ["insert"] = 0x2D, ["ins"] = 0x2D, ["home"] = 0x24, ["end"] = 0x23,
        ["pageup"] = 0x21, ["pgup"] = 0x21, ["pagedown"] = 0x22, ["pgdn"] = 0x22,
        ["up"] = 0x26, ["down"] = 0x28, ["left"] = 0x25, ["right"] = 0x27,
        ["printscreen"] = 0x2C, ["prtsc"] = 0x2C, ["pause"] = 0x13, ["capslock"] = 0x14,
        ["numlock"] = 0x90, ["scrolllock"] = 0x91, ["menu"] = 0x5D, ["apps"] = 0x5D,
        ["volumeup"] = 0xAF, ["volumedown"] = 0xAE, ["volumemute"] = 0xAD, ["mute"] = 0xAD,
        ["playpause"] = 0xB3, ["next"] = 0xB0, ["prev"] = 0xB1, ["previous"] = 0xB1, ["stop"] = 0xB2,
        ["plus"] = 0xBB, ["minus"] = 0xBD, ["comma"] = 0xBC, ["period"] = 0xBE,
        ["num0"] = 0x60, ["num1"] = 0x61, ["num2"] = 0x62, ["num3"] = 0x63, ["num4"] = 0x64,
        ["num5"] = 0x65, ["num6"] = 0x66, ["num7"] = 0x67, ["num8"] = 0x68, ["num9"] = 0x69,
    };

    static readonly HashSet<ushort> Extended = new()
    {
        0x2D, 0x2E, 0x24, 0x23, 0x21, 0x22, 0x26, 0x28, 0x25, 0x27, 0x5B, 0x5D, 0x2C, 0x90,
        0xAF, 0xAE, 0xAD, 0xB3, 0xB0, 0xB1, 0xB2,
    };

    static ushort? Parse(string key)
    {
        key = key.Trim();
        if (Named.TryGetValue(key, out var vk)) return vk;
        if (key.Length == 1)
        {
            char c = char.ToUpperInvariant(key[0]);
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9') return c;
        }
        if (key.Length >= 2 && (key[0] == 'f' || key[0] == 'F') && int.TryParse(key[1..], out int n) && n is >= 1 and <= 24)
            return (ushort)(0x70 + n - 1);
        return null;
    }

    /// <summary>Kombinasyonu doğrular; hatalıysa açıklama döner.</summary>
    public static string? Validate(string combo)
    {
        var parts = combo.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return "Tuş kombinasyonu boş";
        foreach (var p in parts)
            if (Parse(p) == null) return $"Bilinmeyen tuş: {p}";
        return null;
    }

    public static void SendCombo(string combo)
    {
        var err = Validate(combo);
        if (err != null) throw new ArgumentException(err);
        var vks = combo.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => Parse(p)!.Value).ToList();
        var inputs = new List<Native.INPUT>();
        foreach (var vk in vks) inputs.Add(Key(vk, false));
        for (int i = vks.Count - 1; i >= 0; i--) inputs.Add(Key(vks[i], true));
        var arr = inputs.ToArray();
        Native.SendInput((uint)arr.Length, arr, Marshal.SizeOf<Native.INPUT>());
    }

    public static void SendMediaKey(string action)
    {
        string? key = action switch
        {
            "playpause" => "playpause",
            "next" => "next",
            "prev" => "prev",
            "stop" => "stop",
            _ => null,
        };
        if (key != null) SendCombo(key);
    }

    static Native.INPUT Key(ushort vk, bool up)
    {
        uint flags = up ? Native.KEYEVENTF_KEYUP : 0;
        if (Extended.Contains(vk)) flags |= Native.KEYEVENTF_EXTENDEDKEY;
        return new Native.INPUT
        {
            type = Native.INPUT_KEYBOARD,
            U = new Native.InputUnion { ki = new Native.KEYBDINPUT { wVk = vk, dwFlags = flags } }
        };
    }
}
