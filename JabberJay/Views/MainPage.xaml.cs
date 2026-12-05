using System.Diagnostics;
using CommunityToolkit.Maui.Views;
using CommunityToolkit.Mvvm.Input;
using H.NotifyIcon;
using JabberJay.Models;
#if WINDOWS
using JabberJay.Platforms.Windows;
#endif
using JabberJay.Services;
using JabberJay.ViewModels;
using JabberJay.Views.Popups;
using NetSparkleUpdater;
using NetSparkleUpdater.Events;

namespace JabberJay.Views;

public partial class MainPage : ContentPage
{
  private readonly MainViewModel _viewModel;
  private readonly IDialogService _dialogService;

#if WINDOWS
  private TaskbarIcon _trayPopup = new();
#endif

  public MainPage(MainViewModel viewModel, IDialogService dialogService)
  {
    InitializeComponent();
    _viewModel = viewModel;
    _dialogService = dialogService;
    BindingContext = _viewModel;

    _viewModel.RenameRequested += OnRenameRequested;
    _viewModel.VolumeRequested += OnVolumeRequested;
    _viewModel.RemoveRequested += OnRemoveRequested;
    _viewModel.UpdateAvailable += OnUpdateAvailable;
    _viewModel.UpdateDownloadStarted += (_, _) => MainThread.BeginInvokeOnMainThread(() =>
    {
      _viewModel.DownloadStatus = "Downloading Update...";
      _viewModel.IsDownloading = true;
    });
    _viewModel.UpdateDownloadProgress += (_, progress) => MainThread.BeginInvokeOnMainThread(() =>
    {
      _viewModel.DownloadProgress = progress;
    });
    _viewModel.UpdateDownloadFinished += OnUpdateDownloadFinished;
    _viewModel.UpdateDownloadFailed += (_, _) => _ = _dialogService.ShowAlertAsync("Error", "Failed to download update");
    _viewModel.ErrorOccurred += (_, err) => _ = _dialogService.ShowAlertAsync(err.Title, err.Message);

#if WINDOWS
    AddTrayIcon();
    PageContainer.Children.Remove(_trayPopup);
    AppClosingHandler.PageHide += ShowTrayIcon;
#endif

    MainThread.BeginInvokeOnMainThread(() =>
    {
      _viewModel.Initialize();
      if (_viewModel.ShowServerControls && !_viewModel.HasLocalDownloader)
      {
        ImportSound.IsEnabled = false;
      }
    });
  }

#if WINDOWS
  protected override void OnAppearing()
  {
    MainThread.BeginInvokeOnMainThread(() => ShowTrayIcon(null, null));
  }

  private void AddTrayIcon()
  {
    _trayPopup = new TaskbarIcon
    {
      IconSource = "jabberjay.ico",
      LeftClickCommand = ShowWindowCommand,
      NoLeftClickDelay = true
    };
    MenuFlyout menu = [];
    MenuFlyoutItem exitMenuItem = new()
    {
      Command = CloseAppCommand,
      Text = "Exit"
    };
    menu.Add(exitMenuItem);
    FlyoutBase.SetContextFlyout(_trayPopup, menu);
  }

  private void ShowTrayIcon(object? sender, EventArgs? e)
  {
    if (!PageContainer.Contains(_trayPopup))
    {
      PageContainer.Children.Add(_trayPopup);
    }
  }
#endif

  [RelayCommand]
  public void ShowWindow()
  {
#if WINDOWS
    AppClosingHandler.ShowApp();
    _trayPopup.IsEnabled = false;
#endif
  }

  [RelayCommand]
  public void CloseApp() => _viewModel.CloseApp();

  private void OnUpdateAvailable(object? sender, AppCastItem latestVersion)
  {
    _ = HandleUpdateAvailableAsync(latestVersion);
  }

  private async Task HandleUpdateAvailableAsync(AppCastItem latestVersion)
  {
    try
    {
#if WINDOWS
      if (await _dialogService.ShowConfirmAsync(
            "Update Available",
            $"An update to version {latestVersion.Version} is available. Do you want to download it?"))
      {
        _viewModel.DownloadUpdate(latestVersion);
      }
#else
      if (await _dialogService.ShowConfirmAsync(
            "Update Available",
            $"An update to version {latestVersion.Version} is available on the JabberJay github",
            "Update",
            "Later"))
      {
        await Launcher.Default.OpenAsync($"https://github.com/destinesia6/JabberJay/releases/tag/{latestVersion.Version}");
      }
#endif
    }
    catch (Exception ex)
    {
      Console.WriteLine(ex.Message);
    }
  }

  private void OnUpdateDownloadFinished(object? sender, DownloadFinishedEventArgs downloadedItem)
  {
    try
    {
      string updaterPath = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "Installer", "Installer.exe"));
      string originalDownloadPath = downloadedItem.FilePath;
      string targetDownloadPath = Path.Combine(Path.GetDirectoryName(originalDownloadPath) ?? string.Empty, "JabberJay.7z");
      if (targetDownloadPath != originalDownloadPath) File.Move(originalDownloadPath, targetDownloadPath, true);

      if (!File.Exists(updaterPath)) return;
      Process.Start(updaterPath, $"\"{targetDownloadPath}\"");
      Environment.Exit(0);
    }
    catch (Exception ex)
    {
      _ = _dialogService.ShowAlertAsync("Error", $"Failed to launch installer: {ex.Message}");
    }
  }

  public Task ReloadAppDataAsync()
  {
    if (!MainThread.IsMainThread)
    {
      return MainThread.InvokeOnMainThreadAsync(ReloadAppDataAsync);
    }

    _viewModel.ReloadAppData();
    SoundButtonPanel.InvalidateMeasure();
    StopContainer.InvalidateMeasure();
    return Task.CompletedTask;
  }

  public void ShowSettings(object sender, TappedEventArgs e)
  {
    this.ShowPopup(new SettingsPopup(
      _viewModel.SettingsStore,
      _viewModel.BackupService,
      _dialogService,
      _viewModel.StopPlayback,
      ReloadAppDataAsync));
  }

  private async void AddSoundButton_Clicked(object sender, EventArgs e)
  {
    try
    {
      FileResult? result = await FilePicker.PickAsync(new PickOptions
      {
        PickerTitle = "Select a sound file",
        FileTypes = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
        {
          { DevicePlatform.WinUI, [".mp3", ".wav"] },
          { DevicePlatform.Android, ["audio/mpeg"] },
          { DevicePlatform.iOS, ["public.mp3"] }
        })
      });

      if (result != null)
      {
        _viewModel.AddLocalSound(result.FullPath);
      }
    }
    catch (Exception ex)
    {
      await _dialogService.ShowAlertAsync("Error", $"Error picking or moving file: {ex.Message}");
    }
  }

  private async void ImportSoundButton_Clicked(object sender, EventArgs e)
  {
    try
    {
      string? url = await this.ShowPopupAsync(new ImportSoundPopup()) as string;
      if (url is null) return;

      if (string.IsNullOrWhiteSpace(url))
      {
        await _dialogService.ShowAlertAsync("Error", "URL cannot be empty.");
        return;
      }

      if (!Uri.TryCreate(url, UriKind.Absolute, out _))
      {
        await _dialogService.ShowAlertAsync("Error", "URL is not valid.");
        return;
      }

      if (_viewModel.ShowServerControls && !_viewModel.HasLocalDownloader)
      {
        await _dialogService.ShowAlertAsync("Error", "yt-dlp downloader not found or configured. Using remote API, this will not work for youtube links.");
      }

      SoundImportResult result = await _viewModel.ImportSoundFromUrlAsync(url);
      if (result.Success)
      {
        if (result.UsedCloudFallback && !string.IsNullOrEmpty(result.FilePath))
        {
          await _dialogService.ShowAlertAsync("Download Complete",
            $"'{Path.GetFileNameWithoutExtension(result.FilePath)}' has been downloaded!");
        }
        return;
      }

      string title = result.AlreadyExists ? "Already Exists" : "Error";
      await _dialogService.ShowAlertAsync(title, result.ErrorMessage ?? "Failed to import sound.");
    }
    catch (Exception ex)
    {
      await _dialogService.ShowAlertAsync("Error", $"Failed to import sound: {ex.Message}");
    }
  }

  private async void ToggleClient_Clicked(object sender, EventArgs e)
  {
    try
    {
      if (_viewModel.ClientToggle)
      {
        _viewModel.SetClientConnectingState(false);
        _viewModel.DisconnectRemote();
        return;
      }

      _viewModel.SetClientConnectingState(true);
      string serverIp = _viewModel.GetConfiguredRemoteIp();
      if (string.IsNullOrWhiteSpace(serverIp))
      {
        serverIp = await _dialogService.ShowPromptAsync("Enter PC IP address", "Enter the computers IP address:", "Connect") ?? string.Empty;
      }

      if (string.IsNullOrEmpty(serverIp))
      {
        await _viewModel.HandleMissingRemoteIpAsync();
        return;
      }

      await _viewModel.ConnectRemoteAsync(serverIp);
    }
    catch (Exception ex)
    {
      await _dialogService.ShowAlertAsync("Error", $"Remote connection error: {ex.Message}");
    }
  }

  private async void OnRenameRequested(object? sender, SoundItem item)
  {
    try
    {
      RenamePopup popup = new();
      string? newName = await this.ShowPopupAsync(popup) as string;
      if (!string.IsNullOrEmpty(newName))
      {
        _viewModel.RenameSound(item, newName);
      }
    }
    catch (Exception ex)
    {
      await _dialogService.ShowAlertAsync("Error", $"Error renaming sound: {ex.Message}");
    }
  }

  private async void OnVolumeRequested(object? sender, SoundItem item)
  {
    try
    {
      VolumePopup popup = new($"Volume: {item.DisplayName}", item.Volume);
      object? result = await this.ShowPopupAsync(popup);
      if (result is int newVol)
      {
        _viewModel.SetSoundVolume(item, newVol);
      }
    }
    catch (Exception ex)
    {
      await _dialogService.ShowAlertAsync("Error", $"Error setting volume: {ex.Message}");
    }
  }

  private async void OnRemoveRequested(object? sender, SoundItem item)
  {
    try
    {
      if (!await _dialogService.ShowConfirmAsync("Confirm", $"Are you sure you want to remove '{item.DisplayName}'?"))
      {
        return;
      }

      _viewModel.RemoveSound(item);
    }
    catch (Exception ex)
    {
      await _dialogService.ShowAlertAsync("Error", $"Error removing sound: {ex.Message}");
    }
  }
}
