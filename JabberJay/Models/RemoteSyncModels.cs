using System.Text.Json.Serialization;

namespace JabberJay.Models;

public sealed record DiscoveredServer(string HostName, string IpAddress, int Port);

public sealed class RemoteSoundDto
{
  [JsonPropertyName("path")]
  public string Path { get; set; } = string.Empty;

  [JsonPropertyName("name")]
  public string DisplayName { get; set; } = string.Empty;

  [JsonPropertyName("favorite")]
  public bool IsFavorite { get; set; }
}

public sealed class RemotePlaybackEntry
{
  [JsonPropertyName("path")]
  public string Path { get; set; } = string.Empty;

  [JsonPropertyName("durationMs")]
  public long DurationMs { get; set; }

  [JsonPropertyName("elapsedMs")]
  public long ElapsedMs { get; set; }
}

public sealed class RemoteSyncMessage
{
  [JsonPropertyName("type")]
  public string Type { get; set; } = string.Empty;

  [JsonPropertyName("sounds")]
  public List<RemoteSoundDto>? Sounds { get; set; }

  [JsonPropertyName("path")]
  public string? Path { get; set; }

  [JsonPropertyName("durationMs")]
  public long DurationMs { get; set; }

  [JsonPropertyName("elapsedMs")]
  public long ElapsedMs { get; set; }

  [JsonPropertyName("playing")]
  public List<RemotePlaybackEntry>? Playing { get; set; }

  [JsonPropertyName("host")]
  public string? Host { get; set; }

  [JsonPropertyName("ip")]
  public string? Ip { get; set; }

  [JsonPropertyName("port")]
  public int Port { get; set; }
}

public sealed class DiscoveryPacket
{
  [JsonPropertyName("magic")]
  public string Magic { get; set; } = string.Empty;

  [JsonPropertyName("host")]
  public string Host { get; set; } = string.Empty;

  [JsonPropertyName("ip")]
  public string Ip { get; set; } = string.Empty;

  [JsonPropertyName("port")]
  public int Port { get; set; }
}
