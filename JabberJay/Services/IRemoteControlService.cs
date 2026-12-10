using JabberJay.Models;

namespace JabberJay.Services;

public interface IRemoteControlService
{
  bool IsServerSupported { get; }
  bool IsClientSupported { get; }
  bool IsLiveSyncActive { get; }

  event EventHandler<IReadOnlyList<RemoteSoundDto>>? RemoteLibraryUpdated;
  event EventHandler<(string Path, TimeSpan Duration, TimeSpan Elapsed)>? RemotePlaybackStarted;
  event EventHandler<string>? RemotePlaybackEnded;
  event EventHandler? RemotePlaybackStoppedAll;
  event EventHandler? RemoteDisconnected;

  string GetLocalIpAddress();

  Task<string> StartServerAsync(
    int port,
    Func<List<RemoteSoundDto>> getSounds,
    Func<List<RemotePlaybackEntry>> getActivePlayback,
    Action<string> onPlaySound,
    Action onStopSound);

  void StopServer();

  void BroadcastLibraryUpdated(IReadOnlyList<RemoteSoundDto> sounds);
  void BroadcastPlaybackStarted(string path, TimeSpan duration);
  void BroadcastPlaybackEnded(string path);
  void BroadcastStopAll();

  Task<bool> ConnectClientAsync(string ipAddress, int port);
  Task<List<RemoteSoundDto>?> GetRemoteSoundsAsync();
  Task<bool> SendRemoteCommandAsync(string command);
  void DisconnectClient();
  Task<IReadOnlyList<DiscoveredServer>> DiscoverServersAsync(
    int preferredPort,
    string? lastKnownIp = null,
    CancellationToken cancellationToken = default);
}
