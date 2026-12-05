namespace JabberJay.Models;

public class AppConfig
{
  public int Port { get; set; }
  public string IpAddress { get; set; } = string.Empty;
  public bool ServerStarted { get; set; }
}
