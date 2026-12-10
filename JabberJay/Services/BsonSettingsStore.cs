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
  private readonly object _cacheLock = new();

  private AppConfig? _cachedNetSettings;
  private string? _cachedOutputDevice;
  private bool _outputDeviceLoaded;
  private Dictionary<string, SoundBindingEntry>? _cachedBindings;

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

  public void InvalidateCache()
  {
    lock (_cacheLock)
    {
      _cachedNetSettings = null;
      _cachedOutputDevice = null;
      _outputDeviceLoaded = false;
      _cachedBindings = null;
    }
  }

  public string NormalizeSoundKey(string keyOrPath)
  {
    if (string.Equals(keyOrPath, "stop", StringComparison.OrdinalIgnoreCase))
    {
      return "stop";
    }

    int lastSep = keyOrPath.AsSpan().LastIndexOfAny('\\', '/');
    return lastSep >= 0 ? keyOrPath[(lastSep + 1)..] : keyOrPath;
  }

  public AppConfig LoadNetSettings()
  {
    lock (_cacheLock)
    {
      if (_cachedNetSettings != null)
      {
        return CloneConfig(_cachedNetSettings);
      }
    }

    AppConfig loaded;
    if (!File.Exists(_netSettingsPath))
    {
      loaded = new AppConfig { Port = 5000, IpAddress = string.Empty };
      WriteBsonAtomic(_netSettingsPath, loaded);
    }
    else
    {
      try
      {
        using FileStream fs = new(_netSettingsPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        using BsonDataReader reader = new(fs);
        loaded = _serializer.Deserialize<AppConfig>(reader) ?? new AppConfig { Port = 5000, IpAddress = string.Empty };
      }
      catch (Exception ex)
      {
        Console.WriteLine($"Error loading NetSettings.bson: {ex.Message}");
        return new AppConfig { Port = 5000, IpAddress = string.Empty };
      }
    }

    lock (_cacheLock)
    {
      _cachedNetSettings = CloneConfig(loaded);
    }

    return loaded;
  }

  public void SaveNetSettings(AppConfig config)
  {
    AppConfig copy = CloneConfig(config);
    lock (_cacheLock)
    {
      _cachedNetSettings = copy;
    }

    WriteBsonAtomic(_netSettingsPath, copy);
  }

  public string? LoadOutputDevice()
  {
    lock (_cacheLock)
    {
      if (_outputDeviceLoaded)
      {
        return _cachedOutputDevice;
      }
    }

    string? loaded = null;
    if (File.Exists(_outputDevicePath))
    {
      try
      {
        using FileStream fs = new(_outputDevicePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        using BsonDataReader reader = new(fs);
        OutputDeviceConfig? config = _serializer.Deserialize<OutputDeviceConfig>(reader);
        loaded = config?.OutputDevice;
      }
      catch (Exception ex)
      {
        Console.WriteLine($"Error loading Output.bson: {ex.Message}");
        return null;
      }
    }

    lock (_cacheLock)
    {
      _cachedOutputDevice = loaded;
      _outputDeviceLoaded = true;
    }

    return loaded;
  }

  public void SaveOutputDevice(string outputDeviceName)
  {
    lock (_cacheLock)
    {
      _cachedOutputDevice = outputDeviceName;
      _outputDeviceLoaded = true;
    }

    WriteBsonAtomic(_outputDevicePath, new OutputDeviceConfig { OutputDevice = outputDeviceName });
  }

  public Dictionary<string, SoundBindingEntry> LoadBindings()
  {
    lock (_cacheLock)
    {
      if (_cachedBindings != null)
      {
        return CloneBindings(_cachedBindings);
      }
    }

    Dictionary<string, SoundBindingEntry> normalized = new(StringComparer.OrdinalIgnoreCase);
    if (!File.Exists(_bindingsPath))
    {
      lock (_cacheLock)
      {
        _cachedBindings = normalized;
      }
      return new Dictionary<string, SoundBindingEntry>(StringComparer.OrdinalIgnoreCase);
    }

    try
    {
      using FileStream fs = new(_bindingsPath, FileMode.Open, FileAccess.Read, FileShare.Read);
      using BsonDataReader reader = new(fs);
      Dictionary<string, SoundBindingEntry>? raw = _serializer.Deserialize<Dictionary<string, SoundBindingEntry>>(reader);
      if (raw != null)
      {
        foreach (KeyValuePair<string, SoundBindingEntry> entry in raw)
        {
          if (string.IsNullOrWhiteSpace(entry.Key) || entry.Value == null) continue;
          string key = NormalizeSoundKey(entry.Key);
          if (string.IsNullOrEmpty(key)) continue;
          normalized[key] = new SoundBindingEntry
          {
            Binding = entry.Value.Binding,
            Volume = entry.Value.Volume,
            IsFavorite = entry.Value.IsFavorite
          };
        }
      }
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Error loading Bindings.bson: {ex.Message}");
      return normalized;
    }

    lock (_cacheLock)
    {
      _cachedBindings = normalized;
    }

    return CloneBindings(normalized);
  }

  public void SaveBindings(IDictionary<string, SoundBindingEntry> bindings)
  {
    Dictionary<string, SoundBindingEntry> filtered = new(StringComparer.OrdinalIgnoreCase);
    foreach (KeyValuePair<string, SoundBindingEntry> entry in bindings)
    {
      if (entry.Value == null) continue;
      if (entry.Value.Binding == null && entry.Value.Volume == 100 && !entry.Value.IsFavorite) continue;
      string key = NormalizeSoundKey(entry.Key);
      if (string.IsNullOrEmpty(key)) continue;
      filtered[key] = new SoundBindingEntry
      {
        Binding = entry.Value.Binding,
        Volume = entry.Value.Volume,
        IsFavorite = entry.Value.IsFavorite
      };
    }

    lock (_cacheLock)
    {
      _cachedBindings = CloneBindings(filtered);
    }

    WriteBsonAtomic(_bindingsPath, filtered);
  }

  private static AppConfig CloneConfig(AppConfig source) => new()
  {
    Port = source.Port,
    IpAddress = source.IpAddress,
    ServerStarted = source.ServerStarted,
    MasterVolume = Math.Clamp(source.MasterVolume, 0, 100),
    CutPreviousOnPlay = source.CutPreviousOnPlay,
    Theme = source.Theme is "Light" or "Dark" or "System" ? source.Theme : "System",
    HideFirewallGuide = source.HideFirewallGuide
  };

  private static Dictionary<string, SoundBindingEntry> CloneBindings(Dictionary<string, SoundBindingEntry> source)
  {
    Dictionary<string, SoundBindingEntry> clone = new(source.Count, StringComparer.OrdinalIgnoreCase);
    foreach (KeyValuePair<string, SoundBindingEntry> kvp in source)
    {
      clone[kvp.Key] = new SoundBindingEntry
      {
        Binding = kvp.Value.Binding,
        Volume = kvp.Value.Volume,
        IsFavorite = kvp.Value.IsFavorite
      };
    }
    return clone;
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
