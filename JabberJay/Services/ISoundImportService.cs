namespace JabberJay.Services;

public record SoundImportProgress(double Progress, string StatusText);

public record SoundImportResult(
  bool Success,
  string? FilePath = null,
  string? ErrorMessage = null,
  bool AlreadyExists = false,
  bool UsedCloudFallback = false);

public interface ISoundImportService
{
  bool HasLocalDownloader { get; }
  Task<SoundImportResult> ImportFromUrlAsync(
    string url,
    string? outputDirectory = null,
    IProgress<SoundImportProgress>? progress = null,
    CancellationToken cancellationToken = default);
}
