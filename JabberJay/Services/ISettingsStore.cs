using JabberJay.Models;

namespace JabberJay.Services;

public interface ISettingsStore
{
  string AppDataDirectory { get; }
  string SoundsDirectory { get; }
  AppConfig LoadNetSettings();
  void SaveNetSettings(AppConfig config);
  string? LoadOutputDevice();
  void SaveOutputDevice(string outputDeviceName);
  Dictionary<string, SoundBindingEntry> LoadBindings();
  void SaveBindings(IDictionary<string, SoundBindingEntry> bindings);
  string NormalizeSoundKey(string keyOrPath);
  void InvalidateCache();
}
