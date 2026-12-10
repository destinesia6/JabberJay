namespace JabberJay.Models;

public class AppConfig
{
  public int Port { get; set; }
  public string IpAddress { get; set; } = string.Empty;
  public bool ServerStarted { get; set; }
  public int MasterVolume { get; set; } = 100;
  public bool CutPreviousOnPlay { get; set; }
  public string Theme { get; set; } = "System";
  public bool HideFirewallGuide { get; set; }
}
