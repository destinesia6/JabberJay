using JabberJay.Services;

namespace JabberJay.Platforms.Android;

public class AndroidRemoteControlService : IRemoteControlService, IDisposable
{
  private readonly SoundboardClient _client = new();

  public bool IsServerSupported => false;
  public bool IsClientSupported => true;

  public string GetLocalIpAddress() => "Not Found";

  public Task<string> StartServerAsync(int port, Func<List<string>> getSounds, Action<string> onPlaySound, Action onStopSound) =>
    Task.FromResult(string.Empty);

  public void StopServer()
  {
  }

  public Task<bool> ConnectClientAsync(string ipAddress, int port) => _client.ConnectAsync(ipAddress, port);

  public Task<List<string>?> GetRemoteSoundsAsync() => _client.UpdateSoundListAsync();

  public Task<bool> SendRemoteCommandAsync(string command) => _client.SendCommandAsync(command);

  public void DisconnectClient() => _client.Disconnect();

  public void Dispose()
  {
    _client.Dispose();
    GC.SuppressFinalize(this);
  }
}
