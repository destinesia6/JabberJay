using JabberJay.Helpers;
using JabberJay.Services;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Windows.System;
using Application = Microsoft.Maui.Controls.Application;
using KeyEventArgs = JabberJay.Services.KeyEventArgs;

namespace JabberJay.Platforms.Windows;

public class KeyboardListenerWinUI : IKeyboardListener
{
  public event EventHandler<KeyEventArgs>? KeyDown;
  private InputKeyboardSource? _keyboardSource;
  private AppWindow? _appWindow;
  private VirtualKey? _standaloneModifierCandidate;
  private bool _hadNonModifierInChord;

  public void StartListening()
  {
    StopListening();
    if (Application.Current != null && Application.Current.Windows.Count > 0)
    {
      Window window = Application.Current.Windows[0];
      if (window.Handler?.PlatformView is MauiWinUIWindow mauiWinUIWindow)
      {
        _appWindow = AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(mauiWinUIWindow.WindowHandle));
        if (_appWindow != null)
        {
          Microsoft.UI.Content.ContentIsland? contentIsland = mauiWinUIWindow.Content?.XamlRoot?.ContentIsland;
          if (contentIsland != null)
          {
            _keyboardSource = InputKeyboardSource.GetForIsland(contentIsland);
            if (_keyboardSource != null)
            {
              _keyboardSource.KeyDown += KeyboardSource_KeyDown;
              _keyboardSource.SystemKeyDown += KeyboardSource_KeyDown;
              _keyboardSource.KeyUp += KeyboardSource_KeyUp;
              _keyboardSource.SystemKeyUp += KeyboardSource_KeyUp;
            }
          }
        }
      }
    }
  }

  public void StopListening()
  {
    _standaloneModifierCandidate = null;
    _hadNonModifierInChord = false;

    if (_keyboardSource != null)
    {
      _keyboardSource.KeyDown -= KeyboardSource_KeyDown;
      _keyboardSource.SystemKeyDown -= KeyboardSource_KeyDown;
      _keyboardSource.KeyUp -= KeyboardSource_KeyUp;
      _keyboardSource.SystemKeyUp -= KeyboardSource_KeyUp;
      _keyboardSource = null;
    }
    _appWindow = null;
  }

  private void KeyboardSource_KeyDown(InputKeyboardSource sender, Microsoft.UI.Input.KeyEventArgs args)
  {
    VirtualKey key = args.VirtualKey;
    if (WindowsHotkeyHelper.IsIgnoredKey(key))
    {
      return;
    }

    args.Handled = true;

    if (WindowsHotkeyHelper.IsModifierKey(key))
    {
      if (args.KeyStatus.WasKeyDown)
      {
        return;
      }

      VirtualKey exactMod = WindowsHotkeyHelper.ResolveExactModifierKey(key, args.KeyStatus.IsExtendedKey);
      (bool ctrl, bool alt, bool shift) = WindowsHotkeyHelper.GetHeldModifiers(args.KeyStatus.IsMenuKeyDown);
      bool otherHeld = WindowsHotkeyHelper.HasOtherModifierHeld(exactMod, ctrl, alt, shift);

      if (!otherHeld && _standaloneModifierCandidate == null && !_hadNonModifierInChord)
      {
        _standaloneModifierCandidate = exactMod;
      }
      else
      {
        _standaloneModifierCandidate = null;
      }

      return;
    }

    _standaloneModifierCandidate = null;
    _hadNonModifierInChord = true;

    (bool ctrlDown, bool altDown, bool shiftDown) = WindowsHotkeyHelper.GetHeldModifiers(args.KeyStatus.IsMenuKeyDown);
    string combo = HotkeyHelper.FormatCanonical(ctrlDown, altDown, shiftDown, WindowsHotkeyHelper.GetKeyName(key));
    KeyDown?.Invoke(this, new KeyEventArgs { KeyCode = combo });
  }

  private void KeyboardSource_KeyUp(InputKeyboardSource sender, Microsoft.UI.Input.KeyEventArgs args)
  {
    VirtualKey key = args.VirtualKey;
    if (!WindowsHotkeyHelper.IsModifierKey(key))
    {
      return;
    }

    args.Handled = true;
    VirtualKey exactMod = WindowsHotkeyHelper.ResolveExactModifierKey(key, args.KeyStatus.IsExtendedKey);
    if (_standaloneModifierCandidate == exactMod && !_hadNonModifierInChord)
    {
      _standaloneModifierCandidate = null;
      KeyDown?.Invoke(this, new KeyEventArgs { KeyCode = WindowsHotkeyHelper.GetKeyName(exactMod) });
      return;
    }

    (bool ctrl, bool alt, bool shift) = WindowsHotkeyHelper.GetHeldModifiers();
    if (!ctrl && !alt && !shift)
    {
      _standaloneModifierCandidate = null;
      _hadNonModifierInChord = false;
    }
  }
}
