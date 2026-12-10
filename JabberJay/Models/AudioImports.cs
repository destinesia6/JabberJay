namespace JabberJay.Models;

using System.Text.Json.Serialization;

public class AudioRequest
{
	[JsonPropertyName("video_url")]
	public string VideoUrl { get; set; } = string.Empty;
}

public class AudioResponse
{
	[JsonPropertyName("download_url")]
	public string DownloadUrl { get; set; } = string.Empty;

	[JsonPropertyName("message")]
	public string Message { get; set; } = string.Empty;
}

[JsonSerializable(typeof(AudioRequest))]
[JsonSerializable(typeof(AudioResponse))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(RemoteSoundDto))]
[JsonSerializable(typeof(List<RemoteSoundDto>))]
[JsonSerializable(typeof(RemotePlaybackEntry))]
[JsonSerializable(typeof(List<RemotePlaybackEntry>))]
[JsonSerializable(typeof(RemoteSyncMessage))]
[JsonSerializable(typeof(DiscoveryPacket))]
internal partial class AudioJsonContext : JsonSerializerContext;
