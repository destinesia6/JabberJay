namespace JabberJay.Services;

public interface IAutoStartService
{
  bool IsSupported { get; }
  bool GetAutoStart();
  void SetAutoStart(bool enabled);
}
