using System.Diagnostics;
using JabberJay.Models;
using JabberJay.Services;
using NAudio.Wave;

namespace JabberJay.Platforms.Windows;

public class WindowsAudioTrimService : IAudioTrimService, IDisposable
{
  private readonly ISoundLibraryService _libraryService;
  private readonly IAudioPlaybackService _playbackService;
  private readonly string _ffmpegPath;
  private readonly object _previewLock = new();

  private CancellationTokenSource? _previewCts;
  private WaveOutEvent? _previewDevice;
  private AudioFileReader? _previewReader;

  public WindowsAudioTrimService(ISoundLibraryService libraryService, IAudioPlaybackService playbackService)
  {
    _libraryService = libraryService;
    _playbackService = playbackService;
    string bundledFfmpeg = Path.Combine(AppContext.BaseDirectory, "Platforms", "Windows", "ffmpeg.exe");
    _ffmpegPath = File.Exists(bundledFfmpeg) ? bundledFfmpeg : "ffmpeg";
  }

  public Task<TimeSpan?> GetDurationAsync(string filePath, CancellationToken cancellationToken = default)
  {
    return Task.Run<TimeSpan?>(() =>
    {
      cancellationToken.ThrowIfCancellationRequested();
      try
      {
        using AudioFileReader reader = new(filePath);
        return reader.TotalTime > TimeSpan.Zero ? reader.TotalTime : null;
      }
      catch
      {
        return null;
      }
    }, cancellationToken);
  }

  public Task<float[]> GetWaveformPeaksAsync(
    string filePath,
    int bucketCount = 180,
    CancellationToken cancellationToken = default)
  {
    bucketCount = Math.Clamp(bucketCount, 16, 400);
    return Task.Run(() =>
    {
      float[] peaks = new float[bucketCount];
      try
      {
        using AudioFileReader reader = new(filePath);
        long totalBytes = reader.Length;
        long totalFloatSamples = totalBytes / sizeof(float);
        if (totalFloatSamples <= 0)
        {
          Array.Fill(peaks, 0.35f);
          return peaks;
        }

        float[] buffer = new float[8192];
        long sampleIndex = 0;
        int read;
        while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
        {
          cancellationToken.ThrowIfCancellationRequested();
          for (int i = 0; i < read; i++)
          {
            int bucket = (int)Math.Min(bucketCount - 1, (sampleIndex * bucketCount) / totalFloatSamples);
            float abs = Math.Abs(buffer[i]);
            if (abs > peaks[bucket])
            {
              peaks[bucket] = abs;
            }
            sampleIndex++;
          }
        }

        NormalizePeaks(peaks);
      }
      catch (OperationCanceledException)
      {
        throw;
      }
      catch
      {
        Array.Fill(peaks, 0.35f);
      }

      return peaks;
    }, cancellationToken);
  }

  public Task StartPreviewAsync(
    string filePath,
    TimeSpan start,
    TimeSpan end,
    Action<TimeSpan> onPositionChanged,
    Action onEnded,
    CancellationToken cancellationToken = default)
  {
    StopPreview();

    CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    lock (_previewLock)
    {
      _previewCts = cts;
    }

    CancellationToken token = cts.Token;
    return Task.Run(async () =>
    {
      WaveOutEvent? device = null;
      AudioFileReader? reader = null;
      EventHandler<StoppedEventArgs>? onStopped = null;

      try
      {
        int deviceNumber = _playbackService.SelectedDeviceNumber;
        if (deviceNumber == -1)
        {
          IReadOnlyList<AudioOutputDevice> devices = _playbackService.GetOutputDevices();
          deviceNumber = _playbackService.GetDefaultOutputDevice(devices)?.DeviceNumber ?? -1;
        }

        if (deviceNumber == -1)
        {
          return;
        }

        reader = new AudioFileReader(filePath)
        {
          Volume = Math.Clamp(_playbackService.MasterVolume / 100f, 0f, 1f)
        };

        TimeSpan total = reader.TotalTime > TimeSpan.Zero ? reader.TotalTime : end;
        TimeSpan clampedStart = start < TimeSpan.Zero ? TimeSpan.Zero : (start > total ? total : start);
        TimeSpan clampedEnd = end <= clampedStart ? total : (end > total ? total : end);
        reader.CurrentTime = clampedStart;

        device = new WaveOutEvent { DeviceNumber = deviceNumber };
        TaskCompletionSource stoppedTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        onStopped = (_, _) => stoppedTcs.TrySetResult();
        device.PlaybackStopped += onStopped;
        device.Init(reader);

        lock (_previewLock)
        {
          if (token.IsCancellationRequested)
          {
            return;
          }
          _previewDevice = device;
          _previewReader = reader;
        }

        device.Play();
        onPositionChanged(clampedStart);

        while (!token.IsCancellationRequested &&
               device.PlaybackState == PlaybackState.Playing &&
               !stoppedTcs.Task.IsCompleted)
        {
          reader.Volume = Math.Clamp(_playbackService.MasterVolume / 100f, 0f, 1f);
          TimeSpan pos = reader.CurrentTime;
          onPositionChanged(pos);

          if (pos >= clampedEnd)
          {
            break;
          }

          await Task.Delay(33, token).ConfigureAwait(false);
        }
      }
      catch (OperationCanceledException)
      {
      }
      catch
      {
      }
      finally
      {
        if (device != null && onStopped != null)
        {
          device.PlaybackStopped -= onStopped;
        }

        lock (_previewLock)
        {
          if (ReferenceEquals(_previewDevice, device))
          {
            _previewDevice = null;
          }
          if (ReferenceEquals(_previewReader, reader))
          {
            _previewReader = null;
          }
          if (ReferenceEquals(_previewCts, cts))
          {
            _previewCts = null;
          }
        }

        try { device?.Stop(); } catch { }
        try { device?.Dispose(); } catch { }
        try { reader?.Dispose(); } catch { }
        cts.Dispose();
        onEnded();
      }
    }, CancellationToken.None);
  }

  public void StopPreview()
  {
    CancellationTokenSource? cts;
    WaveOutEvent? device;
    AudioFileReader? reader;

    lock (_previewLock)
    {
      cts = _previewCts;
      _previewCts = null;
      device = _previewDevice;
      _previewDevice = null;
      reader = _previewReader;
      _previewReader = null;
    }

    try { cts?.Cancel(); } catch { }
    try { device?.Stop(); } catch { }
    try { device?.Dispose(); } catch { }
    try { reader?.Dispose(); } catch { }
  }

  public async Task<string> TrimToDirectoryAsync(
    string sourceFilePath,
    string outputDirectory,
    AudioTrimRange? trim,
    string? preferredBaseName = null,
    CancellationToken cancellationToken = default)
  {
    StopPreview();

    string sourceExt = Path.GetExtension(sourceFilePath);
    string normalizedExt = string.IsNullOrWhiteSpace(sourceExt) ? ".mp3" : sourceExt.ToLowerInvariant();
    string baseName = string.IsNullOrWhiteSpace(preferredBaseName)
      ? Path.GetFileNameWithoutExtension(sourceFilePath)
      : preferredBaseName;

    if (trim is not { HasTrim: true })
    {
      string fullTargetPath = AllocateUniqueOutputPath(outputDirectory, baseName, normalizedExt);
      if (!string.Equals(Path.GetFullPath(sourceFilePath), Path.GetFullPath(fullTargetPath), StringComparison.OrdinalIgnoreCase))
      {
        File.Copy(sourceFilePath, fullTargetPath, overwrite: false);
      }
      return fullTargetPath;
    }

    string outputExt = normalizedExt switch
    {
      ".mp3" or ".wav" or ".m4a" or ".aac" or ".flac" => normalizedExt,
      _ => ".mp3"
    };

    string outputPath = AllocateUniqueOutputPath(outputDirectory, baseName, outputExt);

    ProcessStartInfo psi = new()
    {
      FileName = _ffmpegPath,
      UseShellExecute = false,
      CreateNoWindow = true,
      RedirectStandardError = true,
      RedirectStandardOutput = true
    };

    psi.ArgumentList.Add("-y");
    psi.ArgumentList.Add("-i");
    psi.ArgumentList.Add(sourceFilePath);

    if (trim.Start is { TotalSeconds: > 0 } start)
    {
      psi.ArgumentList.Add("-ss");
      psi.ArgumentList.Add(AudioTrimRange.FormatSeconds(start));
    }

    if (trim.End is { } end)
    {
      psi.ArgumentList.Add("-to");
      psi.ArgumentList.Add(AudioTrimRange.FormatSeconds(end));
    }

    psi.ArgumentList.Add("-vn");
    switch (outputExt)
    {
      case ".mp3":
        psi.ArgumentList.Add("-c:a");
        psi.ArgumentList.Add("libmp3lame");
        psi.ArgumentList.Add("-q:a");
        psi.ArgumentList.Add("0");
        break;
      case ".wav":
        psi.ArgumentList.Add("-c:a");
        psi.ArgumentList.Add("pcm_s16le");
        break;
      case ".m4a":
        psi.ArgumentList.Add("-c:a");
        psi.ArgumentList.Add("aac");
        psi.ArgumentList.Add("-b:a");
        psi.ArgumentList.Add("192k");
        psi.ArgumentList.Add("-movflags");
        psi.ArgumentList.Add("+faststart");
        break;
      case ".aac":
        psi.ArgumentList.Add("-c:a");
        psi.ArgumentList.Add("aac");
        psi.ArgumentList.Add("-b:a");
        psi.ArgumentList.Add("192k");
        break;
      case ".flac":
        psi.ArgumentList.Add("-c:a");
        psi.ArgumentList.Add("flac");
        break;
    }

    psi.ArgumentList.Add(outputPath);

    try
    {
      using Process process = new() { StartInfo = psi };
      if (!process.Start())
      {
        throw new InvalidOperationException("Failed to start ffmpeg process.");
      }

      Task<string> stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
      await process.WaitForExitAsync(cancellationToken);
      string stderr = await stderrTask;

      if (process.ExitCode != 0 || !File.Exists(outputPath) || new FileInfo(outputPath).Length == 0)
      {
        TryDeleteFile(outputPath);
        throw new InvalidOperationException(string.IsNullOrWhiteSpace(stderr)
          ? $"ffmpeg exited with code {process.ExitCode}."
          : $"ffmpeg failed: {stderr.Trim()}");
      }

      return outputPath;
    }
    catch
    {
      TryDeleteFile(outputPath);
      throw;
    }
  }

  private string AllocateUniqueOutputPath(string outputDirectory, string baseName, string extension)
  {
    if (string.Equals(
          Path.GetFullPath(outputDirectory),
          Path.GetFullPath(_libraryService.SoundsDirectory),
          StringComparison.OrdinalIgnoreCase))
    {
      return _libraryService.GetUniqueSoundPath(baseName, extension);
    }

    if (!Directory.Exists(outputDirectory))
    {
      Directory.CreateDirectory(outputDirectory);
    }

    string candidate = Path.Combine(outputDirectory, baseName + extension);
    int suffix = 2;
    while (File.Exists(candidate))
    {
      candidate = Path.Combine(outputDirectory, $"{baseName} ({suffix++}){extension}");
    }

    return candidate;
  }

  private static void NormalizePeaks(float[] peaks)
  {
    float max = 0f;
    for (int i = 0; i < peaks.Length; i++)
    {
      if (peaks[i] > max)
      {
        max = peaks[i];
      }
    }

    if (max <= 0.0001f)
    {
      Array.Fill(peaks, 0.15f);
      return;
    }

    for (int i = 0; i < peaks.Length; i++)
    {
      peaks[i] = Math.Clamp(peaks[i] / max, 0.05f, 1.0f);
    }
  }

  private static void TryDeleteFile(string path)
  {
    try
    {
      if (File.Exists(path))
      {
        File.Delete(path);
      }
    }
    catch
    {
    }
  }

  public void Dispose()
  {
    StopPreview();
    GC.SuppressFinalize(this);
  }
}
