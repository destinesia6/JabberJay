using System.IO.Compression;

namespace JabberJay.Services;

public class BackupService : IBackupService
{
  private readonly ISettingsStore _settingsStore;
  private readonly IBackupFilePicker _filePicker;

  public BackupService(ISettingsStore settingsStore, IBackupFilePicker filePicker)
  {
    _settingsStore = settingsStore;
    _filePicker = filePicker;
  }

  public bool HasAppData()
  {
    string appDataDir = _settingsStore.AppDataDirectory;
    return Directory.Exists(appDataDir) && Directory.EnumerateFileSystemEntries(appDataDir).Any();
  }

  public Task<string?> PickSaveLocationAsync(string suggestedFileName) =>
    _filePicker.PickSaveZipPathAsync(suggestedFileName);

  public async Task CreateBackupAsync(string destinationZipPath)
  {
    string appDataDir = _settingsStore.AppDataDirectory;
    await Task.Run(() =>
    {
      if (File.Exists(destinationZipPath)) File.Delete(destinationZipPath);
      ZipFile.CreateFromDirectory(appDataDir, destinationZipPath, CompressionLevel.Optimal, includeBaseDirectory: false);
    });

    await _filePicker.FinalizeExportAsync(destinationZipPath);
  }

  public Task<string?> PickImportFileAsync() => _filePicker.PickOpenZipPathAsync();

  public bool ValidateBackupZip(string zipFilePath)
  {
    using ZipArchive archive = ZipFile.OpenRead(zipFilePath);
    return archive.Entries.Any(entry =>
      string.Equals(entry.FullName, "Sounds/", StringComparison.OrdinalIgnoreCase) ||
      string.Equals(entry.FullName, "Sounds\\", StringComparison.OrdinalIgnoreCase) ||
      string.Equals(entry.FullName, "Sounds", StringComparison.OrdinalIgnoreCase) ||
      entry.FullName.StartsWith("Sounds/", StringComparison.OrdinalIgnoreCase) ||
      entry.FullName.StartsWith("Sounds\\", StringComparison.OrdinalIgnoreCase));
  }

  public Task RestoreBackupAsync(string zipFilePath)
  {
    string appDataDir = _settingsStore.AppDataDirectory;
    string fullAppDataRoot = Path.GetFullPath(appDataDir);
    if (!fullAppDataRoot.EndsWith(Path.DirectorySeparatorChar))
    {
      fullAppDataRoot += Path.DirectorySeparatorChar;
    }

    return Task.Run(() =>
    {
      foreach (string filePath in Directory.GetFiles(appDataDir))
      {
        File.Delete(filePath);
      }

      foreach (string dirPath in Directory.GetDirectories(appDataDir))
      {
        if (Path.GetFileName(dirPath).StartsWith('.')) continue;
        Directory.Delete(dirPath, recursive: true);
      }

      using ZipArchive extractArchive = ZipFile.OpenRead(zipFilePath);
      foreach (ZipArchiveEntry entry in extractArchive.Entries)
      {
        string normalizedName = entry.FullName.Replace('\\', '/').TrimStart('/');
        if (string.IsNullOrEmpty(normalizedName)) continue;

        string relativePath = normalizedName.Replace('/', Path.DirectorySeparatorChar);
        string destinationPath = Path.GetFullPath(Path.Combine(appDataDir, relativePath));
        if (!destinationPath.StartsWith(fullAppDataRoot, StringComparison.OrdinalIgnoreCase)) continue;

        if (normalizedName.EndsWith('/'))
        {
          Directory.CreateDirectory(destinationPath);
          continue;
        }

        string? parentDir = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(parentDir))
        {
          Directory.CreateDirectory(parentDir);
        }

        entry.ExtractToFile(destinationPath, overwrite: true);
      }
    });
  }
}
