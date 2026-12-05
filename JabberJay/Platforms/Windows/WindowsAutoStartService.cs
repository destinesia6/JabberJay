using JabberJay.Services;

namespace JabberJay.Platforms.Windows;

public class WindowsAutoStartService : IAutoStartService
{
  public bool IsSupported => true;
  public bool GetAutoStart() => AutoStartService.GetAutoStart();
  public void SetAutoStart(bool enabled) => AutoStartService.SetAutoStart(enabled);
}
