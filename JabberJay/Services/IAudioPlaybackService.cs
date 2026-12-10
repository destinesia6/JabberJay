using JabberJay.Models;

namespace JabberJay.Services;

public interface IAudioPlaybackService
{
  int SelectedDeviceNumber { get; set; }
  int MasterVolume { get; set; }
  IReadOnlyList<AudioOutputDevice> GetOutputDevices();
  AudioOutputDevice? GetDefaultOutputDevice(IReadOnlyList<AudioOutputDevice> devices);
  Task PlayAsync(string filePath, int volume, Action<TimeSpan>? onStarted = null, Action? onEnded = null, Action<string>? onError = null);
  Task StopFileAsync(string filePath);
  void StopAll();
}
