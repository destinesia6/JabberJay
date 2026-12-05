namespace JabberJay.Services;

public interface IBackupService
{
  bool HasAppData();
  bool ValidateBackupZip(string zipFilePath);
  Task<string?> PickSaveLocationAsync(string suggestedFileName);
  Task CreateBackupAsync(string destinationZipPath);
  Task<string?> PickImportFileAsync();
  Task RestoreBackupAsync(string zipFilePath);
}
