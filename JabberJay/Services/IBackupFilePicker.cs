namespace JabberJay.Services;

public interface IBackupFilePicker
{
  Task<string?> PickSaveZipPathAsync(string suggestedFileName);
  Task FinalizeExportAsync(string zipPath);
  Task<string?> PickOpenZipPathAsync();
}
