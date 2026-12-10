using JabberJay.Services;

namespace JabberJay.Platforms.Android;

public class AndroidSoundImportService : ISoundImportService
{
  private readonly ApiService _apiService;
  private readonly ISoundLibraryService _libraryService;

  public bool HasLocalDownloader => false;

  public AndroidSoundImportService(ApiService apiService, ISoundLibraryService libraryService)
  {
    _apiService = apiService;
    _libraryService = libraryService;
  }

  public Task<SoundImportResult> ImportFromUrlAsync(
    string url,
    string? outputDirectory = null,
    IProgress<SoundImportProgress>? progress = null,
    CancellationToken cancellationToken = default) =>
    CloudSoundImporter.ImportAsync(
      _apiService,
      string.IsNullOrWhiteSpace(outputDirectory) ? _libraryService.SoundsDirectory : outputDirectory,
      url,
      progress,
      usedCloudFallback: false,
      cancellationToken);
}
