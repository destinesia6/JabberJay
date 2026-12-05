using JabberJay.Models;
using JabberJay.Services;
using NAudio.Wave;

namespace JabberJay.Platforms.Windows;

public class WindowsAudioPlaybackService : IAudioPlaybackService
{
  private readonly object _lock = new();
  private readonly List<WaveOutEvent> _playingSounds = [];

  public int SelectedDeviceNumber { get; set; } = -1;

  public IReadOnlyList<AudioOutputDevice> GetOutputDevices()
  {
    List<AudioOutputDevice> devices = [];
    for (int n = 0; n < WaveOut.DeviceCount; n++)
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

  public async Task PlayAsync(string filePath, int volume, Action? onStarted = null, Action? onEnded = null, Action<string>? onError = null)
  {
    if (SelectedDeviceNumber == -1)
    {
      IReadOnlyList<AudioOutputDevice> devices = GetOutputDevices();
      AudioOutputDevice? fallback = GetDefaultOutputDevice(devices);
      if (fallback != null)
      {
        SelectedDeviceNumber = fallback.DeviceNumber;
      }
    }

    if (SelectedDeviceNumber == -1)
    {
      onError?.Invoke("Output not found.");
      return;
    }

    WaveOutEvent? outputDevice = null;
    try
    {
      outputDevice = new WaveOutEvent { DeviceNumber = SelectedDeviceNumber };
      await using AudioFileReader audioFileReader = new(filePath);
      audioFileReader.Volume = volume / 100f;
      outputDevice.Init(audioFileReader);
      lock (_lock)
      {
        _playingSounds.Add(outputDevice);
      }
      outputDevice.Play();
      onStarted?.Invoke();

      while (outputDevice.PlaybackState == PlaybackState.Playing)
      {
        await Task.Delay(100);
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
        lock (_lock)
        {
          _playingSounds.Remove(outputDevice);
        }
        outputDevice.Stop();
        outputDevice.Dispose();
      }
      onEnded?.Invoke();
    }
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
      sound.Stop();
    }
  }
}
