using JabberJay.Models;

namespace JabberJay.Services;

public static class CloudSoundImporter
{
  public static async Task<SoundImportResult> ImportAsync(
    ApiService apiService,
    string outputDirectory,
    string url,
    IProgress<SoundImportProgress>? progress,
    bool usedCloudFallback,
    CancellationToken cancellationToken)
  {
    try
    {
      progress?.Report(new SoundImportProgress(0, "Requesting download URL from Cloud..."));
      AudioResponse? apiResponse = await apiService.RequestAudioDownloadUrl(url, cancellationToken);
      if (apiResponse == null || string.IsNullOrEmpty(apiResponse.DownloadUrl))
      {
        return new SoundImportResult(
          false,
          ErrorMessage: apiResponse?.Message ?? "Failed to get download URL from API.",
          UsedCloudFallback: usedCloudFallback);
      }

      progress?.Report(new SoundImportProgress(0, "Starting download..."));
      IProgress<DownloadProgress> apiProgress = new Progress<DownloadProgress>(p =>
      {
        string status = $"Downloading: {p.Percentage:P1} ({p.BytesReceived / 1024 / 1024}MB / {p.TotalBytes / 1024 / 1024}MB)";
        progress?.Report(new SoundImportProgress(p.Percentage, status));
      });

      string? downloadedFilePath = await apiService.DownloadFile(
        apiResponse.DownloadUrl,
        outputDirectory,
        apiProgress,
        cancellationToken);

      if (string.IsNullOrEmpty(downloadedFilePath) || !File.Exists(downloadedFilePath))
      {
        return new SoundImportResult(
          false,
          ErrorMessage: "Could not find downloaded file after API request.",
          UsedCloudFallback: usedCloudFallback);
      }

      return new SoundImportResult(true, FilePath: downloadedFilePath, UsedCloudFallback: usedCloudFallback);
    }
    catch (Exception ex)
    {
      return new SoundImportResult(
        false,
        ErrorMessage: $"An unexpected error occurred: {ex.Message}",
        UsedCloudFallback: usedCloudFallback);
    }
  }
}
