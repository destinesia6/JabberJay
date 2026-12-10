using JabberJay.Services;
using KeyEventArgs = JabberJay.Services.KeyEventArgs;

namespace JabberJay.Platforms.Windows;

public class WindowsHotkeyService : IHotkeyService, IDisposable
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
    if (_globalKeyboardListener != null)
    {
      return;
    }

    _globalKeyboardListener = new GlobalKeyboardListener(combo => GlobalKeyPressed?.Invoke(this, combo));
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

  public void Dispose()
  {
    StopGlobalHook();
    CancelKeyCapture();
    _keyboardListener.KeyDown -= OnCaptureKeyDown;
    GC.SuppressFinalize(this);
  }
}
