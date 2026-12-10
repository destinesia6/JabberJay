using JabberJay.Models;
using JabberJay.Services;
using NAudio.Wave;

namespace JabberJay.Platforms.Windows;

public class WindowsAudioPlaybackService : IAudioPlaybackService, IDisposable
{
  private readonly object _lock = new();
  private readonly List<(string FilePath, WaveOutEvent Device, AudioFileReader Reader, int BaseVolume, TaskCompletionSource DisposedTcs)> _playingSounds = [];
  private volatile int _masterVolume = 100;

  public int SelectedDeviceNumber { get; set; } = -1;

  public int MasterVolume
  {
    get => _masterVolume;
    set
    {
      int clamped = Math.Clamp(value, 0, 100);
      if (_masterVolume == clamped)
      {
        return;
      }

      _masterVolume = clamped;
      float masterFactor = clamped / 100f;
      List<(AudioFileReader Reader, int BaseVolume)> snapshot;
      lock (_lock)
      {
        snapshot = _playingSounds.Select(x => (x.Reader, x.BaseVolume)).ToList();
      }

      foreach ((AudioFileReader reader, int baseVolume) in snapshot)
      {
        try
        {
          reader.Volume = Math.Clamp((baseVolume / 100f) * masterFactor, 0f, 1f);
        }
        catch (ObjectDisposedException)
        {
        }
      }
    }
  }

  public IReadOnlyList<AudioOutputDevice> GetOutputDevices()
  {
    int count = WaveOut.DeviceCount;
    List<AudioOutputDevice> devices = new(count);
    for (int n = 0; n < count; n++)
    {
      WaveOutCapabilities caps = WaveOut.GetCapabilities(n);
      devices.Add(new AudioOutputDevice
      {
        DeviceNumber = n,
        ProductName = caps.ProductName
      });
    }
    return devices;
  }

  public AudioOutputDevice? GetDefaultOutputDevice(IReadOnlyList<AudioOutputDevice> devices)
  {
    AudioOutputDevice? voicemeeter = devices.FirstOrDefault(d =>
      d.ProductName.Contains("Voicemeeter Input", StringComparison.OrdinalIgnoreCase));
    return voicemeeter ?? devices.FirstOrDefault();
  }

  public Task PlayAsync(string filePath, int volume, Action<TimeSpan>? onStarted = null, Action? onEnded = null, Action<string>? onError = null)
  {
    return Task.Run(async () =>
    {
      int deviceNumber = SelectedDeviceNumber;
      if (deviceNumber == -1)
      {
        IReadOnlyList<AudioOutputDevice> devices = GetOutputDevices();
        AudioOutputDevice? fallback = GetDefaultOutputDevice(devices);
        if (fallback != null)
        {
          deviceNumber = fallback.DeviceNumber;
          SelectedDeviceNumber = deviceNumber;
        }
      }

      if (deviceNumber == -1)
      {
        onError?.Invoke("Output not found.");
        return;
      }

      WaveOutEvent? outputDevice = null;
      AudioFileReader? audioFileReader = null;
      EventHandler<StoppedEventArgs>? onStopped = null;
      (string FilePath, WaveOutEvent Device, AudioFileReader Reader, int BaseVolume, TaskCompletionSource DisposedTcs) entry = default;
      TaskCompletionSource disposedTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
      bool addedToPlaying = false;

      try
      {
        int clampedBase = Math.Clamp(volume, 0, 100);
        float effectiveVolume = Math.Clamp((clampedBase / 100f) * (_masterVolume / 100f), 0f, 1f);

        outputDevice = new WaveOutEvent { DeviceNumber = deviceNumber };
        audioFileReader = new AudioFileReader(filePath)
        {
          Volume = effectiveVolume
        };
        TimeSpan duration = audioFileReader.TotalTime > TimeSpan.Zero ? audioFileReader.TotalTime : TimeSpan.Zero;
        outputDevice.Init(audioFileReader);

        TaskCompletionSource<StoppedEventArgs?> stoppedTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        onStopped = (_, args) => stoppedTcs.TrySetResult(args);
        outputDevice.PlaybackStopped += onStopped;

        entry = (NormalizePath(filePath), outputDevice, audioFileReader, clampedBase, disposedTcs);
        lock (_lock)
        {
          _playingSounds.Add(entry);
          addedToPlaying = true;
        }

        outputDevice.Play();
        onStarted?.Invoke(duration);

        if (outputDevice.PlaybackState == PlaybackState.Stopped)
        {
          stoppedTcs.TrySetResult(null);
        }

        StoppedEventArgs? stoppedArgs = await stoppedTcs.Task.ConfigureAwait(false);
        if (stoppedArgs?.Exception != null)
        {
          onError?.Invoke(stoppedArgs.Exception.Message);
        }
      }
      catch (Exception ex)
      {
        onError?.Invoke(ex.Message);
      }
      finally
      {
        if (outputDevice != null)
        {
          if (addedToPlaying)
          {
            lock (_lock)
            {
              _playingSounds.Remove(entry);
            }
          }

          if (onStopped != null)
          {
            outputDevice.PlaybackStopped -= onStopped;
          }

          try
          {
            outputDevice.Stop();
          }
          catch (ObjectDisposedException)
          {
          }

          outputDevice.Dispose();
        }

        audioFileReader?.Dispose();
        disposedTcs.TrySetResult();
        onEnded?.Invoke();
      }
    });
  }

  public async Task StopFileAsync(string filePath)
  {
    string target = NormalizePath(filePath);
    List<(WaveOutEvent Device, TaskCompletionSource DisposedTcs)> matched;
    lock (_lock)
    {
      matched = _playingSounds
        .Where(x => string.Equals(x.FilePath, target, StringComparison.OrdinalIgnoreCase))
        .Select(x => (x.Device, x.DisposedTcs))
        .ToList();
    }

    if (matched.Count == 0)
    {
      return;
    }

    foreach ((WaveOutEvent device, _) in matched)
    {
      try
      {
        device.Stop();
      }
      catch (ObjectDisposedException)
      {
      }
    }

    await Task.WhenAny(
      Task.WhenAll(matched.Select(x => x.DisposedTcs.Task)),
      Task.Delay(1500)).ConfigureAwait(false);
  }

  private static string NormalizePath(string path)
  {
    try
    {
      return Path.GetFullPath(path);
    }
    catch
    {
      return path;
    }
  }

  public void StopAll()
  {
    List<WaveOutEvent> snapshot;
    lock (_lock)
    {
      snapshot = _playingSounds.Select(x => x.Device).ToList();
    }

    foreach (WaveOutEvent sound in snapshot)
    {
      try
      {
        sound.Stop();
      }
      catch (ObjectDisposedException)
      {
      }
    }
  }

  public void Dispose()
  {
    StopAll();
    GC.SuppressFinalize(this);
  }
}
