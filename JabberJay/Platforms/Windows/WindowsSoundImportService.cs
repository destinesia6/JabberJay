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
    IProgress<SoundImportProgress>? progress = null,
    CancellationToken cancellationToken = default)
  {
    if (!HasLocalDownloader)
    {
      return await CloudSoundImporter.ImportAsync(
        _apiService,
        _libraryService.SoundsDirectory,
        url,
        progress,
        usedCloudFallback: true,
        cancellationToken);
    }

    try
    {
      YoutubeDL ytdl = new()
      {
        YoutubeDLPath = _ytDlpPath,
        FFmpegPath = _windowsToolsPath,
        OutputFolder = _libraryService.SoundsDirectory,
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
      progress?.Report(new SoundImportProgress(0, "Checking existing sounds..."));

      string expectedFilePath = Path.Combine(_libraryService.SoundsDirectory, $"{newSoundName}.mp3");
      if (File.Exists(expectedFilePath))
      {
        return new SoundImportResult(false, ErrorMessage: $"The sound {newSoundName} already exists", AlreadyExists: true);
      }

      progress?.Report(new SoundImportProgress(0, "Starting download..."));
      string escapedOutputName = newSoundName.Replace("%", "%%");
      OptionSet options = new()
      {
        ExtractAudio = true,
        AudioFormat = AudioConversionFormat.Mp3,
        AudioQuality = 0,
        NoPlaylist = true,
        Output = Path.Combine(_libraryService.SoundsDirectory, $"{escapedOutputName}.%(ext)s")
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
        return new SoundImportResult(false, ErrorMessage: string.Join(Environment.NewLine, res.ErrorOutput));
      }

      progress?.Report(new SoundImportProgress(1, "Locating File..."));
      string? downloadedFilePath = ResolveDownloadedFilePath(expectedFilePath, res.Data, _libraryService.SoundsDirectory);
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

  private static string? ResolveDownloadedFilePath(string expectedFilePath, string? outputData, string soundsDirectory)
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
        string candidatePath = Path.Combine(soundsDirectory, fileName);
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

    cleaned = cleaned.Trim().TrimEnd('.');
    return string.IsNullOrWhiteSpace(cleaned) ? "imported_sound" : cleaned;
  }
}
