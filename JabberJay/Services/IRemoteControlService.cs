namespace JabberJay.Services;

public interface IRemoteControlService
{
  bool IsServerSupported { get; }
  bool IsClientSupported { get; }
  string GetLocalIpAddress();
  Task<string> StartServerAsync(int port, Func<List<string>> getSounds, Action<string> onPlaySound, Action onStopSound);
  void StopServer();
  Task<bool> ConnectClientAsync(string ipAddress, int port);
  Task<List<string>?> GetRemoteSoundsAsync();
  Task<bool> SendRemoteCommandAsync(string command);
  void DisconnectClient();
}
