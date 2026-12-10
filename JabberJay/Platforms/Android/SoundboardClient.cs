using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Android.Content;
using Android.Net;
using Android.Net.Wifi;
using JabberJay.Helpers;
using JabberJay.Models;

namespace JabberJay.Platforms.Android;

public class SoundboardClient : IDisposable
{
  private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(8);

  private readonly SemaphoreSlim _writeLock = new(1, 1);
  private TcpClient? _client;
  private NetworkStream? _stream;
  private StreamReader? _reader;
  private StreamWriter? _writer;
  private CancellationTokenSource? _readCts;
  private Task? _readTask;
  private TaskCompletionSource<List<RemoteSoundDto>?>? _initialLibraryTcs;
  private List<RemoteSoundDto>? _prefetchedSounds;
  private volatile bool _isLiveSyncActive;
  private volatile bool _manualDisconnect;

  public bool IsLiveSyncActive => _isLiveSyncActive;

  public event EventHandler<IReadOnlyList<RemoteSoundDto>>? RemoteLibraryUpdated;
  public event EventHandler<(string Path, TimeSpan Duration, TimeSpan Elapsed)>? RemotePlaybackStarted;
  public event EventHandler<string>? RemotePlaybackEnded;
  public event EventHandler? RemotePlaybackStoppedAll;
  public event EventHandler? Disconnected;

  public async Task<bool> ConnectAsync(string serverIpAddress, int port = 5000)
  {
    try
    {
      if (_client?.Connected == true)
      {
        _prefetchedSounds = await FetchSoundListAsync().ConfigureAwait(false);
        return _prefetchedSounds != null;
      }

      DisconnectInternal(raiseEvent: false);
      _manualDisconnect = false;
      _isLiveSyncActive = false;

      _client = new TcpClient { NoDelay = true };
      using CancellationTokenSource cts = new(ConnectTimeout);
      await _client.ConnectAsync(serverIpAddress, port, cts.Token).ConfigureAwait(false);

      if (!_client.Connected)
      {
        DisconnectInternal(raiseEvent: false);
        return false;
      }

      _stream = _client.GetStream();
      _reader = new StreamReader(_stream, Encoding.UTF8);
      _writer = new StreamWriter(_stream, Encoding.UTF8) { AutoFlush = true };

      _readCts = new CancellationTokenSource();
      TaskCompletionSource<List<RemoteSoundDto>?> initialTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
      _initialLibraryTcs = initialTcs;

      CancellationToken readToken = _readCts.Token;
      _readTask = Task.Run(() => ReadLoopAsync(_reader, readToken), readToken);

      if (!await WriteLineAsync("SUBSCRIBE_SYNC").ConfigureAwait(false))
      {
        DisconnectInternal(raiseEvent: false);
        return false;
      }

      Task completed = await Task.WhenAny(initialTcs.Task, Task.Delay(1200)).ConfigureAwait(false);
      if (completed != initialTcs.Task)
      {
        await WriteLineAsync("GET_SOUND_LIST").ConfigureAwait(false);
        completed = await Task.WhenAny(initialTcs.Task, Task.Delay(4000)).ConfigureAwait(false);
      }

      if (completed == initialTcs.Task && initialTcs.Task.IsCompletedSuccessfully && initialTcs.Task.Result != null)
      {
        _prefetchedSounds = initialTcs.Task.Result;
        return true;
      }

      DisconnectInternal(raiseEvent: false);
      return false;
    }
    catch (Exception ex)
    {
      Debug.WriteLine($"Connection error: {ex.Message}");
      DisconnectInternal(raiseEvent: false);
      return false;
    }
  }

  public Task<List<RemoteSoundDto>?> UpdateSoundListAsync()
  {
    if (_prefetchedSounds != null)
    {
      List<RemoteSoundDto> cached = _prefetchedSounds;
      _prefetchedSounds = null;
      return Task.FromResult<List<RemoteSoundDto>?>(cached);
    }

    return FetchSoundListAsync();
  }

  private async Task<List<RemoteSoundDto>?> FetchSoundListAsync()
  {
    if (_writer == null || _reader == null)
    {
      return null;
    }

    try
    {
      TaskCompletionSource<List<RemoteSoundDto>?> tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
      _initialLibraryTcs = tcs;

      string cmd = _isLiveSyncActive ? "SUBSCRIBE_SYNC" : "GET_SOUND_LIST";
      if (!await WriteLineAsync(cmd).ConfigureAwait(false))
      {
        return null;
      }

      Task finished = await Task.WhenAny(tcs.Task, Task.Delay(4000)).ConfigureAwait(false);
      return finished == tcs.Task && tcs.Task.IsCompletedSuccessfully ? tcs.Task.Result : null;
    }
    catch (Exception ex)
    {
      Debug.WriteLine($"Error updating sound list: {ex.Message}");
      return null;
    }
  }

  private async Task ReadLoopAsync(StreamReader reader, CancellationToken token)
  {
    bool unexpectedDisconnect = false;
    try
    {
      while (!token.IsCancellationRequested)
      {
        string? line = await reader.ReadLineAsync(token).ConfigureAwait(false);
        if (line == null)
        {
          unexpectedDisconnect = !_manualDisconnect;
          break;
        }

        string trimmed = line.Trim();
        if (trimmed.Length == 0)
        {
          continue;
        }

        ProcessServerLine(trimmed);
      }
    }
    catch (OperationCanceledException)
    {
    }
    catch (Exception ex)
    {
      Debug.WriteLine($"Remote read loop ended: {ex.Message}");
      unexpectedDisconnect = !_manualDisconnect;
    }
    finally
    {
      _initialLibraryTcs?.TrySetResult(null);
      if (unexpectedDisconnect && !token.IsCancellationRequested)
      {
        DisconnectInternal(raiseEvent: true);
      }
    }
  }

  private void ProcessServerLine(string trimmed)
  {
    try
    {
      if (trimmed.StartsWith('{'))
      {
        RemoteSyncMessage? msg = JsonSerializer.Deserialize(trimmed, AudioJsonContext.Default.RemoteSyncMessage);
        if (msg == null)
        {
          return;
        }

        switch (msg.Type)
        {
          case "library":
          {
            _isLiveSyncActive = true;
            List<RemoteSoundDto> sounds = msg.Sounds ?? [];
            TaskCompletionSource<List<RemoteSoundDto>?>? pendingTcs = _initialLibraryTcs;
            if (pendingTcs != null && !pendingTcs.Task.IsCompleted)
            {
              pendingTcs.TrySetResult(sounds);
            }
            else
            {
              RemoteLibraryUpdated?.Invoke(this, sounds);
            }
            break;
          }
          case "playback_snapshot":
          {
            _isLiveSyncActive = true;
            if (msg.Playing != null)
            {
              foreach (RemotePlaybackEntry entry in msg.Playing)
              {
                if (!string.IsNullOrEmpty(entry.Path))
                {
                  RemotePlaybackStarted?.Invoke(
                    this,
                    (entry.Path, TimeSpan.FromMilliseconds(Math.Max(0, entry.DurationMs)), TimeSpan.FromMilliseconds(Math.Max(0, entry.ElapsedMs))));
                }
              }
            }
            break;
          }
          case "play_started":
          {
            _isLiveSyncActive = true;
            if (!string.IsNullOrEmpty(msg.Path))
            {
              RemotePlaybackStarted?.Invoke(
                this,
                (msg.Path, TimeSpan.FromMilliseconds(Math.Max(0, msg.DurationMs)), TimeSpan.FromMilliseconds(Math.Max(0, msg.ElapsedMs))));
            }
            break;
          }
          case "play_ended":
          {
            _isLiveSyncActive = true;
            if (!string.IsNullOrEmpty(msg.Path))
            {
              RemotePlaybackEnded?.Invoke(this, msg.Path);
            }
            break;
          }
          case "stop_all":
          {
            _isLiveSyncActive = true;
            RemotePlaybackStoppedAll?.Invoke(this, EventArgs.Empty);
            break;
          }
        }

        return;
      }

      if (_isLiveSyncActive)
      {
        return;
      }

      List<string> legacyPaths = trimmed.StartsWith('[')
        ? JsonSerializer.Deserialize(trimmed, AudioJsonContext.Default.ListString) ?? []
        : [.. trimmed.Split('|', StringSplitOptions.RemoveEmptyEntries)];

      List<RemoteSoundDto> dtos = legacyPaths.Select(p =>
      {
        string normalized = p.Replace('\\', '/');
        return new RemoteSoundDto
        {
          Path = p,
          DisplayName = Path.GetFileNameWithoutExtension(normalized),
          IsFavorite = false
        };
      }).ToList();

      _initialLibraryTcs?.TrySetResult(dtos);
    }
    catch (Exception ex)
    {
      Debug.WriteLine($"Error parsing server message: {ex.Message}");
    }
  }

  public async Task<bool> SendCommandAsync(string command)
  {
    if (!await WriteLineAsync(command).ConfigureAwait(false))
    {
      DisconnectInternal(raiseEvent: true);
      return false;
    }

    return true;
  }

  private async Task<bool> WriteLineAsync(string line)
  {
    StreamWriter? writer = _writer;
    if (writer == null)
    {
      return false;
    }

    try
    {
      await _writeLock.WaitAsync().ConfigureAwait(false);
      try
      {
        if (_writer == null || _client?.Connected != true)
        {
          return false;
        }

        await _writer.WriteLineAsync(line).ConfigureAwait(false);
        return true;
      }
      finally
      {
        _writeLock.Release();
      }
    }
    catch (Exception ex)
    {
      Debug.WriteLine($"Write error: {ex.Message}");
      return false;
    }
  }

  public void Disconnect() => DisconnectInternal(raiseEvent: false);

  private void DisconnectInternal(bool raiseEvent)
  {
    _manualDisconnect = !raiseEvent;
    _isLiveSyncActive = false;
    _prefetchedSounds = null;
    _initialLibraryTcs?.TrySetResult(null);
    _initialLibraryTcs = null;

    CancellationTokenSource? readCts = _readCts;
    _readCts = null;
    if (readCts != null)
    {
      try
      {
        readCts.Cancel();
      }
      catch
      {
      }
      readCts.Dispose();
    }

    _reader?.Dispose();
    _reader = null;
    _writer?.Dispose();
    _writer = null;
    _stream?.Dispose();
    _stream = null;
    _client?.Close();
    _client = null;

    if (raiseEvent)
    {
      Disconnected?.Invoke(this, EventArgs.Empty);
    }
  }

  public async Task<IReadOnlyList<DiscoveredServer>> DiscoverServersAsync(
    int preferredPort,
    string? lastKnownIp,
    CancellationToken cancellationToken)
  {
    int targetPort = preferredPort > 0 ? preferredPort : 5000;
    ConcurrentDictionary<string, DiscoveredServer> found = new(StringComparer.OrdinalIgnoreCase);

    void Record(DiscoveredServer? server)
    {
      if (server == null || string.IsNullOrWhiteSpace(server.IpAddress) || !IPAddress.TryParse(server.IpAddress, out _))
      {
        return;
      }

      found.AddOrUpdate(
        $"{server.IpAddress}:{server.Port}",
        server,
        (_, existing) => string.IsNullOrWhiteSpace(existing.HostName) ? server : existing);
    }

    WifiManager.MulticastLock? multicastLock = null;
    try
    {
      try
      {
        if (global::Android.App.Application.Context.GetSystemService(Context.WifiService) is WifiManager wifiManager)
        {
          multicastLock = wifiManager.CreateMulticastLock("JabberJayDiscovery");
          multicastLock?.SetReferenceCounted(false);
          multicastLock?.Acquire();
        }
      }
      catch
      {
      }

      (IPAddress? localIp, IPAddress? directedBroadcast) = GetAndroidWifiNetworkInfo();

      // Strategy 1 & 2 in parallel: Direct ping to last known IP + UDP broadcast probe/beacon listen.
      Task<DiscoveredServer?> lastIpTask = !string.IsNullOrWhiteSpace(lastKnownIp) && IPAddress.TryParse(lastKnownIp.Trim(), out _)
        ? TryPingTcpServerAsync(lastKnownIp.Trim(), targetPort, 600, cancellationToken)
        : Task.FromResult<DiscoveredServer?>(null);

      Task udpTask = RunUdpDiscoveryProbeAsync(directedBroadcast, found, cancellationToken);
      await Task.WhenAll(lastIpTask, udpTask).ConfigureAwait(false);
      Record(lastIpTask.Result);

      // Strategy 3 fallback: bounded parallel TCP /24 subnet ping on targetPort if UDP multicast/broadcast is blocked.
      if (found.IsEmpty && localIp != null && !cancellationToken.IsCancellationRequested)
      {
        await ScanSubnetTcpAsync(localIp, targetPort, lastKnownIp, found, cancellationToken).ConfigureAwait(false);
      }
    }
    finally
    {
      try
      {
        if (multicastLock?.IsHeld == true)
        {
          multicastLock.Release();
        }
        multicastLock?.Dispose();
      }
      catch
      {
      }
    }

    return found.Values
      .OrderBy(s => s.HostName, StringComparer.OrdinalIgnoreCase)
      .ThenBy(s => s.IpAddress, StringComparer.OrdinalIgnoreCase)
      .ToList();
  }

  private static async Task RunUdpDiscoveryProbeAsync(
    IPAddress? directedBroadcast,
    ConcurrentDictionary<string, DiscoveredServer> found,
    CancellationToken ct)
  {
    using CancellationTokenSource windowCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
    windowCts.CancelAfter(1500);
    CancellationToken token = windowCts.Token;

    byte[] probeBytes = Encoding.UTF8.GetBytes(RemotePairingHelper.DiscoveryProbePayload);
    List<IPEndPoint> targets = [];
    if (directedBroadcast != null)
    {
      targets.Add(new IPEndPoint(directedBroadcast, RemotePairingHelper.DiscoveryUdpPort));
    }
    targets.Add(new IPEndPoint(IPAddress.Broadcast, RemotePairingHelper.DiscoveryUdpPort));

    void TryParsePacket(byte[] buffer, IPAddress senderIp)
    {
      try
      {
        string text = Encoding.UTF8.GetString(buffer).Trim();
        DiscoveryPacket? packet = JsonSerializer.Deserialize(text, AudioJsonContext.Default.DiscoveryPacket);
        if (packet == null || !string.Equals(packet.Magic, RemotePairingHelper.DiscoveryMagic, StringComparison.Ordinal))
        {
          return;
        }

        string ip = IPAddress.TryParse(packet.Ip, out _) ? packet.Ip : senderIp.ToString();
        int port = packet.Port > 0 ? packet.Port : 5000;
        string host = string.IsNullOrWhiteSpace(packet.Host) ? ip : packet.Host;
        found.TryAdd($"{ip}:{port}", new DiscoveredServer(host, ip, port));
      }
      catch
      {
      }
    }

    using UdpClient probeClient = new(0);
    probeClient.EnableBroadcast = true;

    Task probeReceiveTask = Task.Run(async () =>
    {
      while (!token.IsCancellationRequested)
      {
        try
        {
          UdpReceiveResult res = await probeClient.ReceiveAsync(token).ConfigureAwait(false);
          TryParsePacket(res.Buffer, res.RemoteEndPoint.Address);
        }
        catch
        {
          break;
        }
      }
    }, token);

    Task beaconListenTask = Task.Run(async () =>
    {
      try
      {
        using UdpClient beaconClient = new();
        beaconClient.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        beaconClient.Client.Bind(new IPEndPoint(IPAddress.Any, RemotePairingHelper.DiscoveryUdpPort));
        while (!token.IsCancellationRequested)
        {
          UdpReceiveResult res = await beaconClient.ReceiveAsync(token).ConfigureAwait(false);
          TryParsePacket(res.Buffer, res.RemoteEndPoint.Address);
        }
      }
      catch
      {
      }
    }, token);

    for (int burst = 0; burst < 3 && !token.IsCancellationRequested; burst++)
    {
      foreach (IPEndPoint ep in targets)
      {
        try
        {
          await probeClient.SendAsync(probeBytes, ep, token).ConfigureAwait(false);
        }
        catch
        {
        }
      }

      try
      {
        await Task.Delay(400, token).ConfigureAwait(false);
      }
      catch
      {
        break;
      }
    }

    await Task.WhenAll(probeReceiveTask, beaconListenTask).ConfigureAwait(false);
  }

  private static async Task ScanSubnetTcpAsync(
    IPAddress localIp,
    int port,
    string? skipIp,
    ConcurrentDictionary<string, DiscoveredServer> found,
    CancellationToken ct)
  {
    byte[] ipBytes = localIp.GetAddressBytes();
    if (ipBytes.Length != 4)
    {
      return;
    }

    string prefix = $"{ipBytes[0]}.{ipBytes[1]}.{ipBytes[2]}";
    string selfIp = localIp.ToString();
    using SemaphoreSlim limiter = new(48, 48);
    List<Task> tasks = new(254);

    for (int hostByte = 1; hostByte <= 254; hostByte++)
    {
      string candidateIp = $"{prefix}.{hostByte}";
      if (string.Equals(candidateIp, selfIp, StringComparison.Ordinal) ||
          (!string.IsNullOrWhiteSpace(skipIp) && string.Equals(candidateIp, skipIp.Trim(), StringComparison.Ordinal)))
      {
        continue;
      }

      tasks.Add(Task.Run(async () =>
      {
        if (ct.IsCancellationRequested) return;
        await limiter.WaitAsync(ct).ConfigureAwait(false);
        try
        {
          DiscoveredServer? server = await TryPingTcpServerAsync(candidateIp, port, 500, ct).ConfigureAwait(false);
          if (server != null)
          {
            found.TryAdd($"{server.IpAddress}:{server.Port}", server);
          }
        }
        finally
        {
          limiter.Release();
        }
      }, ct));
    }

    try
    {
      await Task.WhenAll(tasks).ConfigureAwait(false);
    }
    catch (OperationCanceledException)
    {
    }
  }

  private static async Task<DiscoveredServer?> TryPingTcpServerAsync(string ip, int port, int connectTimeoutMs, CancellationToken ct)
  {
    try
    {
      using TcpClient probe = new() { NoDelay = true };
      using CancellationTokenSource connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
      connectCts.CancelAfter(connectTimeoutMs);
      await probe.ConnectAsync(ip, port, connectCts.Token).ConfigureAwait(false);

      if (!probe.Connected)
      {
        return null;
      }

      using NetworkStream stream = probe.GetStream();
      using StreamWriter writer = new(stream, Encoding.UTF8) { AutoFlush = true };
      using StreamReader reader = new(stream, Encoding.UTF8);

      using CancellationTokenSource ioCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
      ioCts.CancelAfter(600);
      await writer.WriteLineAsync("PING_JABBERJAY".AsMemory(), ioCts.Token).ConfigureAwait(false);
      string? line = await reader.ReadLineAsync(ioCts.Token).ConfigureAwait(false);
      if (string.IsNullOrWhiteSpace(line))
      {
        return null;
      }

      RemoteSyncMessage? pong = JsonSerializer.Deserialize(line.Trim(), AudioJsonContext.Default.RemoteSyncMessage);
      if (pong == null || !string.Equals(pong.Type, "pong", StringComparison.Ordinal))
      {
        return null;
      }

      string hostName = string.IsNullOrWhiteSpace(pong.Host) ? ip : pong.Host;
      int resolvedPort = pong.Port > 0 ? pong.Port : port;
      return new DiscoveredServer(hostName, ip, resolvedPort);
    }
    catch
    {
      return null;
    }
  }

  private static (IPAddress? LocalIp, IPAddress? BroadcastIp) GetAndroidWifiNetworkInfo()
  {
    try
    {
      if (OperatingSystem.IsAndroidVersionAtLeast(23) &&
          global::Android.App.Application.Context.GetSystemService(Context.ConnectivityService) is ConnectivityManager cm &&
          cm.ActiveNetwork is Network activeNet &&
          cm.GetLinkProperties(activeNet) is LinkProperties linkProps)
      {
        foreach (LinkAddress la in linkProps.LinkAddresses)
        {
          if (la.Address is global::Java.Net.Inet4Address v4 &&
              !v4.IsLoopbackAddress &&
              IPAddress.TryParse(v4.HostAddress, out IPAddress? parsed) &&
              IsPrivateIPv4(parsed))
          {
            IPAddress? broadcast = ComputeDirectedBroadcast(parsed, la.PrefixLength);
            return (parsed, broadcast);
          }
        }
      }
    }
    catch
    {
    }

    try
    {
      foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
      {
        if (nic.OperationalStatus != OperationalStatus.Up)
        {
          continue;
        }

        foreach (UnicastIPAddressInformation ua in nic.GetIPProperties().UnicastAddresses)
        {
          if (ua.Address.AddressFamily == AddressFamily.InterNetwork &&
              !IPAddress.IsLoopback(ua.Address) &&
              IsPrivateIPv4(ua.Address))
          {
            IPAddress? broadcast = null;
            if (ua.IPv4Mask != null)
            {
              byte[] ipBytes = ua.Address.GetAddressBytes();
              byte[] maskBytes = ua.IPv4Mask.GetAddressBytes();
              if (ipBytes.Length == 4 && maskBytes.Length == 4)
              {
                byte[] bBytes = new byte[4];
                for (int i = 0; i < 4; i++)
                {
                  bBytes[i] = (byte)(ipBytes[i] | ~maskBytes[i]);
                }
                broadcast = new IPAddress(bBytes);
              }
            }

            return (ua.Address, broadcast);
          }
        }
      }
    }
    catch
    {
    }

    return (null, null);
  }

  private static IPAddress? ComputeDirectedBroadcast(IPAddress ip, int prefixLength)
  {
    byte[] ipBytes = ip.GetAddressBytes();
    if (ipBytes.Length != 4 || prefixLength is < 0 or > 32)
    {
      return null;
    }

    uint mask = prefixLength == 0 ? 0u : uint.MaxValue << (32 - prefixLength);
    byte[] maskBytes =
    [
      (byte)(mask >> 24),
      (byte)(mask >> 16),
      (byte)(mask >> 8),
      (byte)mask
    ];

    byte[] broadcast = new byte[4];
    for (int i = 0; i < 4; i++)
    {
      broadcast[i] = (byte)(ipBytes[i] | ~maskBytes[i]);
    }

    return new IPAddress(broadcast);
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
    DisconnectInternal(raiseEvent: false);
    _writeLock.Dispose();
    GC.SuppressFinalize(this);
  }
}
