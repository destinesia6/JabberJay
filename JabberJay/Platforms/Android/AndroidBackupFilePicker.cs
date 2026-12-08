using JabberJay.Services;

namespace JabberJay.Platforms.Android;

public class AndroidBackupFilePicker : IBackupFilePicker
{
  private static readonly FilePickerFileType ZipFileTypes = new(new Dictionary<DevicePlatform, IEnumerable<string>>
  {
    { DevicePlatform.Android, ["application/zip", "application/x-zip-compressed"] }
  });

  public Task<string?> PickSaveZipPathAsync(string suggestedFileName)
  {
    string tempZipPath = Path.Combine(FileSystem.CacheDirectory, suggestedFileName);
    return Task.FromResult<string?>(tempZipPath);
  }

  public async Task FinalizeExportAsync(string zipPath)
  {
    await Share.Default.RequestAsync(new ShareFileRequest
    {
      Title = "Save AppData Backup",
      File = new ShareFile(zipPath)
    });
  }

  public async Task<string?> PickOpenZipPathAsync()
  {
    FileResult? pickResult = await FilePicker.Default.PickAsync(new PickOptions
    {
      PickerTitle = "Select AppData Backup Zip",
      FileTypes = ZipFileTypes
    });

    if (pickResult == null) return null;

    string zipFilePath = pickResult.FullPath;
    if (zipFilePath.StartsWith("content://", StringComparison.OrdinalIgnoreCase))
    {
      string cachePath = Path.Combine(FileSystem.CacheDirectory, "import_temp.zip");
      await using Stream inputStream = await pickResult.OpenReadAsync();
      await using FileStream outputStream = File.Create(cachePath);
      await inputStream.CopyToAsync(outputStream);
      zipFilePath = cachePath;
    }

    return zipFilePath;
  }
}
