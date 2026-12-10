using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using JabberJay.Helpers;
using JabberJay.Models;

namespace JabberJay.Platforms.Windows;

public class SoundboardServer : IDisposable
{
  private sealed class SyncClientSession(TcpClient client, StreamWriter writer)
  {
    public TcpClient Client { get; } = client;
    public StreamWriter Writer { get; } = writer;
    public SemaphoreSlim WriteLock { get; } = new(1, 1);
  }

  private readonly object _syncLock = new();
  private readonly object _clientsLock = new();
  private readonly List<SyncClientSession> _syncClients = [];
  private readonly Func<List<RemoteSoundDto>> _getSoundsAction;
  private readonly Func<List<RemotePlaybackEntry>> _getActivePlaybackAction;
  private readonly Func<string> _getLocalIpAction;

  private TcpListener? _listener;
  private CancellationTokenSource? _cancellationTokenSource;
  private int _listeningPort = 5000;

  public Action<string>? PlaySoundAction;
  public Action? StopSoundAction;

  public SoundboardServer(
    Func<List<RemoteSoundDto>> getSoundsAction,
    Func<List<RemotePlaybackEntry>> getActivePlaybackAction,
    Func<string> getLocalIpAction)
  {
    _getSoundsAction = getSoundsAction;
    _getActivePlaybackAction = getActivePlaybackAction;
    _getLocalIpAction = getLocalIpAction;
  }

  public async Task StartAsync(int port = 5000)
  {
    CancellationTokenSource cts;
    TcpListener listener;
    lock (_syncLock)
    {
      if (_cancellationTokenSource != null)
      {
        try
        {
          _cancellationTokenSource.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
        _cancellationTokenSource.Dispose();
      }

      cts = new CancellationTokenSource();
      _cancellationTokenSource = cts;
      _listeningPort = port > 0 ? port : 5000;
      listener = new TcpListener(IPAddress.Any, _listeningPort);
      _listener = listener;
    }

    CancellationToken token = cts.Token;

    try
    {
      listener.Start();
      Debug.WriteLine($"Server started. Listening on port {_listeningPort}...");

      _ = Task.Run(() => RunUdpDiscoveryAsync(_listeningPort, token), token);

      while (!token.IsCancellationRequested)
      {
        TcpClient client = await listener.AcceptTcpClientAsync(token);
        client.NoDelay = true;
        _ = HandleClientAsync(client, token);
      }
    }
    catch (OperationCanceledException)
    {
      Debug.WriteLine("Server stopping due to cancellation request.");
    }
    catch (Exception ex)
    {
      Debug.WriteLine($"Server error: {ex.Message}");
    }
    finally
    {
      ClearSyncClients();
      listener.Stop();
    }
  }

  public void BroadcastLibrary(IReadOnlyList<RemoteSoundDto> sounds)
  {
    RemoteSyncMessage message = new()
    {
      Type = "library",
      Sounds = [.. sounds]
    };
    string json = JsonSerializer.Serialize(message, AudioJsonContext.Default.RemoteSyncMessage);
    BroadcastJsonLine(json);
  }

  public void BroadcastPlaybackStarted(string path, TimeSpan duration)
  {
    RemoteSyncMessage message = new()
    {
      Type = "play_started",
      Path = path,
      DurationMs = Math.Max(0, (long)duration.TotalMilliseconds),
      ElapsedMs = 0
    };
    string json = JsonSerializer.Serialize(message, AudioJsonContext.Default.RemoteSyncMessage);
    BroadcastJsonLine(json);
  }

  public void BroadcastPlaybackEnded(string path)
  {
    RemoteSyncMessage message = new()
    {
      Type = "play_ended",
      Path = path
    };
    string json = JsonSerializer.Serialize(message, AudioJsonContext.Default.RemoteSyncMessage);
    BroadcastJsonLine(json);
  }

  public void BroadcastStopAll()
  {
    RemoteSyncMessage message = new()
    {
      Type = "stop_all"
    };
    string json = JsonSerializer.Serialize(message, AudioJsonContext.Default.RemoteSyncMessage);
    BroadcastJsonLine(json);
  }

  private void BroadcastJsonLine(string jsonLine)
  {
    List<SyncClientSession> snapshot;
    lock (_clientsLock)
    {
      if (_syncClients.Count == 0)
      {
        return;
      }

      snapshot = [.. _syncClients];
    }

    _ = Task.Run(async () =>
    {
      foreach (SyncClientSession session in snapshot)
      {
        bool ok = await TryWriteLineAsync(session, jsonLine);
        if (!ok)
        {
          RemoveSyncClient(session);
        }
      }
    });
  }

  private async Task HandleClientAsync(TcpClient client, CancellationToken token)
  {
    SyncClientSession? syncSession = null;
    try
    {
      using NetworkStream stream = client.GetStream();
      using StreamReader reader = new(stream, Encoding.UTF8);
      using StreamWriter writer = new(stream, Encoding.UTF8) { AutoFlush = true };
      SyncClientSession localSession = new(client, writer);

      while (client.Connected && !token.IsCancellationRequested)
      {
        string? receivedCommand = await reader.ReadLineAsync(token);
        if (receivedCommand == null)
        {
          break;
        }

        receivedCommand = receivedCommand.Trim();
        if (receivedCommand.Length == 0)
        {
          continue;
        }

        if (receivedCommand == "PING_JABBERJAY")
        {
          RemoteSyncMessage pong = new()
          {
            Type = "pong",
            Host = Environment.MachineName,
            Ip = _getLocalIpAction.Invoke(),
            Port = _listeningPort
          };
          string json = JsonSerializer.Serialize(pong, AudioJsonContext.Default.RemoteSyncMessage);
          if (!await TryWriteLineAsync(localSession, json))
          {
            break;
          }
        }
        else if (receivedCommand == "SUBSCRIBE_SYNC")
        {
          if (syncSession == null)
          {
            syncSession = localSession;
            lock (_clientsLock)
            {
              _syncClients.Add(syncSession);
            }
          }

          List<RemoteSoundDto> sounds = _getSoundsAction.Invoke();
          List<RemotePlaybackEntry> playing = _getActivePlaybackAction.Invoke();

          string libraryJson = JsonSerializer.Serialize(
            new RemoteSyncMessage { Type = "library", Sounds = sounds },
            AudioJsonContext.Default.RemoteSyncMessage);

          if (!await TryWriteLineAsync(localSession, libraryJson))
          {
            break;
          }

          string snapshotJson = JsonSerializer.Serialize(
            new RemoteSyncMessage { Type = "playback_snapshot", Playing = playing },
            AudioJsonContext.Default.RemoteSyncMessage);

          if (!await TryWriteLineAsync(localSession, snapshotJson))
          {
            break;
          }
        }
        else if (receivedCommand == "GET_SOUND_LIST")
        {
          List<RemoteSoundDto> sounds = _getSoundsAction.Invoke();
          List<string> paths = sounds.Select(s => s.Path).ToList();
          string fileListJson = JsonSerializer.Serialize(paths, AudioJsonContext.Default.ListString);
          if (!await TryWriteLineAsync(localSession, fileListJson))
          {
            break;
          }
        }
        else if (receivedCommand == "STOP")
        {
          StopSoundAction?.Invoke();
        }
        else
        {
          string? allowedPath = ResolveAllowedSoundPath(receivedCommand);
          if (allowedPath != null && File.Exists(allowedPath))
          {
            PlaySoundAction?.Invoke(allowedPath);
          }
        }
      }
    }
    catch (OperationCanceledException)
    {
    }
    catch (Exception ex)
    {
      Debug.WriteLine($"Client handling error: {ex.Message}");
    }
    finally
    {
      if (syncSession != null)
      {
        RemoveSyncClient(syncSession);
      }

      try
      {
        client.Close();
      }
      catch
      {
      }
    }
  }

  private static async Task<bool> TryWriteLineAsync(SyncClientSession session, string line)
  {
    try
    {
      await session.WriteLock.WaitAsync().ConfigureAwait(false);
      try
      {
        if (!session.Client.Connected)
        {
          return false;
        }

        await session.Writer.WriteLineAsync(line).ConfigureAwait(false);
        return true;
      }
      finally
      {
        session.WriteLock.Release();
      }
    }
    catch
    {
      return false;
    }
  }

  private void RemoveSyncClient(SyncClientSession session)
  {
    lock (_clientsLock)
    {
      _syncClients.Remove(session);
    }

    try
    {
      session.WriteLock.Dispose();
    }
    catch
    {
    }
  }

  private void ClearSyncClients()
  {
    List<SyncClientSession> snapshot;
    lock (_clientsLock)
    {
      snapshot = [.. _syncClients];
      _syncClients.Clear();
    }

    foreach (SyncClientSession session in snapshot)
    {
      try
      {
        session.WriteLock.Dispose();
      }
      catch
      {
      }
    }
  }

  private async Task RunUdpDiscoveryAsync(int tcpPort, CancellationToken token)
  {
    UdpClient? udp = null;
    try
    {
      udp = new UdpClient();
      udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
      udp.Client.Bind(new IPEndPoint(IPAddress.Any, RemotePairingHelper.DiscoveryUdpPort));
      udp.EnableBroadcast = true;

      byte[] BuildAnnouncementBytes()
      {
        string localIp = _getLocalIpAction.Invoke();
        DiscoveryPacket packet = new()
        {
          Magic = RemotePairingHelper.DiscoveryMagic,
          Host = Environment.MachineName,
          Ip = localIp,
          Port = tcpPort
        };
        return Encoding.UTF8.GetBytes(JsonSerializer.Serialize(packet, AudioJsonContext.Default.DiscoveryPacket));
      }

      Task receiveLoop = Task.Run(async () =>
      {
        while (!token.IsCancellationRequested)
        {
          try
          {
            UdpReceiveResult result = await udp.ReceiveAsync(token).ConfigureAwait(false);
            string text = Encoding.UTF8.GetString(result.Buffer).Trim();
            if (string.Equals(text, RemotePairingHelper.DiscoveryProbePayload, StringComparison.Ordinal))
            {
              string localIp = _getLocalIpAction.Invoke();
              if (!string.IsNullOrWhiteSpace(localIp) && IPAddress.TryParse(localIp, out _))
              {
                byte[] reply = BuildAnnouncementBytes();
                await udp.SendAsync(reply, result.RemoteEndPoint, token).ConfigureAwait(false);
              }
            }
          }
          catch (OperationCanceledException)
          {
            break;
          }
          catch
          {
          }
        }
      }, token);

      using PeriodicTimer beaconTimer = new(TimeSpan.FromMilliseconds(2500));
      while (!token.IsCancellationRequested)
      {
        string localIp = _getLocalIpAction.Invoke();
        if (!string.IsNullOrWhiteSpace(localIp) && IPAddress.TryParse(localIp, out _))
        {
          byte[] beacon = BuildAnnouncementBytes();
          foreach (IPEndPoint target in GetBroadcastTargets())
          {
            try
            {
              await udp.SendAsync(beacon, target, token).ConfigureAwait(false);
            }
            catch
            {
            }
          }
        }

        if (!await beaconTimer.WaitForNextTickAsync(token).ConfigureAwait(false))
        {
          break;
        }
      }

      await receiveLoop.ConfigureAwait(false);
    }
    catch (OperationCanceledException)
    {
    }
    catch (Exception ex)
    {
      Debug.WriteLine($"UDP discovery error: {ex.Message}");
    }
    finally
    {
      udp?.Dispose();
    }
  }

  private static List<IPEndPoint> GetBroadcastTargets()
  {
    HashSet<string> seen = new(StringComparer.Ordinal);
    List<IPEndPoint> targets = [];

    try
    {
      foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
      {
        if (nic is not
            {
              OperationalStatus: OperationalStatus.Up,
              NetworkInterfaceType: NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211
            })
        {
          continue;
        }

        string desc = nic.Description;
        if (desc.Contains("virtual", StringComparison.OrdinalIgnoreCase) ||
            desc.Contains("vpn", StringComparison.OrdinalIgnoreCase) ||
            desc.Contains("tap", StringComparison.OrdinalIgnoreCase) ||
            desc.Contains("wintun", StringComparison.OrdinalIgnoreCase))
        {
          continue;
        }

        foreach (UnicastIPAddressInformation ua in nic.GetIPProperties().UnicastAddresses)
        {
          if (ua.Address.AddressFamily != AddressFamily.InterNetwork || ua.IPv4Mask == null)
          {
            continue;
          }

          byte[] ipBytes = ua.Address.GetAddressBytes();
          byte[] maskBytes = ua.IPv4Mask.GetAddressBytes();
          if (ipBytes.Length != 4 || maskBytes.Length != 4)
          {
            continue;
          }

          byte[] broadcastBytes = new byte[4];
          for (int i = 0; i < 4; i++)
          {
            broadcastBytes[i] = (byte)(ipBytes[i] | ~maskBytes[i]);
          }

          IPAddress broadcastIp = new(broadcastBytes);
          string key = broadcastIp.ToString();
          if (seen.Add(key))
          {
            targets.Add(new IPEndPoint(broadcastIp, RemotePairingHelper.DiscoveryUdpPort));
          }
        }
      }
    }
    catch
    {
    }

    if (seen.Add("255.255.255.255"))
    {
      targets.Add(new IPEndPoint(IPAddress.Broadcast, RemotePairingHelper.DiscoveryUdpPort));
    }

    return targets;
  }

  private string? ResolveAllowedSoundPath(string requestedCommand)
  {
    if (string.IsNullOrWhiteSpace(requestedCommand))
    {
      return null;
    }

    List<RemoteSoundDto> allowedFiles = _getSoundsAction.Invoke();
    string? requestedFullPath = TryGetFullPath(requestedCommand);
    bool hasDirectorySeparator = requestedCommand.Contains('\\') || requestedCommand.Contains('/');

    foreach (RemoteSoundDto dto in allowedFiles)
    {
      string allowedFile = dto.Path;
      if (string.Equals(allowedFile, requestedCommand, StringComparison.OrdinalIgnoreCase))
      {
        return allowedFile;
      }

      if (requestedFullPath != null)
      {
        string? allowedFullPath = TryGetFullPath(allowedFile);
        if (allowedFullPath != null && string.Equals(allowedFullPath, requestedFullPath, StringComparison.OrdinalIgnoreCase))
        {
          return allowedFile;
        }
      }

      if (!hasDirectorySeparator && string.Equals(Path.GetFileName(allowedFile), requestedCommand, StringComparison.OrdinalIgnoreCase))
      {
        return allowedFile;
      }
    }

    return null;
  }

  private static string? TryGetFullPath(string path)
  {
    try
    {
      return Path.GetFullPath(path);
    }
    catch
    {
      return null;
    }
  }

  public void Stop()
  {
    lock (_syncLock)
    {
      if (_cancellationTokenSource != null)
      {
        try
        {
          _cancellationTokenSource.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
      }

      _listener?.Stop();
    }

    ClearSyncClients();
  }

  public void Dispose()
  {
    lock (_syncLock)
    {
      if (_cancellationTokenSource != null)
      {
        try
        {
          _cancellationTokenSource.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
        _cancellationTokenSource.Dispose();
        _cancellationTokenSource = null;
      }

      _listener?.Stop();
      _listener = null;
    }

    ClearSyncClients();
    GC.SuppressFinalize(this);
  }
}
