namespace JabberJay.Services;

public interface IHotkeyService
{
  bool IsSupported { get; }
  event EventHandler<string>? GlobalKeyPressed;
  event EventHandler<string>? CapturedKeyPressed;
  void StartGlobalHook();
  void StopGlobalHook();
  void BeginKeyCapture();
  void CancelKeyCapture();
}
