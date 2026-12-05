using JabberJay.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Bson;

namespace JabberJay.Services;

public class BsonSettingsStore : ISettingsStore
{
  private readonly string _netSettingsPath;
  private readonly string _outputDevicePath;
  private readonly string _bindingsPath;
  private readonly JsonSerializer _serializer = new();

  public string AppDataDirectory { get; }
  public string SoundsDirectory { get; }

  public BsonSettingsStore()
  {
    AppDataDirectory = FileSystem.AppDataDirectory;
    SoundsDirectory = Path.Combine(AppDataDirectory, "Sounds");
    _netSettingsPath = Path.Combine(AppDataDirectory, "NetSettings.bson");
    _outputDevicePath = Path.Combine(AppDataDirectory, "Output.bson");
    _bindingsPath = Path.Combine(AppDataDirectory, "Bindings.bson");
  }

  public string NormalizeSoundKey(string keyOrPath)
  {
    if (string.Equals(keyOrPath, "stop", StringComparison.OrdinalIgnoreCase))
    {
      return "stop";
    }

    string normalized = keyOrPath.Replace('\\', '/');
    return Path.GetFileName(normalized);
  }

  public AppConfig LoadNetSettings()
  {
    if (!File.Exists(_netSettingsPath))
    {
      AppConfig defaultConfig = new() { Port = 5000, IpAddress = string.Empty };
      SaveNetSettings(defaultConfig);
      return defaultConfig;
    }

    try
    {
      using FileStream fs = new(_netSettingsPath, FileMode.Open, FileAccess.Read, FileShare.Read);
      using BsonDataReader reader = new(fs);
      return _serializer.Deserialize<AppConfig>(reader) ?? new AppConfig { Port = 5000, IpAddress = string.Empty };
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Error loading NetSettings.bson: {ex.Message}");
      return new AppConfig { Port = 5000, IpAddress = string.Empty };
    }
  }

  public void SaveNetSettings(AppConfig config)
  {
    WriteBsonAtomic(_netSettingsPath, config);
  }

  public string? LoadOutputDevice()
  {
    if (!File.Exists(_outputDevicePath)) return null;

    try
    {
      using FileStream fs = new(_outputDevicePath, FileMode.Open, FileAccess.Read, FileShare.Read);
      using BsonDataReader reader = new(fs);
      OutputDeviceConfig? config = _serializer.Deserialize<OutputDeviceConfig>(reader);
      return config?.OutputDevice;
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Error loading Output.bson: {ex.Message}");
      return null;
    }
  }

  public void SaveOutputDevice(string outputDeviceName)
  {
    WriteBsonAtomic(_outputDevicePath, new OutputDeviceConfig { OutputDevice = outputDeviceName });
  }

  public Dictionary<string, SoundBindingEntry> LoadBindings()
  {
    Dictionary<string, SoundBindingEntry> normalized = new(StringComparer.OrdinalIgnoreCase);
    if (!File.Exists(_bindingsPath)) return normalized;

    try
    {
      using FileStream fs = new(_bindingsPath, FileMode.Open, FileAccess.Read, FileShare.Read);
      using BsonDataReader reader = new(fs);
      Dictionary<string, SoundBindingEntry>? raw = _serializer.Deserialize<Dictionary<string, SoundBindingEntry>>(reader);
      if (raw == null) return normalized;

      foreach (KeyValuePair<string, SoundBindingEntry> entry in raw)
      {
        if (string.IsNullOrWhiteSpace(entry.Key) || entry.Value == null) continue;
        string key = NormalizeSoundKey(entry.Key);
        if (string.IsNullOrEmpty(key)) continue;
        normalized[key] = entry.Value;
      }
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Error loading Bindings.bson: {ex.Message}");
    }

    return normalized;
  }

  public void SaveBindings(IDictionary<string, SoundBindingEntry> bindings)
  {
    Dictionary<string, SoundBindingEntry> filtered = new(StringComparer.OrdinalIgnoreCase);
    foreach (KeyValuePair<string, SoundBindingEntry> entry in bindings)
    {
      if (entry.Value == null) continue;
      if (entry.Value.Binding == null && entry.Value.Volume == 100) continue;
      string key = NormalizeSoundKey(entry.Key);
      if (string.IsNullOrEmpty(key)) continue;
      filtered[key] = new SoundBindingEntry
      {
        Binding = entry.Value.Binding,
        Volume = entry.Value.Volume
      };
    }

    WriteBsonAtomic(_bindingsPath, filtered);
  }

  private void WriteBsonAtomic<T>(string targetPath, T value)
  {
    try
    {
      string? directory = Path.GetDirectoryName(targetPath);
      if (!string.IsNullOrEmpty(directory))
      {
        Directory.CreateDirectory(directory);
      }

      string tempPath = targetPath + ".tmp";
      using (FileStream fs = new(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
      using (BsonDataWriter writer = new(fs))
      {
        _serializer.Serialize(writer, value);
      }

      File.Move(tempPath, targetPath, overwrite: true);
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Error writing {Path.GetFileName(targetPath)}: {ex.Message}");
    }
  }
}
