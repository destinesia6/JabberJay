using JabberJay.Models;
using JabberJay.Services;
using NAudio.Wave;

namespace JabberJay.Platforms.Windows;

public class WindowsAudioPlaybackService : IAudioPlaybackService, IDisposable
{
  private readonly object _lock = new();
  private readonly List<WaveOutEvent> _playingSounds = [];

  public int SelectedDeviceNumber { get; set; } = -1;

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

  public Task PlayAsync(string filePath, int volume, Action? onStarted = null, Action? onEnded = null, Action<string>? onError = null)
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
      bool addedToPlaying = false;

      try
      {
        outputDevice = new WaveOutEvent { DeviceNumber = deviceNumber };
        audioFileReader = new AudioFileReader(filePath)
        {
          Volume = volume / 100f
        };
        outputDevice.Init(audioFileReader);

        TaskCompletionSource<StoppedEventArgs?> stoppedTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        onStopped = (_, args) => stoppedTcs.TrySetResult(args);
        outputDevice.PlaybackStopped += onStopped;

        lock (_lock)
        {
          _playingSounds.Add(outputDevice);
          addedToPlaying = true;
        }

        outputDevice.Play();
        onStarted?.Invoke();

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
              _playingSounds.Remove(outputDevice);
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
        onEnded?.Invoke();
      }
    });
  }

  public void StopAll()
  {
    List<WaveOutEvent> snapshot;
    lock (_lock)
    {
      snapshot = [.. _playingSounds];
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
