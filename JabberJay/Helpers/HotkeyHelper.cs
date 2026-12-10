namespace JabberJay.Helpers;

public static class HotkeyHelper
{
  private static readonly Dictionary<string, string> DisplayNameMap = new(StringComparer.OrdinalIgnoreCase)
  {
    ["NumberPad0"] = "Num0",
    ["NumberPad1"] = "Num1",
    ["NumberPad2"] = "Num2",
    ["NumberPad3"] = "Num3",
    ["NumberPad4"] = "Num4",
    ["NumberPad5"] = "Num5",
    ["NumberPad6"] = "Num6",
    ["NumberPad7"] = "Num7",
    ["NumberPad8"] = "Num8",
    ["NumberPad9"] = "Num9",
    ["Number0"] = "0",
    ["Number1"] = "1",
    ["Number2"] = "2",
    ["Number3"] = "3",
    ["Number4"] = "4",
    ["Number5"] = "5",
    ["Number6"] = "6",
    ["Number7"] = "7",
    ["Number8"] = "8",
    ["Number9"] = "9",
    ["PageUp"] = "PgUp",
    ["PageDown"] = "PgDn",
    ["LeftControl"] = "LCtrl",
    ["RightControl"] = "RCtrl",
    ["Control"] = "Ctrl",
    ["LeftShift"] = "LShift",
    ["RightShift"] = "RShift",
    ["LeftMenu"] = "LAlt",
    ["RightMenu"] = "RAlt",
    ["Menu"] = "Alt",
    ["CapitalLock"] = "Caps",
    ["Escape"] = "Esc",
    ["Back"] = "Bksp",
    ["Delete"] = "Del",
    ["Insert"] = "Ins",
    ["Add"] = "Num+",
    ["Subtract"] = "Num-",
    ["Multiply"] = "Num*",
    ["Divide"] = "Num/",
    ["Decimal"] = "Num."
  };

  public static string FormatCanonical(bool ctrl, bool alt, bool shift, string keyName)
  {
    string trimmedKey = keyName.Trim();
    if (!ctrl && !alt && !shift)
    {
      return trimmedKey;
    }

    List<string> parts = new(4);
    if (ctrl) parts.Add("Ctrl");
    if (alt) parts.Add("Alt");
    if (shift) parts.Add("Shift");
    if (!string.IsNullOrEmpty(trimmedKey))
    {
      parts.Add(trimmedKey);
    }

    return string.Join("+", parts);
  }

  public static string NormalizeBinding(string? binding)
  {
    if (string.IsNullOrWhiteSpace(binding))
    {
      return string.Empty;
    }

    string trimmed = binding.Trim();
    if (!trimmed.Contains('+'))
    {
      return trimmed;
    }

    string[] tokens = trimmed.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    if (tokens.Length <= 1)
    {
      return tokens.Length == 1 ? tokens[0] : trimmed;
    }

    bool ctrl = false;
    bool alt = false;
    bool shift = false;
    string mainKey = tokens[^1];

    for (int i = 0; i < tokens.Length - 1; i++)
    {
      string token = tokens[i];
      if (token.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) ||
          token.Equals("Control", StringComparison.OrdinalIgnoreCase))
      {
        ctrl = true;
      }
      else if (token.Equals("Alt", StringComparison.OrdinalIgnoreCase) ||
               token.Equals("Menu", StringComparison.OrdinalIgnoreCase))
      {
        alt = true;
      }
      else if (token.Equals("Shift", StringComparison.OrdinalIgnoreCase))
      {
        shift = true;
      }
    }

    return FormatCanonical(ctrl, alt, shift, mainKey);
  }

  public static string FormatDisplay(string? binding)
  {
    string normalized = NormalizeBinding(binding);
    if (string.IsNullOrEmpty(normalized))
    {
      return string.Empty;
    }

    if (!normalized.Contains('+'))
    {
      return MapDisplayToken(normalized);
    }

    string[] tokens = normalized.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    for (int i = 0; i < tokens.Length; i++)
    {
      tokens[i] = MapDisplayToken(tokens[i]);
    }

    return string.Join("+", tokens);
  }

  private static string MapDisplayToken(string token) =>
    DisplayNameMap.TryGetValue(token, out string? mapped) ? mapped : token;
}
