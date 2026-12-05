namespace JabberJay.Models;

public class AudioOutputDevice
{
  public int DeviceNumber { get; init; }
  public string ProductName { get; init; } = string.Empty;

  public override string ToString() => ProductName;
}
