using JabberJay.Models;
using JabberJay.Services;
using Plugin.Maui.Audio;

namespace JabberJay.Platforms.Android;

public class AndroidAudioPlaybackService : IAudioPlaybackService, IDisposable
{
  private readonly object _lock = new();
  private readonly AudioManager _audioManager = new();
  private readonly List<(string FilePath, IAudioPlayer Player, int BaseVolume, Action Complete)> _playingSounds = [];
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
      double masterFactor = clamped / 100.0;
      List<(IAudioPlayer Player, int BaseVolume)> snapshot;
      lock (_lock)
      {
        snapshot = _playingSounds.Select(x => (x.Player, x.BaseVolume)).ToList();
      }

      foreach ((IAudioPlayer player, int baseVolume) in snapshot)
      {
        try
        {
          player.Volume = Math.Clamp((baseVolume / 100.0) * masterFactor, 0.0, 1.0);
        }
        catch
        {
        }
      }
    }
  }

  public IReadOnlyList<AudioOutputDevice> GetOutputDevices() => [];

  public AudioOutputDevice? GetDefaultOutputDevice(IReadOnlyList<AudioOutputDevice> devices) => null;

  public Task PlayAsync(string filePath, int volume, Action<TimeSpan>? onStarted = null, Action? onEnded = null, Action<string>? onError = null)
  {
    return Task.Run(() =>
    {
      IAudioPlayer? player = null;
      Action? completeAction = null;
      try
      {
        int clampedBase = Math.Clamp(volume, 0, 100);
        player = _audioManager.CreatePlayer(filePath);
        player.Volume = Math.Clamp((clampedBase / 100.0) * (_masterVolume / 100.0), 0.0, 1.0);

        int completed = 0;
        (string FilePath, IAudioPlayer Player, int BaseVolume, Action Complete) entry = default;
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
        entry = (filePath, player, clampedBase, CompletePlayback);
        lock (_lock)
        {
          _playingSounds.Add(entry);
        }

        double rawSeconds = player.Duration;
        TimeSpan duration = double.IsFinite(rawSeconds) && rawSeconds > 0
          ? TimeSpan.FromSeconds(rawSeconds)
          : TimeSpan.Zero;

        player.PlaybackEnded += onPlaybackEnded;
        player.Play();
        onStarted?.Invoke(duration);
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

  public Task StopFileAsync(string filePath)
  {
    List<(string FilePath, IAudioPlayer Player, int BaseVolume, Action Complete)> snapshot;
    lock (_lock)
    {
      snapshot = _playingSounds
        .Where(x => string.Equals(x.FilePath, filePath, StringComparison.OrdinalIgnoreCase))
        .ToList();
    }

    foreach ((_, IAudioPlayer player, _, Action complete) in snapshot)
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

    return Task.CompletedTask;
  }

  public void StopAll()
  {
    List<(string FilePath, IAudioPlayer Player, int BaseVolume, Action Complete)> snapshot;
    lock (_lock)
    {
      snapshot = [.. _playingSounds];
    }

    foreach ((_, IAudioPlayer player, _, Action complete) in snapshot)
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
