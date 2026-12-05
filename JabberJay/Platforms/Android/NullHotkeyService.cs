using JabberJay.Services;

namespace JabberJay.Platforms.Android;

public class NullHotkeyService : IHotkeyService
{
  public bool IsSupported => false;

  public event EventHandler<string>? GlobalKeyPressed
  {
    add { }
    remove { }
  }

  public event EventHandler<string>? CapturedKeyPressed
  {
    add { }
    remove { }
  }

  public void StartGlobalHook()
  {
  }

  public void StopGlobalHook()
  {
  }

  public void BeginKeyCapture()
  {
  }

  public void CancelKeyCapture()
  {
  }
}
