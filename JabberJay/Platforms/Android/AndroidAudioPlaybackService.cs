using JabberJay.Models;
using JabberJay.Services;
using Plugin.Maui.Audio;

namespace JabberJay.Platforms.Android;

public class AndroidAudioPlaybackService : IAudioPlaybackService, IDisposable
{
  private readonly object _lock = new();
  private readonly AudioManager _audioManager = new();
  private readonly List<(IAudioPlayer Player, Action Complete)> _playingSounds = [];

  public int SelectedDeviceNumber { get; set; } = -1;

  public IReadOnlyList<AudioOutputDevice> GetOutputDevices() => [];

  public AudioOutputDevice? GetDefaultOutputDevice(IReadOnlyList<AudioOutputDevice> devices) => null;

  public Task PlayAsync(string filePath, int volume, Action? onStarted = null, Action? onEnded = null, Action<string>? onError = null)
  {
    return Task.Run(() =>
    {
      IAudioPlayer? player = null;
      Action? completeAction = null;
      try
      {
        player = _audioManager.CreatePlayer(filePath);
        player.Volume = volume / 100.0;

        int completed = 0;
        (IAudioPlayer Player, Action Complete) entry = default;
        EventHandler? onPlaybackEnded = null;

        void CompletePlayback()
        {
          if (Interlocked.Exchange(ref completed, 1) != 0) return;

          lock (_lock)
          {
            _playingSounds.Remove(entry);
          }

          if (onPlaybackEnded != null)
          {
            player.PlaybackEnded -= onPlaybackEnded;
          }

          player.Dispose();
          onEnded?.Invoke();
        }

        completeAction = CompletePlayback;
        onPlaybackEnded = (_, _) => CompletePlayback();
        entry = (player, CompletePlayback);
        lock (_lock)
        {
          _playingSounds.Add(entry);
        }

        player.PlaybackEnded += onPlaybackEnded;
        onStarted?.Invoke();
        player.Play();
      }
      catch (Exception ex)
      {
        if (completeAction != null)
        {
          completeAction();
        }
        else
        {
          player?.Dispose();
          onEnded?.Invoke();
        }

        onError?.Invoke(ex.Message);
      }
    });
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

  public void Dispose()
  {
    StopAll();
    GC.SuppressFinalize(this);
  }
}
