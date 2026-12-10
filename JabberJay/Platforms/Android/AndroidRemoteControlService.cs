using JabberJay.Models;
using JabberJay.Services;

namespace JabberJay.Platforms.Android;

public class AndroidRemoteControlService : IRemoteControlService, IDisposable
{
  private readonly SoundboardClient _client = new();

  public bool IsServerSupported => false;
  public bool IsClientSupported => true;
  public bool IsLiveSyncActive => _client.IsLiveSyncActive;

  public event EventHandler<IReadOnlyList<RemoteSoundDto>>? RemoteLibraryUpdated
  {
    add => _client.RemoteLibraryUpdated += value;
    remove => _client.RemoteLibraryUpdated -= value;
  }

  public event EventHandler<(string Path, TimeSpan Duration, TimeSpan Elapsed)>? RemotePlaybackStarted
  {
    add => _client.RemotePlaybackStarted += value;
    remove => _client.RemotePlaybackStarted -= value;
  }

  public event EventHandler<string>? RemotePlaybackEnded
  {
    add => _client.RemotePlaybackEnded += value;
    remove => _client.RemotePlaybackEnded -= value;
  }

  public event EventHandler? RemotePlaybackStoppedAll
  {
    add => _client.RemotePlaybackStoppedAll += value;
    remove => _client.RemotePlaybackStoppedAll -= value;
  }

  public event EventHandler? RemoteDisconnected
  {
    add => _client.Disconnected += value;
    remove => _client.Disconnected -= value;
  }

  public string GetLocalIpAddress() => "Not Found";

  public Task<string> StartServerAsync(
    int port,
    Func<List<RemoteSoundDto>> getSounds,
    Func<List<RemotePlaybackEntry>> getActivePlayback,
    Action<string> onPlaySound,
    Action onStopSound) =>
    Task.FromResult(string.Empty);

  public void StopServer()
  {
  }

  public void BroadcastLibraryUpdated(IReadOnlyList<RemoteSoundDto> sounds)
  {
  }

  public void BroadcastPlaybackStarted(string path, TimeSpan duration)
  {
  }

  public void BroadcastPlaybackEnded(string path)
  {
  }

  public void BroadcastStopAll()
  {
  }

  public Task<bool> ConnectClientAsync(string ipAddress, int port) => _client.ConnectAsync(ipAddress, port);

  public Task<List<RemoteSoundDto>?> GetRemoteSoundsAsync() => _client.UpdateSoundListAsync();

  public Task<bool> SendRemoteCommandAsync(string command) => _client.SendCommandAsync(command);

  public void DisconnectClient() => _client.Disconnect();

  public Task<IReadOnlyList<DiscoveredServer>> DiscoverServersAsync(
    int preferredPort,
    string? lastKnownIp = null,
    CancellationToken cancellationToken = default) =>
    _client.DiscoverServersAsync(preferredPort, lastKnownIp, cancellationToken);

  public void Dispose()
  {
    _client.Dispose();
    GC.SuppressFinalize(this);
  }
}
