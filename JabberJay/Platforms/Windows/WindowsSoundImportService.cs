using System.Buffers;
using JabberJay.Services;
using YoutubeDLSharp;
using YoutubeDLSharp.Metadata;
using YoutubeDLSharp.Options;
using YtdlDownloadProgress = YoutubeDLSharp.DownloadProgress;

namespace JabberJay.Platforms.Windows;

public class WindowsSoundImportService : ISoundImportService
{
  private static readonly SearchValues<char> InvalidFileNameChars = SearchValues.Create(Path.GetInvalidFileNameChars());
  private readonly ApiService _apiService;
  private readonly ISoundLibraryService _libraryService;
  private readonly string _ytDlpPath = string.Empty;
  private readonly string _windowsToolsPath = string.Empty;

  public bool HasLocalDownloader { get; }

  public WindowsSoundImportService(ApiService apiService, ISoundLibraryService libraryService)
  {
    _apiService = apiService;
    _libraryService = libraryService;

    try
    {
      string windowsPath = Path.Combine(AppContext.BaseDirectory, "Platforms", "Windows");
      string ytDlpPath = Path.Combine(windowsPath, "yt-dlp.exe");
      string ffmpegPath = Path.Combine(windowsPath, "ffmpeg.exe");
      string ffprobePath = Path.Combine(windowsPath, "ffprobe.exe");
      if (File.Exists(ytDlpPath) && File.Exists(ffmpegPath) && File.Exists(ffprobePath))
      {
        _ytDlpPath = ytDlpPath;
        _windowsToolsPath = windowsPath;
        HasLocalDownloader = true;
      }
    }
    catch (Exception ex)
    {
      Console.WriteLine(ex.Message);
    }
  }

  public async Task<SoundImportResult> ImportFromUrlAsync(
    string url,
    string? outputDirectory = null,
    IProgress<SoundImportProgress>? progress = null,
    CancellationToken cancellationToken = default)
  {
    string targetDir = string.IsNullOrWhiteSpace(outputDirectory)
      ? _libraryService.SoundsDirectory
      : outputDirectory;

    if (!Directory.Exists(targetDir))
    {
      Directory.CreateDirectory(targetDir);
    }

    if (!HasLocalDownloader)
    {
      return await CloudSoundImporter.ImportAsync(
        _apiService,
        targetDir,
        url,
        progress,
        usedCloudFallback: true,
        cancellationToken);
    }

    bool isStaging = !string.Equals(
      Path.GetFullPath(targetDir),
      Path.GetFullPath(_libraryService.SoundsDirectory),
      StringComparison.OrdinalIgnoreCase);

    try
    {
      YoutubeDL ytdl = new()
      {
        YoutubeDLPath = _ytDlpPath,
        FFmpegPath = _windowsToolsPath,
        OutputFolder = targetDir,
        OutputFileTemplate = "%(title)s.%(ext)s"
      };

      progress?.Report(new SoundImportProgress(0, "Fetching video info..."));
      using CancellationTokenSource metadataCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
      metadataCts.CancelAfter(TimeSpan.FromMinutes(1));

      RunResult<VideoData> metaDataRes = await ytdl.RunVideoDataFetch(url, ct: metadataCts.Token);
      if (!metaDataRes.Success || metaDataRes.Data == null || string.IsNullOrEmpty(metaDataRes.Data.Title))
      {
        return new SoundImportResult(false, ErrorMessage: "Failed to fetch metadata");
      }

      string newSoundName = SanitizeFileName(metaDataRes.Data.Title);
      if (string.IsNullOrWhiteSpace(newSoundName))
      {
        newSoundName = "imported_sound";
      }

      progress?.Report(new SoundImportProgress(0, "Checking existing sounds..."));

      string expectedFilePath = isStaging
        ? AllocateUniquePath(targetDir, newSoundName, ".mp3")
        : Path.Combine(targetDir, $"{newSoundName}.mp3");

      if (!isStaging && File.Exists(expectedFilePath))
      {
        return new SoundImportResult(false, ErrorMessage: $"The sound {newSoundName} already exists", AlreadyExists: true);
      }

      string targetBaseName = Path.GetFileNameWithoutExtension(expectedFilePath);
      progress?.Report(new SoundImportProgress(0, "Starting download..."));
      string escapedOutputName = targetBaseName.Replace("%", "%%");
      OptionSet options = new()
      {
        ExtractAudio = true,
        AudioFormat = AudioConversionFormat.Mp3,
        AudioQuality = 0,
        NoPlaylist = true,
        FfmpegLocation = _windowsToolsPath,
        Format = "bestaudio[acodec!=none]/best[acodec!=?none][vcodec^=h264]/best[acodec!=?none][vcodec^=avc]/best[acodec!=?none][vcodec!=?h265][vcodec!=?hevc]/best[acodec!=?none]/best",
        Output = Path.Combine(targetDir, $"{escapedOutputName}.%(ext)s")
      };

      int lastReportedPercent = -1;
      DownloadState? lastReportedState = null;

      IProgress<YtdlDownloadProgress> ytdlProgress = new Progress<YtdlDownloadProgress>(p =>
      {
        if (p.State == DownloadState.Downloading)
        {
          int percent = (int)Math.Round(p.Progress * 100);
          if (lastReportedState == p.State && percent == lastReportedPercent)
          {
            return;
          }

          lastReportedState = p.State;
          lastReportedPercent = percent;
          progress?.Report(new SoundImportProgress(p.Progress, $"Downloading... {percent}%"));
          return;
        }

        if (lastReportedState == p.State)
        {
          return;
        }

        lastReportedState = p.State;
        switch (p.State)
        {
          case DownloadState.PostProcessing:
            progress?.Report(new SoundImportProgress(1, "Processing audio..."));
            break;
          case DownloadState.Error:
            progress?.Report(new SoundImportProgress(0, "Error, download canceled"));
            break;
          default:
            progress?.Report(new SoundImportProgress(p.Progress, p.State.ToString()));
            break;
        }
      });

      using CancellationTokenSource downloadCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
      downloadCts.CancelAfter(TimeSpan.FromMinutes(5));

      RunResult<string> res = await ytdl.RunAudioDownload(
        url,
        format: AudioConversionFormat.Mp3,
        overrideOptions: options,
        ct: downloadCts.Token,
        progress: ytdlProgress);

      if (!res.Success)
      {
        string errorText = string.Join(Environment.NewLine, res.ErrorOutput);
        if (isStaging)
        {
          CleanupFailedStagingFiles(targetDir, targetBaseName);
        }

        if (errorText.Contains("ffprobe", StringComparison.OrdinalIgnoreCase) ||
            errorText.Contains("audio codec", StringComparison.OrdinalIgnoreCase))
        {
          SoundImportResult cloudResult = await CloudSoundImporter.ImportAsync(
            _apiService,
            targetDir,
            url,
            progress,
            usedCloudFallback: true,
            cancellationToken);
          if (cloudResult.Success)
          {
            return cloudResult;
          }
        }

        return new SoundImportResult(false, ErrorMessage: errorText);
      }

      progress?.Report(new SoundImportProgress(1, "Locating File..."));
      string? downloadedFilePath = ResolveDownloadedFilePath(expectedFilePath, res.Data, targetDir);
      if (downloadedFilePath == null)
      {
        return new SoundImportResult(false, ErrorMessage: "Could not find downloaded file at expected path.");
      }

      return new SoundImportResult(true, FilePath: downloadedFilePath);
    }
    catch (Exception ex)
    {
      return new SoundImportResult(false, ErrorMessage: ex.Message);
    }
  }

  private static void CleanupFailedStagingFiles(string directory, string baseName)
  {
    try
    {
      if (!Directory.Exists(directory) || string.IsNullOrWhiteSpace(baseName))
      {
        return;
      }

      foreach (string file in Directory.EnumerateFiles(directory, $"{baseName}.*"))
      {
        try
        {
          File.Delete(file);
        }
        catch
        {
        }
      }
    }
    catch
    {
    }
  }

  private static string AllocateUniquePath(string directory, string baseName, string extension)
  {
    string candidate = Path.Combine(directory, baseName + extension);
    int suffix = 2;
    while (File.Exists(candidate))
    {
      candidate = Path.Combine(directory, $"{baseName} ({suffix++}){extension}");
    }
    return candidate;
  }

  private static string? ResolveDownloadedFilePath(string expectedFilePath, string? outputData, string directory)
  {
    if (File.Exists(expectedFilePath))
    {
      return expectedFilePath;
    }

    if (!string.IsNullOrWhiteSpace(outputData))
    {
      if (File.Exists(outputData))
      {
        return outputData;
      }

      string fileName = Path.GetFileName(outputData);
      if (!string.IsNullOrEmpty(fileName))
      {
        string candidatePath = Path.Combine(directory, fileName);
        if (File.Exists(candidatePath))
        {
          return candidatePath;
        }
      }
    }

    return null;
  }

  private static string SanitizeFileName(string title)
  {
    string cleaned = title.Trim();
    if (cleaned.AsSpan().IndexOfAny(InvalidFileNameChars) >= 0)
    {
      cleaned = string.Create(cleaned.Length, cleaned, static (dest, src) =>
      {
        for (int i = 0; i < src.Length; i++)
        {
          char c = src[i];
          dest[i] = InvalidFileNameChars.Contains(c) ? '_' : c;
        }
      });
    }

    return cleaned.TrimEnd('.');
  }
}
