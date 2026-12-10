using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using JabberJay.Models;
using JabberJay.Services;

namespace JabberJay.Platforms.Windows;

public class WindowsRemoteControlService : IRemoteControlService, IDisposable
{
  private SoundboardServer? _server;

  public bool IsServerSupported => true;
  public bool IsClientSupported => false;
  public bool IsLiveSyncActive => false;

#pragma warning disable CS0067
  public event EventHandler<IReadOnlyList<RemoteSoundDto>>? RemoteLibraryUpdated;
  public event EventHandler<(string Path, TimeSpan Duration, TimeSpan Elapsed)>? RemotePlaybackStarted;
  public event EventHandler<string>? RemotePlaybackEnded;
  public event EventHandler? RemotePlaybackStoppedAll;
  public event EventHandler? RemoteDisconnected;
#pragma warning restore CS0067

  public Task<string> StartServerAsync(
    int port,
    Func<List<RemoteSoundDto>> getSounds,
    Func<List<RemotePlaybackEntry>> getActivePlayback,
    Action<string> onPlaySound,
    Action onStopSound)
  {
    StopServer();
    SoundboardServer server = new(getSounds, getActivePlayback, GetLocalIpAddress)
    {
      PlaySoundAction = onPlaySound,
      StopSoundAction = onStopSound
    };
    _server = server;

    int effectivePort = port > 0 ? port : 5000;
    _ = Task.Run(async () =>
    {
      try
      {
        await server.StartAsync(effectivePort);
      }
      catch (Exception ex)
      {
        Console.WriteLine(ex);
      }
    });

    return Task.FromResult($"IP: {GetLocalIpAddress()} Port: {effectivePort}");
  }

  public void StopServer()
  {
    _server?.Dispose();
    _server = null;
  }

  public void BroadcastLibraryUpdated(IReadOnlyList<RemoteSoundDto> sounds) =>
    _server?.BroadcastLibrary(sounds);

  public void BroadcastPlaybackStarted(string path, TimeSpan duration) =>
    _server?.BroadcastPlaybackStarted(path, duration);

  public void BroadcastPlaybackEnded(string path) =>
    _server?.BroadcastPlaybackEnded(path);

  public void BroadcastStopAll() =>
    _server?.BroadcastStopAll();

  public Task<bool> ConnectClientAsync(string ipAddress, int port) => Task.FromResult(false);

  public Task<List<RemoteSoundDto>?> GetRemoteSoundsAsync() => Task.FromResult<List<RemoteSoundDto>?>(null);

  public Task<bool> SendRemoteCommandAsync(string command) => Task.FromResult(false);

  public void DisconnectClient()
  {
  }

  public Task<IReadOnlyList<DiscoveredServer>> DiscoverServersAsync(
    int preferredPort,
    string? lastKnownIp = null,
    CancellationToken cancellationToken = default) =>
    Task.FromResult<IReadOnlyList<DiscoveredServer>>([]);

  public string GetLocalIpAddress()
  {
    try
    {
      List<(IPAddress Address, bool HasGateway)> candidates = [];

      foreach (NetworkInterface networkInterface in NetworkInterface.GetAllNetworkInterfaces())
      {
        if (networkInterface is not
            {
              OperationalStatus: OperationalStatus.Up,
              NetworkInterfaceType: NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211
            })
        {
          continue;
        }

        string desc = networkInterface.Description;
        if (desc.Contains("virtual", StringComparison.OrdinalIgnoreCase) ||
            desc.Contains("vpn", StringComparison.OrdinalIgnoreCase) ||
            desc.Contains("tap", StringComparison.OrdinalIgnoreCase) ||
            desc.Contains("wintun", StringComparison.OrdinalIgnoreCase))
        {
          continue;
        }

        IPInterfaceProperties ipProperties = networkInterface.GetIPProperties();
        bool hasGateway = ipProperties.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork);

        candidates.AddRange(
          from ip in ipProperties.UnicastAddresses
          where ip.Address.AddressFamily == AddressFamily.InterNetwork
          where !IPAddress.IsLoopback(ip.Address)
          where IsPrivateIPv4(ip.Address)
          select (ip.Address, hasGateway));
      }

      IPAddress? bestMatch = candidates.FirstOrDefault(c => c.HasGateway).Address
                             ?? candidates.FirstOrDefault().Address;
      if (bestMatch != null)
      {
        return bestMatch.ToString();
      }
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Error getting IP address: {ex.Message}");
      return "Error";
    }

    return "Not Found";
  }

  private static bool IsPrivateIPv4(IPAddress address)
  {
    Span<byte> bytes = stackalloc byte[4];
    if (!address.TryWriteBytes(bytes, out int written) || written != 4) return false;
    if (bytes[0] == 10) return true;
    if (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) return true;
    if (bytes[0] == 192 && bytes[1] == 168) return true;
    return false;
  }

  public void Dispose()
  {
    StopServer();
    GC.SuppressFinalize(this);
  }
}
