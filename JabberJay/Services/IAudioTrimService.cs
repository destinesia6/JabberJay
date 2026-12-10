using JabberJay.Models;

namespace JabberJay.Services;

public interface IAudioTrimService
{
  Task<TimeSpan?> GetDurationAsync(string filePath, CancellationToken cancellationToken = default);

  Task<float[]> GetWaveformPeaksAsync(
    string filePath,
    int bucketCount = 180,
    CancellationToken cancellationToken = default);

  Task StartPreviewAsync(
    string filePath,
    TimeSpan start,
    TimeSpan end,
    Action<TimeSpan> onPositionChanged,
    Action onEnded,
    CancellationToken cancellationToken = default);

  void StopPreview();

  Task<string> TrimToDirectoryAsync(
    string sourceFilePath,
    string outputDirectory,
    AudioTrimRange? trim,
    string? preferredBaseName = null,
    CancellationToken cancellationToken = default);
}
