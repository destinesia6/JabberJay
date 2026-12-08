using CommunityToolkit.Maui.Views;
using JabberJay.Helpers;
using JabberJay.Models;
using JabberJay.Services;

namespace JabberJay.Views.Popups;

public partial class SettingsPopup : Popup
{
  private readonly ISettingsStore _settingsStore;
  private readonly IBackupService _backupService;
  private readonly IDialogService _dialogService;
  private readonly Action? _onBeforeRestore;
  private readonly Func<Task>? _onRestored;
  private AppConfig _config = new() { Port = 5000, IpAddress = string.Empty };
  private bool _isClosed;

  public SettingsPopup(
    ISettingsStore settingsStore,
    IBackupService backupService,
    IDialogService dialogService,
    Action? onBeforeRestore = null,
    Func<Task>? onRestored = null)
  {
    InitializeComponent();
    _settingsStore = settingsStore;
    _backupService = backupService;
    _dialogService = dialogService;
    _onBeforeRestore = onBeforeRestore;
    _onRestored = onRestored;
    Closed += (_, _) => _isClosed = true;
    LoadConfig();
  }

  private void OnPopupOpened(object? sender, EventArgs e)
  {
    PopupCard.AnimatePopupEntrance();
  }

  private void LoadConfig()
  {
    _config = _settingsStore.LoadNetSettings();
    PortInput.Text = _config.Port.ToString();
    IPInput.Text = _config.IpAddress;
  }

  private async void OnExportClicked(object? sender, EventArgs e)
  {
    try
    {
      if (!_backupService.HasAppData())
      {
        await _dialogService.ShowAlertAsync("Warning", "The AppData directory is empty or does not exist.");
        return;
      }

      string zipName = $"JabberJay_Config_{DateTime.Now:yyyyMMdd_HHmmss}.zip";
      string? destinationPath = await _backupService.PickSaveLocationAsync(zipName);
      if (string.IsNullOrEmpty(destinationPath)) return;

      ExportButtonLabel.Text = "Loading...";
      await Task.Yield();

      await _backupService.CreateBackupAsync(destinationPath);

      ExportButtonLabel.Text = "Export";
      if (DeviceInfo.Platform == DevicePlatform.WinUI)
      {
        await _dialogService.ShowAlertAsync("Success", $"AppData backup successfully saved to:\n{destinationPath}");
      }
    }
    catch (Exception ex)
    {
      ExportButtonLabel.Text = "Export";
      await _dialogService.ShowAlertAsync("Error", $"Failed to create backup: {ex.Message}");
    }
  }

  private async void OnImportClicked(object? sender, EventArgs e)
  {
    try
    {
      string? zipFilePath = await _backupService.PickImportFileAsync();
      if (string.IsNullOrEmpty(zipFilePath)) return;

      ImportButtonLabel.Text = "Validating...";
      await Task.Yield();

      bool isValid = await Task.Run(() => _backupService.ValidateBackupZip(zipFilePath));
      if (!isValid)
      {
        await _dialogService.ShowAlertAsync("Invalid Backup", "The selected backup is invalid.");
        ImportButtonLabel.Text = "Import";
        await Task.Yield();
        return;
      }

      ImportButtonLabel.Text = "Import";
      await Task.Yield();

      bool confirm = await _dialogService.ShowConfirmAsync(
        "Confirm Restore",
        "Restoring a backup will replace your current app data files. Do you want to continue?");

      if (!confirm) return;

      ImportButtonLabel.Text = "Restoring...";
      await Task.Yield();

      _onBeforeRestore?.Invoke();
      await _backupService.RestoreBackupAsync(zipFilePath);

      ImportButtonLabel.Text = "Import";

      if (!_isClosed)
      {
        try
        {
          await CloseAsync();
        }
        catch (Exception ex)
        {
          Console.WriteLine($"Popup already closed: {ex.Message}");
        }
      }

      if (_onRestored != null)
      {
        await MainThread.InvokeOnMainThreadAsync(_onRestored);
      }

      await _dialogService.ShowAlertAsync("Success", "AppData successfully restored from backup!");
    }
    catch (Exception ex)
    {
      ImportButtonLabel.Text = "Import";
      await _dialogService.ShowAlertAsync("Error", $"Failed to restore backup: {ex.Message}");
    }
  }

  private async void OnSubmitClicked(object? sender, EventArgs e)
  {
    try
    {
      if (!int.TryParse(PortInput.Text, out int port))
      {
        await _dialogService.ShowAlertAsync("Input Error", "Please enter a valid port number.");
        return;
      }

      AppConfig latest = _settingsStore.LoadNetSettings();
      latest.Port = port;
      latest.IpAddress = IPInput.Text ?? string.Empty;
      _config = latest;
      _settingsStore.SaveNetSettings(latest);

      if (!_isClosed)
      {
        try
        {
          await CloseAsync();
        }
        catch (Exception ex)
        {
          Console.WriteLine($"Popup already closed: {ex.Message}");
        }
      }

      await _dialogService.ShowAlertAsync("Input Submitted", $"Port: {_config.Port}\nIP Address: {_config.IpAddress}");
    }
    catch (Exception ex)
    {
      await _dialogService.ShowAlertAsync("Error", $"Failed to save settings: {ex.Message}");
    }
  }
}
