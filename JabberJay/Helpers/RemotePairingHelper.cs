using System.Net;

namespace JabberJay.Helpers;

public static class RemotePairingHelper
{
  public const int DiscoveryUdpPort = 45678;
  public const string DiscoveryProbePayload = "JABBERJAY_DISCOVER_V1";
  public const string DiscoveryMagic = "JABBERJAY_V1";

  private static string? _pendingPairingUri;
  private static readonly object PendingLock = new();

  public static event EventHandler<string>? PairingUriReceived;

  public static string BuildPairingUri(string ip, int port) => $"jabberjay://{ip.Trim()}:{port}";

  public static void NotifyPairingUri(string? uri)
  {
    if (string.IsNullOrWhiteSpace(uri))
    {
      return;
    }

    string trimmed = uri.Trim();
    EventHandler<string>? handler = PairingUriReceived;
    if (handler != null)
    {
      handler.Invoke(null, trimmed);
    }
    else
    {
      lock (PendingLock)
      {
        _pendingPairingUri = trimmed;
      }
    }
  }

  public static string? ConsumePendingPairingUri()
  {
    lock (PendingLock)
    {
      string? value = _pendingPairingUri;
      _pendingPairingUri = null;
      return value;
    }
  }

  public static bool TryParsePairingInput(string? raw, int defaultPort, out string ip, out int port)
  {
    ip = string.Empty;
    port = defaultPort > 0 ? defaultPort : 5000;

    if (string.IsNullOrWhiteSpace(raw))
    {
      return false;
    }

    string text = raw.Trim();

    if (Uri.TryCreate(text, UriKind.Absolute, out Uri? uri) &&
        string.Equals(uri.Scheme, "jabberjay", StringComparison.OrdinalIgnoreCase))
    {
      string host = uri.Host;
      if (string.IsNullOrWhiteSpace(host))
      {
        return false;
      }

      if (!TryValidateHostOrIp(host, out ip))
      {
        return false;
      }

      if (uri.Port is > 0 and <= 65535)
      {
        port = uri.Port;
      }

      return true;
    }

    int colonIdx = text.LastIndexOf(':');
    if (colonIdx > 0 && colonIdx < text.Length - 1)
    {
      string hostPart = text[..colonIdx].Trim().Trim('[', ']');
      string portPart = text[(colonIdx + 1)..].Trim();
      if (int.TryParse(portPart, out int parsedPort) && parsedPort is >= 1 and <= 65535 &&
          TryValidateHostOrIp(hostPart, out ip))
      {
        port = parsedPort;
        return true;
      }
    }

    return TryValidateHostOrIp(text, out ip);
  }

  private static bool TryValidateHostOrIp(string candidate, out string normalized)
  {
    normalized = candidate.Trim();
    if (string.IsNullOrWhiteSpace(normalized) || normalized.Any(char.IsWhiteSpace))
    {
      return false;
    }

    if (IPAddress.TryParse(normalized, out IPAddress? parsed))
    {
      normalized = parsed.ToString();
      return true;
    }

    return Uri.CheckHostName(normalized) != UriHostNameType.Unknown;
  }
}
