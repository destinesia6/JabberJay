using System.Runtime.InteropServices;
using Windows.System;

namespace JabberJay.Platforms.Windows;

internal static class WindowsHotkeyHelper
{
  private const int VK_SHIFT = 0x10;
  private const int VK_CONTROL = 0x11;
  private const int VK_MENU = 0x12;
  private const int VK_LSHIFT = 0xA0;
  private const int VK_RSHIFT = 0xA1;
  private const int VK_LCONTROL = 0xA2;
  private const int VK_RCONTROL = 0xA3;
  private const int VK_LMENU = 0xA4;
  private const int VK_RMENU = 0xA5;

  private static readonly string?[] KeyNameCache = new string?[256];

  public static string GetKeyName(VirtualKey key)
  {
    uint code = (uint)key;
    if (code < (uint)KeyNameCache.Length)
    {
      return KeyNameCache[code] ??= key.ToString();
    }

    return key.ToString();
  }

  public static bool IsIgnoredKey(VirtualKey key) =>
    key is VirtualKey.None or VirtualKey.LeftWindows or VirtualKey.RightWindows;

  public static bool IsModifierKey(VirtualKey key) =>
    key is VirtualKey.Control
      or VirtualKey.LeftControl
      or VirtualKey.RightControl
      or VirtualKey.Shift
      or VirtualKey.LeftShift
      or VirtualKey.RightShift
      or VirtualKey.Menu
      or VirtualKey.LeftMenu
      or VirtualKey.RightMenu;

  public static (bool Ctrl, bool Alt, bool Shift) GetHeldModifiers(bool altHint = false)
  {
    bool ctrl = IsKeyDown(VK_CONTROL) || IsKeyDown(VK_LCONTROL) || IsKeyDown(VK_RCONTROL);
    bool alt = altHint || IsKeyDown(VK_MENU) || IsKeyDown(VK_LMENU) || IsKeyDown(VK_RMENU);
    bool shift = IsKeyDown(VK_SHIFT) || IsKeyDown(VK_LSHIFT) || IsKeyDown(VK_RSHIFT);
    return (ctrl, alt, shift);
  }

  public static bool HasOtherModifierHeld(VirtualKey modifierKey, bool ctrl, bool alt, bool shift) =>
    modifierKey switch
    {
      VirtualKey.Control or VirtualKey.LeftControl or VirtualKey.RightControl => alt || shift,
      VirtualKey.Menu or VirtualKey.LeftMenu or VirtualKey.RightMenu => ctrl || shift,
      VirtualKey.Shift or VirtualKey.LeftShift or VirtualKey.RightShift => ctrl || alt,
      _ => ctrl || alt || shift
    };

  public static VirtualKey ResolveExactModifierKey(VirtualKey key, bool isExtendedKey) =>
    key switch
    {
      VirtualKey.Control => isExtendedKey || (IsKeyDown(VK_RCONTROL) && !IsKeyDown(VK_LCONTROL))
        ? VirtualKey.RightControl
        : VirtualKey.LeftControl,
      VirtualKey.Menu => isExtendedKey || (IsKeyDown(VK_RMENU) && !IsKeyDown(VK_LMENU))
        ? VirtualKey.RightMenu
        : VirtualKey.LeftMenu,
      VirtualKey.Shift => IsKeyDown(VK_RSHIFT) && !IsKeyDown(VK_LSHIFT)
        ? VirtualKey.RightShift
        : VirtualKey.LeftShift,
      _ => key
    };

  public static bool IsKeyDown(int vKey) => (GetAsyncKeyState(vKey) & 0x8000) != 0;

  [DllImport("user32.dll")]
  private static extern short GetAsyncKeyState(int vKey);
}
