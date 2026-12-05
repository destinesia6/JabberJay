using JabberJay.Services;
using KeyEventArgs = JabberJay.Services.KeyEventArgs;

namespace JabberJay.Platforms.Windows;

public class WindowsHotkeyService : IHotkeyService
{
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
    StopGlobalHook();
    _globalKeyboardListener = new GlobalKeyboardListener(key => GlobalKeyPressed?.Invoke(this, key.ToString()));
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
}
