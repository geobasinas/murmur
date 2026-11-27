using System.Text.Json.Serialization;

namespace Murmur.Core;

[Flags]
public enum ModifierKeys
{
    None = 0,
    Ctrl = 1,
    Alt = 2,
    Shift = 4,
    Win = 8,
}

public record Shortcut(ModifierKeys Modifiers, int Key)
{
    public static Shortcut Default { get; } = new(ModifierKeys.Ctrl | ModifierKeys.Win, 0);

    [JsonIgnore]
    public bool IsValid
    {
        get
        {
            if (Key == Native.VK_ESCAPE) return false;
            if (Modifiers != ModifierKeys.None) return true;
            return Key is >= 0x70 and <= 0x87; // F1-F24 alone
        }
    }

    static readonly Dictionary<int, string> KeyNames = new()
    {
        [0x20] = "Space", [0x0D] = "Enter", [0x09] = "Tab", [0x2C] = "PrintScreen",
        [0x2D] = "Insert", [0x2E] = "Delete", [0x24] = "Home", [0x23] = "End",
        [0x21] = "PageUp", [0x22] = "PageDown", [0x25] = "Left", [0x26] = "Up",
        [0x27] = "Right", [0x28] = "Down", [0x08] = "Backspace",
        [0xBA] = ";", [0xBB] = "=", [0xBC] = ",", [0xBD] = "-", [0xBE] = ".",
        [0xBF] = "/", [0xC0] = "`", [0xDB] = "[", [0xDC] = "\\", [0xDD] = "]",
        [0xDE] = "'", [0x13] = "Pause", [0x14] = "CapsLock", [0x90] = "NumLock",
        [0x91] = "ScrollLock",
    };

    static string KeyName(int vk)
    {
        if (vk is >= 0x70 and <= 0x87) return $"F{vk - 0x6F}";            // F1-F24
        if (vk is >= 0x41 and <= 0x5A) return ((char)vk).ToString();      // A-Z
        if (vk is >= 0x30 and <= 0x39) return ((char)vk).ToString();      // 0-9
        if (vk is >= 0x60 and <= 0x69) return $"Num{vk - 0x60}";          // numpad
        if (KeyNames.TryGetValue(vk, out var n)) return n;
        return $"Key 0x{vk:X2}";
    }

    [JsonIgnore]
    public string[] Parts
    {
        get
        {
            var parts = new List<string>();
            if (Modifiers.HasFlag(ModifierKeys.Ctrl)) parts.Add("Ctrl");
            if (Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
            if (Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
            if (Modifiers.HasFlag(ModifierKeys.Win)) parts.Add("Win");
            if (Key != 0) parts.Add(KeyName(Key));
            return parts.ToArray();
        }
    }

    public override string ToString() => string.Join(" + ", Parts);
}
