using System.Buffers.Binary;
using Android.Media;
using JabberJay.Models;
using JabberJay.Services;
using Java.Nio;

namespace JabberJay.Platforms.Android;

public class AndroidAudioTrimService : IAudioTrimService, IDisposable
{
  private readonly ISoundLibraryService _libraryService;
  private readonly IAudioPlaybackService _playbackService;
  private readonly object _previewLock = new();

  private CancellationTokenSource? _previewCts;
  private MediaPlayer? _previewPlayer;

  public AndroidAudioTrimService(ISoundLibraryService libraryService, IAudioPlaybackService playbackService)
  {
    _libraryService = libraryService;
    _playbackService = playbackService;
  }

  public Task<TimeSpan?> GetDurationAsync(string filePath, CancellationToken cancellationToken = default)
  {
    return Task.Run<TimeSpan?>(() =>
    {
      cancellationToken.ThrowIfCancellationRequested();
      using MediaMetadataRetriever retriever = new();
      try
      {
        retriever.SetDataSource(filePath);
        string? rawMs = retriever.ExtractMetadata(MetadataKey.Duration);
        if (long.TryParse(rawMs, out long durationMs) && durationMs > 0)
        {
          return TimeSpan.FromMilliseconds(durationMs);
        }
      }
      catch
      {
      }

      return null;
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
        string ext = Path.GetExtension(filePath).ToLowerInvariant();
        bool loaded = ext == ".wav" && TryReadWavePeaks(filePath, peaks, cancellationToken);
        if (!loaded)
        {
          loaded = TryReadCompressedPeaks(filePath, peaks, cancellationToken);
        }

        if (!loaded)
        {
          Array.Fill(peaks, 0.35f);
          return peaks;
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
      MediaPlayer? player = null;
      TaskCompletionSource completedTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
      EventHandler? onCompletion = null;

      try
      {
        player = new MediaPlayer();
        onCompletion = (_, _) => completedTcs.TrySetResult();
        player.Completion += onCompletion;
        player.SetDataSource(filePath);
        player.Prepare();

        float vol = Math.Clamp(_playbackService.MasterVolume / 100f, 0f, 1f);
        player.SetVolume(vol, vol);

        int totalMs = Math.Max(0, player.Duration);
        int startMs = (int)Math.Clamp(start.TotalMilliseconds, 0, totalMs > 0 ? totalMs : int.MaxValue);
        int endMs = end > start
          ? (int)Math.Clamp(end.TotalMilliseconds, startMs + 50, totalMs > 0 ? totalMs : int.MaxValue)
          : totalMs;

        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
          player.SeekTo(startMs, MediaPlayerSeekMode.Closest);
        }
        else
        {
          player.SeekTo(startMs);
        }

        lock (_previewLock)
        {
          if (token.IsCancellationRequested)
          {
            return;
          }
          _previewPlayer = player;
        }

        player.Start();
        onPositionChanged(TimeSpan.FromMilliseconds(startMs));

        while (!token.IsCancellationRequested && !completedTcs.Task.IsCompleted)
        {
          float currentVol = Math.Clamp(_playbackService.MasterVolume / 100f, 0f, 1f);
          player.SetVolume(currentVol, currentVol);

          int posMs = player.CurrentPosition;
          onPositionChanged(TimeSpan.FromMilliseconds(posMs));

          if (endMs > startMs && posMs >= endMs)
          {
            break;
          }

          if (!player.IsPlaying && posMs > startMs + 50)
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
        if (player != null && onCompletion != null)
        {
          player.Completion -= onCompletion;
        }

        lock (_previewLock)
        {
          if (ReferenceEquals(_previewPlayer, player))
          {
            _previewPlayer = null;
          }
          if (ReferenceEquals(_previewCts, cts))
          {
            _previewCts = null;
          }
        }

        if (player != null)
        {
          try { if (player.IsPlaying) player.Stop(); } catch { }
          try { player.Release(); } catch { }
          player.Dispose();
        }

        cts.Dispose();
        onEnded();
      }
    }, CancellationToken.None);
  }

  public void StopPreview()
  {
    CancellationTokenSource? cts;
    MediaPlayer? player;

    lock (_previewLock)
    {
      cts = _previewCts;
      _previewCts = null;
      player = _previewPlayer;
      _previewPlayer = null;
    }

    try { cts?.Cancel(); } catch { }
    if (player != null)
    {
      try { if (player.IsPlaying) player.Stop(); } catch { }
      try { player.Release(); } catch { }
      player.Dispose();
    }
  }

  public Task<string> TrimToDirectoryAsync(
    string sourceFilePath,
    string outputDirectory,
    AudioTrimRange? trim,
    string? preferredBaseName = null,
    CancellationToken cancellationToken = default)
  {
    StopPreview();

    return Task.Run(() =>
    {
      cancellationToken.ThrowIfCancellationRequested();

      string ext = Path.GetExtension(sourceFilePath).ToLowerInvariant();
      string normalizedExt = string.IsNullOrWhiteSpace(ext) ? ".mp3" : ext;
      string baseName = string.IsNullOrWhiteSpace(preferredBaseName)
        ? Path.GetFileNameWithoutExtension(sourceFilePath)
        : preferredBaseName;

      if (trim is not { HasTrim: true })
      {
        string fullTarget = AllocateUniqueOutputPath(outputDirectory, baseName, normalizedExt);
        if (!string.Equals(Path.GetFullPath(sourceFilePath), Path.GetFullPath(fullTarget), StringComparison.OrdinalIgnoreCase))
        {
          File.Copy(sourceFilePath, fullTarget, overwrite: false);
        }
        return fullTarget;
      }

      long startUs = trim.Start is { TotalMilliseconds: > 0 } s ? (long)(s.TotalMilliseconds * 1000.0) : 0L;
      long endUs = trim.End is { } e ? (long)(e.TotalMilliseconds * 1000.0) : long.MaxValue;
      if (endUs <= startUs)
      {
        throw new InvalidOperationException("End time must be after start time.");
      }

      if (normalizedExt == ".wav")
      {
        string wavTarget = AllocateUniqueOutputPath(outputDirectory, baseName, ".wav");
        if (TryTrimWaveFile(sourceFilePath, wavTarget, trim.Start ?? TimeSpan.Zero, trim.End))
        {
          return wavTarget;
        }
        TryDeleteFile(wavTarget);
      }

      if (normalizedExt is ".m4a" or ".aac")
      {
        string m4aTarget = AllocateUniqueOutputPath(outputDirectory, baseName, ".m4a");
        if (TryTrimWithMediaMuxer(sourceFilePath, m4aTarget, startUs, endUs, cancellationToken))
        {
          return m4aTarget;
        }
        TryDeleteFile(m4aTarget);
      }

      if (normalizedExt is ".mp3" or ".mpeg")
      {
        string mp3Target = AllocateUniqueOutputPath(outputDirectory, baseName, ".mp3");
        if (TryTrimMp3WithMediaExtractor(sourceFilePath, mp3Target, startUs, endUs, cancellationToken))
        {
          return mp3Target;
        }
        TryDeleteFile(mp3Target);
      }

      string fallbackWavePath = AllocateUniqueOutputPath(outputDirectory, baseName, ".wav");
      try
      {
        DecodeToWaveWithMediaCodec(sourceFilePath, fallbackWavePath, startUs, endUs, cancellationToken);
        return fallbackWavePath;
      }
      catch
      {
        TryDeleteFile(fallbackWavePath);
        throw;
      }
    }, cancellationToken);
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

  private static bool TryReadWavePeaks(string filePath, float[] peaks, CancellationToken ct)
  {
    try
    {
      using FileStream input = new(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
      if (input.Length < 44) return false;

      Span<byte> header = stackalloc byte[12];
      if (input.Read(header) != 12) return false;
      if (!header[..4].SequenceEqual("RIFF"u8) || !header[8..12].SequenceEqual("WAVE"u8)) return false;

      ushort audioFormat = 0;
      ushort bitsPerSample = 0;
      ushort blockAlign = 0;
      long dataOffset = -1;
      long dataLength = 0;

      Span<byte> chunkHeader = stackalloc byte[8];
      Span<byte> fmt = stackalloc byte[16];
      while (input.Position + 8 <= input.Length)
      {
        if (input.Read(chunkHeader) != 8) break;
        uint chunkSize = BinaryPrimitives.ReadUInt32LittleEndian(chunkHeader[4..8]);
        long chunkDataPos = input.Position;

        if (chunkHeader[..4].SequenceEqual("fmt "u8) && chunkSize >= 16)
        {
          if (input.Read(fmt) != 16) return false;
          audioFormat = BinaryPrimitives.ReadUInt16LittleEndian(fmt[0..2]);
          blockAlign = BinaryPrimitives.ReadUInt16LittleEndian(fmt[12..14]);
          bitsPerSample = BinaryPrimitives.ReadUInt16LittleEndian(fmt[14..16]);
        }
        else if (chunkHeader[..4].SequenceEqual("data"u8))
        {
          dataOffset = chunkDataPos;
          dataLength = Math.Min(chunkSize, input.Length - chunkDataPos);
          break;
        }

        long nextPos = chunkDataPos + chunkSize + (chunkSize & 1);
        if (nextPos <= input.Position || nextPos > input.Length) break;
        input.Position = nextPos;
      }

      if (dataOffset < 0 || dataLength <= 0 || blockAlign == 0 || (audioFormat != 1 && audioFormat != 3))
      {
        return false;
      }

      int bytesPerSample = Math.Max(1, bitsPerSample / 8);
      long totalSamples = dataLength / bytesPerSample;
      if (totalSamples <= 0) return false;

      input.Position = dataOffset;
      byte[] buffer = new byte[16384 - (16384 % bytesPerSample)];
      long sampleIndex = 0;
      long remaining = dataLength;
      int bucketCount = peaks.Length;

      while (remaining > 0)
      {
        ct.ThrowIfCancellationRequested();
        int toRead = (int)Math.Min(buffer.Length, remaining);
        int read = input.Read(buffer, 0, toRead);
        if (read <= 0) break;

        for (int offset = 0; offset + bytesPerSample <= read; offset += bytesPerSample)
        {
          float amp = 0f;
          if (audioFormat == 3 && bytesPerSample == 4)
          {
            amp = Math.Abs(BitConverter.ToSingle(buffer, offset));
          }
          else if (bytesPerSample == 2)
          {
            short s = BinaryPrimitives.ReadInt16LittleEndian(buffer.AsSpan(offset, 2));
            amp = Math.Abs(s / 32768f);
          }
          else if (bytesPerSample == 1)
          {
            amp = Math.Abs((buffer[offset] - 128) / 128f);
          }

          int bucket = (int)Math.Min(bucketCount - 1, (sampleIndex * bucketCount) / totalSamples);
          if (amp > peaks[bucket])
          {
            peaks[bucket] = amp;
          }
          sampleIndex++;
        }

        remaining -= read;
      }

      return true;
    }
    catch (OperationCanceledException)
    {
      throw;
    }
    catch
    {
      return false;
    }
  }

  private static bool TryReadCompressedPeaks(string filePath, float[] peaks, CancellationToken ct)
  {
    MediaExtractor? extractor = null;
    MediaCodec? codec = null;
    try
    {
      extractor = new MediaExtractor();
      extractor.SetDataSource(filePath);

      int audioTrack = FindAudioTrack(extractor);
      if (audioTrack < 0) return false;

      extractor.SelectTrack(audioTrack);
      MediaFormat format = extractor.GetTrackFormat(audioTrack);
      string? mime = format.GetString(MediaFormat.KeyMime);
      if (string.IsNullOrEmpty(mime)) return false;

      long durationUs = format.ContainsKey(MediaFormat.KeyDuration) ? format.GetLong(MediaFormat.KeyDuration) : 0;
      if (durationUs <= 0) return false;

      codec = MediaCodec.CreateDecoderByType(mime);
      codec.Configure(format, null, null, MediaCodecConfigFlags.None);
      codec.Start();

      int bucketCount = peaks.Length;
      MediaCodec.BufferInfo info = new();

      if (durationUs <= 35_000_000L)
      {
        bool inputEos = false;
        bool outputEos = false;
        byte[]? pcmScratch = null;

        while (!outputEos)
        {
          ct.ThrowIfCancellationRequested();

          if (!inputEos)
          {
            int inIdx = codec.DequeueInputBuffer(5000);
            if (inIdx >= 0)
            {
              ByteBuffer? inBuf = codec.GetInputBuffer(inIdx);
              if (inBuf != null)
              {
                int size = extractor.ReadSampleData(inBuf, 0);
                long pts = extractor.SampleTime;
                if (size < 0)
                {
                  codec.QueueInputBuffer(inIdx, 0, 0, 0, MediaCodecBufferFlags.EndOfStream);
                  inputEos = true;
                }
                else
                {
                  codec.QueueInputBuffer(inIdx, 0, size, pts, MediaCodecBufferFlags.None);
                  extractor.Advance();
                }
              }
            }
          }

          int outIdx = codec.DequeueOutputBuffer(info, 5000);
          if (outIdx >= 0)
          {
            if ((info.Flags & MediaCodecBufferFlags.EndOfStream) != 0)
            {
              outputEos = true;
            }

            if (info.Size > 0)
            {
              ByteBuffer? outBuf = codec.GetOutputBuffer(outIdx);
              if (outBuf != null)
              {
                if (pcmScratch == null || pcmScratch.Length < info.Size)
                {
                  pcmScratch = new byte[info.Size];
                }

                outBuf.Position(info.Offset);
                outBuf.Get(pcmScratch, 0, info.Size);

                int bucket = (int)Math.Clamp((info.PresentationTimeUs * bucketCount) / durationUs, 0, bucketCount - 1);
                float maxAmp = MeasurePcm16Peak(pcmScratch, info.Size);
                if (maxAmp > peaks[bucket])
                {
                  peaks[bucket] = maxAmp;
                }
              }
            }

            codec.ReleaseOutputBuffer(outIdx, false);
          }
        }
      }
      else
      {
        byte[]? pcmScratch = null;
        for (int b = 0; b < bucketCount; b++)
        {
          ct.ThrowIfCancellationRequested();
          long targetUs = (b * durationUs) / bucketCount;
          extractor.SeekTo(targetUs, MediaExtractorSeekTo.ClosestSync);
          codec.Flush();

          float peak = 0f;
          for (int step = 0; step < 6; step++)
          {
            int inIdx = codec.DequeueInputBuffer(4000);
            if (inIdx >= 0)
            {
              ByteBuffer? inBuf = codec.GetInputBuffer(inIdx);
              if (inBuf != null)
              {
                int size = extractor.ReadSampleData(inBuf, 0);
                long pts = extractor.SampleTime;
                if (size < 0)
                {
                  codec.QueueInputBuffer(inIdx, 0, 0, 0, MediaCodecBufferFlags.EndOfStream);
                  break;
                }
                codec.QueueInputBuffer(inIdx, 0, size, pts, MediaCodecBufferFlags.None);
                extractor.Advance();
              }
            }

            int outIdx = codec.DequeueOutputBuffer(info, 4000);
            if (outIdx >= 0)
            {
              if (info.Size > 0)
              {
                ByteBuffer? outBuf = codec.GetOutputBuffer(outIdx);
                if (outBuf != null)
                {
                  if (pcmScratch == null || pcmScratch.Length < info.Size)
                  {
                    pcmScratch = new byte[info.Size];
                  }
                  outBuf.Position(info.Offset);
                  outBuf.Get(pcmScratch, 0, info.Size);
                  float amp = MeasurePcm16Peak(pcmScratch, info.Size);
                  if (amp > peak) peak = amp;
                }
              }
              codec.ReleaseOutputBuffer(outIdx, false);
              if (peak > 0.01f && step >= 2) break;
            }
          }

          peaks[b] = peak;
        }
      }

      return true;
    }
    catch (OperationCanceledException)
    {
      throw;
    }
    catch
    {
      return false;
    }
    finally
    {
      try { codec?.Stop(); } catch { }
      try { codec?.Release(); } catch { }
      codec?.Dispose();
      try { extractor?.Release(); } catch { }
      extractor?.Dispose();
    }
  }

  private static float MeasurePcm16Peak(byte[] pcm, int length)
  {
    float max = 0f;
    for (int i = 0; i + 1 < length; i += 4)
    {
      short sample = BinaryPrimitives.ReadInt16LittleEndian(pcm.AsSpan(i, 2));
      float amp = Math.Abs(sample / 32768f);
      if (amp > max) max = amp;
    }
    return max;
  }

  private static void NormalizePeaks(float[] peaks)
  {
    float max = 0f;
    for (int i = 0; i < peaks.Length; i++)
    {
      if (peaks[i] > max) max = peaks[i];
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

  private static bool TryTrimWaveFile(string sourcePath, string destinationPath, TimeSpan start, TimeSpan? end)
  {
    try
    {
      using FileStream input = new(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
      if (input.Length < 44) return false;

      Span<byte> header = stackalloc byte[12];
      if (input.Read(header) != 12) return false;
      if (!header[..4].SequenceEqual("RIFF"u8) || !header[8..12].SequenceEqual("WAVE"u8)) return false;

      ushort audioFormat = 0;
      ushort channels = 0;
      int sampleRate = 0;
      ushort bitsPerSample = 0;
      ushort blockAlign = 0;
      long dataOffset = -1;
      long dataLength = 0;

      Span<byte> chunkHeader = stackalloc byte[8];
      Span<byte> fmt = stackalloc byte[16];
      while (input.Position + 8 <= input.Length)
      {
        if (input.Read(chunkHeader) != 8) break;
        uint chunkSize = BinaryPrimitives.ReadUInt32LittleEndian(chunkHeader[4..8]);
        long chunkDataPos = input.Position;

        if (chunkHeader[..4].SequenceEqual("fmt "u8) && chunkSize >= 16)
        {
          if (input.Read(fmt) != 16) return false;
          audioFormat = BinaryPrimitives.ReadUInt16LittleEndian(fmt[0..2]);
          channels = BinaryPrimitives.ReadUInt16LittleEndian(fmt[2..4]);
          sampleRate = BinaryPrimitives.ReadInt32LittleEndian(fmt[4..8]);
          blockAlign = BinaryPrimitives.ReadUInt16LittleEndian(fmt[12..14]);
          bitsPerSample = BinaryPrimitives.ReadUInt16LittleEndian(fmt[14..16]);
        }
        else if (chunkHeader[..4].SequenceEqual("data"u8))
        {
          dataOffset = chunkDataPos;
          dataLength = Math.Min(chunkSize, input.Length - chunkDataPos);
          break;
        }

        long nextPos = chunkDataPos + chunkSize + (chunkSize & 1);
        if (nextPos <= input.Position || nextPos > input.Length) break;
        input.Position = nextPos;
      }

      if (dataOffset < 0 || blockAlign == 0 || sampleRate <= 0 || channels == 0 || (audioFormat != 1 && audioFormat != 3))
      {
        return false;
      }

      long bytesPerSec = (long)sampleRate * blockAlign;
      long startByte = (long)(start.TotalSeconds * bytesPerSec);
      startByte -= startByte % blockAlign;
      startByte = Math.Clamp(startByte, 0, dataLength);

      long endByte = end.HasValue ? (long)(end.Value.TotalSeconds * bytesPerSec) : dataLength;
      endByte -= endByte % blockAlign;
      endByte = Math.Clamp(endByte, startByte, dataLength);

      long sliceLength = endByte - startByte;
      if (sliceLength <= 0 || sliceLength > int.MaxValue - 44) return false;

      using FileStream output = new(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
      WriteWaveHeader(output, audioFormat, channels, sampleRate, bitsPerSample, blockAlign, (uint)sliceLength);

      input.Position = dataOffset + startByte;
      byte[] buffer = new byte[65536];
      long remaining = sliceLength;
      while (remaining > 0)
      {
        int toRead = (int)Math.Min(buffer.Length, remaining);
        int read = input.Read(buffer, 0, toRead);
        if (read <= 0) break;
        output.Write(buffer, 0, read);
        remaining -= read;
      }

      return true;
    }
    catch
    {
      return false;
    }
  }

  private static bool TryTrimWithMediaMuxer(string sourcePath, string destinationPath, long startUs, long endUs, CancellationToken ct)
  {
    MediaExtractor? extractor = null;
    MediaMuxer? muxer = null;
    try
    {
      extractor = new MediaExtractor();
      extractor.SetDataSource(sourcePath);

      int audioTrack = FindAudioTrack(extractor);
      if (audioTrack < 0) return false;

      extractor.SelectTrack(audioTrack);
      MediaFormat format = extractor.GetTrackFormat(audioTrack);
      if (startUs > 0)
      {
        extractor.SeekTo(startUs, MediaExtractorSeekTo.PreviousSync);
      }

      muxer = new MediaMuxer(destinationPath, MuxerOutputType.Mpeg4);
      int muxerTrack = muxer.AddTrack(format);
      muxer.Start();

      int maxSize = format.ContainsKey(MediaFormat.KeyMaxInputSize)
        ? Math.Max(format.GetInteger(MediaFormat.KeyMaxInputSize), 65536)
        : 262144;
      ByteBuffer buffer = ByteBuffer.AllocateDirect(maxSize);
      MediaCodec.BufferInfo bufferInfo = new();
      bool wroteAny = false;

      while (true)
      {
        ct.ThrowIfCancellationRequested();
        bufferInfo.Offset = 0;
        int sampleSize = extractor.ReadSampleData(buffer, 0);
        if (sampleSize < 0) break;

        long pts = extractor.SampleTime;
        if (pts > endUs) break;

        if (pts >= startUs)
        {
          bufferInfo.Size = sampleSize;
          bufferInfo.PresentationTimeUs = pts - startUs;
          bufferInfo.Flags = (MediaCodecBufferFlags)(int)extractor.SampleFlags;
          muxer.WriteSampleData(muxerTrack, buffer, bufferInfo);
          wroteAny = true;
        }

        extractor.Advance();
      }

      muxer.Stop();
      return wroteAny && File.Exists(destinationPath) && new FileInfo(destinationPath).Length > 0;
    }
    catch (OperationCanceledException)
    {
      throw;
    }
    catch
    {
      return false;
    }
    finally
    {
      try { muxer?.Release(); } catch { }
      muxer?.Dispose();
      try { extractor?.Release(); } catch { }
      extractor?.Dispose();
    }
  }

  private static bool TryTrimMp3WithMediaExtractor(string sourcePath, string destinationPath, long startUs, long endUs, CancellationToken ct)
  {
    MediaExtractor? extractor = null;
    try
    {
      extractor = new MediaExtractor();
      extractor.SetDataSource(sourcePath);

      int audioTrack = FindAudioTrack(extractor);
      if (audioTrack < 0) return false;

      extractor.SelectTrack(audioTrack);
      if (startUs > 0)
      {
        extractor.SeekTo(startUs, MediaExtractorSeekTo.ClosestSync);
      }

      MediaFormat format = extractor.GetTrackFormat(audioTrack);
      int maxSize = format.ContainsKey(MediaFormat.KeyMaxInputSize)
        ? Math.Max(format.GetInteger(MediaFormat.KeyMaxInputSize), 65536)
        : 65536;

      ByteBuffer buffer = ByteBuffer.AllocateDirect(maxSize);
      byte[] managedBuffer = new byte[maxSize];

      using FileStream output = new(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
      bool wroteAny = false;

      while (true)
      {
        ct.ThrowIfCancellationRequested();
        int sampleSize = extractor.ReadSampleData(buffer, 0);
        if (sampleSize < 0) break;

        long pts = extractor.SampleTime;
        if (pts > endUs) break;

        if (pts >= startUs)
        {
          if (sampleSize > managedBuffer.Length)
          {
            managedBuffer = new byte[sampleSize];
          }

          buffer.Position(0);
          buffer.Get(managedBuffer, 0, sampleSize);
          output.Write(managedBuffer, 0, sampleSize);
          wroteAny = true;
        }

        buffer.Clear();
        extractor.Advance();
      }

      return wroteAny && output.Length > 0;
    }
    catch (OperationCanceledException)
    {
      throw;
    }
    catch
    {
      return false;
    }
    finally
    {
      try { extractor?.Release(); } catch { }
      extractor?.Dispose();
    }
  }

  private static void DecodeToWaveWithMediaCodec(string sourcePath, string destinationPath, long startUs, long endUs, CancellationToken ct)
  {
    MediaExtractor? extractor = null;
    MediaCodec? codec = null;
    try
    {
      extractor = new MediaExtractor();
      extractor.SetDataSource(sourcePath);

      int audioTrack = FindAudioTrack(extractor);
      if (audioTrack < 0)
      {
        throw new InvalidOperationException("No audio track found in selected file.");
      }

      extractor.SelectTrack(audioTrack);
      MediaFormat inputFormat = extractor.GetTrackFormat(audioTrack);
      string mime = inputFormat.GetString(MediaFormat.KeyMime)
        ?? throw new InvalidOperationException("Unknown audio MIME type.");

      if (startUs > 0)
      {
        extractor.SeekTo(startUs, MediaExtractorSeekTo.ClosestSync);
      }

      int channels = inputFormat.ContainsKey(MediaFormat.KeyChannelCount) ? inputFormat.GetInteger(MediaFormat.KeyChannelCount) : 2;
      int sampleRate = inputFormat.ContainsKey(MediaFormat.KeySampleRate) ? inputFormat.GetInteger(MediaFormat.KeySampleRate) : 44100;

      codec = MediaCodec.CreateDecoderByType(mime);
      codec.Configure(inputFormat, null, null, MediaCodecConfigFlags.None);
      codec.Start();

      using FileStream output = new(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
      byte[] placeholderHeader = new byte[44];
      output.Write(placeholderHeader, 0, placeholderHeader.Length);

      MediaCodec.BufferInfo info = new();
      bool sawInputEos = false;
      bool sawOutputEos = false;
      long totalPcmBytes = 0;

      while (!sawOutputEos)
      {
        ct.ThrowIfCancellationRequested();

        if (!sawInputEos)
        {
          int inputIndex = codec.DequeueInputBuffer(10000);
          if (inputIndex >= 0)
          {
            ByteBuffer? inputBuffer = codec.GetInputBuffer(inputIndex);
            if (inputBuffer != null)
            {
              int sampleSize = extractor.ReadSampleData(inputBuffer, 0);
              long sampleTime = extractor.SampleTime;
              if (sampleSize < 0 || sampleTime > endUs)
              {
                codec.QueueInputBuffer(inputIndex, 0, 0, 0, MediaCodecBufferFlags.EndOfStream);
                sawInputEos = true;
              }
              else
              {
                codec.QueueInputBuffer(inputIndex, 0, sampleSize, sampleTime, MediaCodecBufferFlags.None);
                extractor.Advance();
              }
            }
          }
        }

        int outputIndex = codec.DequeueOutputBuffer(info, 10000);
        if (outputIndex >= 0)
        {
          if ((info.Flags & MediaCodecBufferFlags.EndOfStream) != 0)
          {
            sawOutputEos = true;
          }

          if (info.Size > 0 && info.PresentationTimeUs >= startUs && info.PresentationTimeUs <= endUs)
          {
            ByteBuffer? outputBuffer = codec.GetOutputBuffer(outputIndex);
            if (outputBuffer != null)
            {
              byte[] pcm = new byte[info.Size];
              outputBuffer.Position(info.Offset);
              outputBuffer.Get(pcm, 0, info.Size);
              output.Write(pcm, 0, info.Size);
              totalPcmBytes += info.Size;
            }
          }

          codec.ReleaseOutputBuffer(outputIndex, false);
        }
        else if (outputIndex == (int)MediaCodecInfoState.OutputFormatChanged)
        {
          MediaFormat outFormat = codec.OutputFormat;
          if (outFormat.ContainsKey(MediaFormat.KeyChannelCount))
          {
            channels = outFormat.GetInteger(MediaFormat.KeyChannelCount);
          }
          if (outFormat.ContainsKey(MediaFormat.KeySampleRate))
          {
            sampleRate = outFormat.GetInteger(MediaFormat.KeySampleRate);
          }
        }
      }

      if (totalPcmBytes == 0)
      {
        throw new InvalidOperationException("No audio samples found in the specified trim range.");
      }

      output.Position = 0;
      WriteWaveHeader(output, 1, (ushort)channels, sampleRate, 16, (ushort)(channels * 2), (uint)totalPcmBytes);
    }
    finally
    {
      try { codec?.Stop(); } catch { }
      try { codec?.Release(); } catch { }
      codec?.Dispose();
      try { extractor?.Release(); } catch { }
      extractor?.Dispose();
    }
  }

  private static int FindAudioTrack(MediaExtractor extractor)
  {
    for (int i = 0; i < extractor.TrackCount; i++)
    {
      MediaFormat format = extractor.GetTrackFormat(i);
      string? mime = format.GetString(MediaFormat.KeyMime);
      if (mime != null && mime.StartsWith("audio/", StringComparison.OrdinalIgnoreCase))
      {
        return i;
      }
    }
    return -1;
  }

  private static void WriteWaveHeader(
    System.IO.Stream stream,
    ushort audioFormat,
    ushort channels,
    int sampleRate,
    ushort bitsPerSample,
    ushort blockAlign,
    uint dataLength)
  {
    Span<byte> header = stackalloc byte[44];
    "RIFF"u8.CopyTo(header[0..4]);
    BinaryPrimitives.WriteUInt32LittleEndian(header[4..8], 36 + dataLength);
    "WAVE"u8.CopyTo(header[8..12]);
    "fmt "u8.CopyTo(header[12..16]);
    BinaryPrimitives.WriteUInt32LittleEndian(header[16..20], 16);
    BinaryPrimitives.WriteUInt16LittleEndian(header[20..22], audioFormat);
    BinaryPrimitives.WriteUInt16LittleEndian(header[22..24], channels);
    BinaryPrimitives.WriteInt32LittleEndian(header[24..28], sampleRate);
    BinaryPrimitives.WriteInt32LittleEndian(header[28..32], sampleRate * blockAlign);
    BinaryPrimitives.WriteUInt16LittleEndian(header[32..34], blockAlign);
    BinaryPrimitives.WriteUInt16LittleEndian(header[34..36], bitsPerSample);
    "data"u8.CopyTo(header[36..40]);
    BinaryPrimitives.WriteUInt32LittleEndian(header[40..44], dataLength);
    stream.Write(header);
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
