using JabberJay.Services;

namespace JabberJay.Platforms.Android;

public class NullAutoStartService : IAutoStartService
{
  public bool IsSupported => false;
  public bool GetAutoStart() => false;
  public void SetAutoStart(bool enabled)
  {
  }
}
