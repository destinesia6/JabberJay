using JabberJay.Services;
using Windows.System;
using KeyEventArgs = JabberJay.Services.KeyEventArgs;

namespace JabberJay.Platforms.Windows;

public class WindowsHotkeyService : IHotkeyService, IDisposable
{
  private static readonly string?[] KeyNameCache = new string?[256];

  private readonly IKeyboardListener _keyboardListener;
  private GlobalKeyboardListener? _globalKeyboardListener;

  public bool IsSupported => true;

  public event EventHandler<string>? GlobalKeyPressed;
  public event EventHandler<string>? CapturedKeyPressed;

  public WindowsHotkeyService(IKeyboardListener keyboardListener)
  {
    _keyboardListener = keyboardListener;
    _keyboardListener.KeyDown += OnCaptureKeyDown;
  }

  public void StartGlobalHook()
  {
    if (_globalKeyboardListener != null)
    {
      return;
    }

    _globalKeyboardListener = new GlobalKeyboardListener(key => GlobalKeyPressed?.Invoke(this, GetKeyName(key)));
  }

  public void StopGlobalHook()
  {
    if (_globalKeyboardListener != null)
    {
      _globalKeyboardListener.Dispose();
      _globalKeyboardListener = null;
    }
  }

  public void BeginKeyCapture()
  {
    StopGlobalHook();
    _keyboardListener.StopListening();
    _keyboardListener.StartListening();
  }

  public void CancelKeyCapture()
  {
    _keyboardListener.StopListening();
  }

  private void OnCaptureKeyDown(object? sender, KeyEventArgs e)
  {
    if (!string.IsNullOrEmpty(e.KeyCode))
    {
      CapturedKeyPressed?.Invoke(this, e.KeyCode);
    }
  }

  private static string GetKeyName(VirtualKey key)
  {
    uint code = (uint)key;
    if (code < (uint)KeyNameCache.Length)
    {
      return KeyNameCache[code] ??= key.ToString();
    }

    return key.ToString();
  }

  public void Dispose()
  {
    StopGlobalHook();
    CancelKeyCapture();
    _keyboardListener.KeyDown -= OnCaptureKeyDown;
    GC.SuppressFinalize(this);
  }
}
