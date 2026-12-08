using JabberJay.Services;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Application = Microsoft.Maui.Controls.Application;
using KeyEventArgs = JabberJay.Services.KeyEventArgs;

namespace JabberJay.Platforms.Windows;

public class KeyboardListenerWinUI : IKeyboardListener
{
  public event EventHandler<KeyEventArgs>? KeyDown;
  private InputKeyboardSource? _keyboardSource;
  private AppWindow? _appWindow;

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
            }
          }
        }
      }
    }
  }

  public void StopListening()
  {
    if (_keyboardSource != null)
    {
      _keyboardSource.KeyDown -= KeyboardSource_KeyDown;
      _keyboardSource = null;
    }
    _appWindow = null;
  }

  private void KeyboardSource_KeyDown(InputKeyboardSource sender, Microsoft.UI.Input.KeyEventArgs args)
  {
    KeyDown?.Invoke(this, new KeyEventArgs { KeyCode = args.VirtualKey.ToString() });
  }
}
