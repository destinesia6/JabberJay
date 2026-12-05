using JabberJay.Models;
using JabberJay.Services;
using Plugin.Maui.Audio;

namespace JabberJay.Platforms.Android;

public class AndroidAudioPlaybackService : IAudioPlaybackService
{
  private readonly object _lock = new();
  private readonly AudioManager _audioManager = new();
  private readonly List<(IAudioPlayer Player, Action Complete)> _playingSounds = [];

  public int SelectedDeviceNumber { get; set; } = -1;

  public IReadOnlyList<AudioOutputDevice> GetOutputDevices() => [];

  public AudioOutputDevice? GetDefaultOutputDevice(IReadOnlyList<AudioOutputDevice> devices) => null;

  public Task PlayAsync(string filePath, int volume, Action? onStarted = null, Action? onEnded = null, Action<string>? onError = null)
  {
    try
    {
      IAudioPlayer player = _audioManager.CreatePlayer(filePath);
      player.Volume = volume / 100.0;

      int completed = 0;
      (IAudioPlayer Player, Action Complete) entry = default;

      void CompletePlayback()
      {
        if (Interlocked.Exchange(ref completed, 1) != 0) return;

        lock (_lock)
        {
          _playingSounds.Remove(entry);
        }

        player.Dispose();
        onEnded?.Invoke();
      }

      entry = (player, CompletePlayback);
      lock (_lock)
      {
        _playingSounds.Add(entry);
      }

      player.PlaybackEnded += (_, _) => CompletePlayback();
      onStarted?.Invoke();
      player.Play();
    }
    catch (Exception ex)
    {
      onError?.Invoke(ex.Message);
      onEnded?.Invoke();
    }

    return Task.CompletedTask;
  }

  public void StopAll()
  {
    List<(IAudioPlayer Player, Action Complete)> snapshot;
    lock (_lock)
    {
      snapshot = [.. _playingSounds];
    }

    foreach ((IAudioPlayer player, Action complete) in snapshot)
    {
      try
      {
        player.Stop();
      }
      finally
      {
        complete();
      }
    }
  }
}
