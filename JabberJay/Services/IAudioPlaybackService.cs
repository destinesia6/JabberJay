using JabberJay.Models;

namespace JabberJay.Services;

public interface IAudioPlaybackService
{
  int SelectedDeviceNumber { get; set; }
  IReadOnlyList<AudioOutputDevice> GetOutputDevices();
  AudioOutputDevice? GetDefaultOutputDevice(IReadOnlyList<AudioOutputDevice> devices);
  Task PlayAsync(string filePath, int volume, Action? onStarted = null, Action? onEnded = null, Action<string>? onError = null);
  void StopAll();
}
