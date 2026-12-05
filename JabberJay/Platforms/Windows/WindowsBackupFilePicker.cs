using JabberJay.Services;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace JabberJay.Platforms.Windows;

public class WindowsBackupFilePicker : IBackupFilePicker
{
  public async Task<string?> PickSaveZipPathAsync(string suggestedFileName)
  {
    FileSavePicker savePicker = new() { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
    savePicker.FileTypeChoices.Add("ZIP Archive", new List<string> { ".zip" });
    savePicker.SuggestedFileName = suggestedFileName;

    InitializePicker(savePicker);

    StorageFile? file = await savePicker.PickSaveFileAsync();
    return file?.Path;
  }

  public Task FinalizeExportAsync(string zipPath) => Task.CompletedTask;

  public async Task<string?> PickOpenZipPathAsync()
  {
    FileOpenPicker openPicker = new()
    {
      ViewMode = PickerViewMode.Thumbnail,
      SuggestedStartLocation = PickerLocationId.DocumentsLibrary
    };
    openPicker.FileTypeFilter.Add(".zip");

    InitializePicker(openPicker);

    StorageFile? file = await openPicker.PickSingleFileAsync();
    return file?.Path;
  }

  private static void InitializePicker(object picker)
  {
    MauiWinUIWindow? window = Application.Current?.Windows.FirstOrDefault()?.Handler?.PlatformView as MauiWinUIWindow;
    if (window != null)
    {
      InitializeWithWindow.Initialize(picker, window.WindowHandle);
    }
  }
}
