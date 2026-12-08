using System.ComponentModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.Input;
using JabberJay.Helpers;
using JabberJay.Models;
#if WINDOWS
using H.NotifyIcon;
using JabberJay.Platforms.Windows;
#endif
using JabberJay.Services;
using JabberJay.ViewModels;
using NetSparkleUpdater;
using NetSparkleUpdater.Events;

namespace JabberJay.Views;

public partial class MainPage : ContentPage
{
  private static readonly FilePickerFileType AudioFileTypes = new(new Dictionary<DevicePlatform, IEnumerable<string>>
  {
    { DevicePlatform.WinUI, [".mp3", ".wav"] },
    { DevicePlatform.Android, ["audio/mpeg"] },
    { DevicePlatform.iOS, ["public.mp3"] }
  });

  private readonly MainViewModel _viewModel;
  private readonly IDialogService _dialogService;

  private CancellationTokenSource? _toastCts;
  private bool _isSettingsOpen;
  private double _lastBoardWidth = -1;
  private bool _gridColumnsDispatchQueued;
  private bool _hasAppliedInitialGridColumns;

#if WINDOWS
  private TaskbarIcon? _trayPopup;
  private AppCastItem? _pendingUpdateItem;
  private IDispatcherTimer? _gridResizeTimer;
  private int _pendingGridColumns;
#endif

  public MainViewModel ViewModel => _viewModel;

  public MainPage(MainViewModel viewModel, IDialogService dialogService)
  {
    InitializeComponent();
    _viewModel = viewModel;
    _dialogService = dialogService;
    BindingContext = _viewModel;

    _viewModel.PropertyChanged += OnViewModelPropertyChanged;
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
    _viewModel.UpdateDownloadFailed += (_, _) => MainThread.BeginInvokeOnMainThread(() => ShowToast("Failed to download update", isError: true));
    _viewModel.ErrorOccurred += (_, err) => MainThread.BeginInvokeOnMainThread(() => ShowToast($"{err.Title}: {err.Message}", isError: true));

#if WINDOWS
    AddTrayIcon();
    AppClosingHandler.PageHide += OnPageHidden;
    AppClosingHandler.WindowShown += OnWindowShown;
#endif

    _ = InitializePageAsync();
  }

  private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
  {
    if (e.PropertyName is nameof(MainViewModel.IsBindingStopKey) or nameof(MainViewModel.HasStopBinding))
    {
      MainThread.BeginInvokeOnMainThread(UpdateStopBindVisualState);
    }
  }

  private void UpdateStopBindVisualState()
  {
    if (!_viewModel.ShowKeyBindings)
    {
      return;
    }

    StopBindBorder.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle
    {
      CornerRadius = _viewModel.HasStopBinding ? new CornerRadius(0) : new CornerRadius(0, 9, 0, 9)
    };

    Color? targetColor = _viewModel.IsBindingStopKey
      ? (Application.Current?.Resources.TryGetValue("BindingHighlightColor", out object? val) == true && val is Color c ? c : null)
      : StopBindHoverBehavior.NormalColor;

    if (targetColor != null)
    {
      if (StopBindBorder.IsLoaded && StopBindBorder.Handler != null)
      {
        StopBindBorder.AnimateBackgroundColorTo(targetColor, 140);
      }
      else
      {
        StopBindBorder.AbortAnimation("ColorTo");
        StopBindBorder.BackgroundColor = targetColor;
      }
    }
  }

  private async Task InitializePageAsync()
  {
    try
    {
      await _viewModel.InitializeAsync();
      UpdateStopBindVisualState();
      ScheduleGridColumnsUpdate(SoundBoardContainer.Width);
      if (_viewModel.ShowServerControls && !_viewModel.HasLocalDownloader)
      {
        ImportSound.IsEnabled = false;
        ImportSound.Opacity = 0.45;
      }
    }
    catch (Exception ex)
    {
      ShowToast($"Initialization error: {ex.Message}", isError: true);
    }
  }

  protected override void OnAppearing()
  {
    base.OnAppearing();
    ScheduleGridColumnsUpdate(SoundBoardContainer.Width);
#if WINDOWS
    ShowTrayIcon(null, null);
#endif
  }

  private void OnSoundBoardSizeChanged(object? sender, EventArgs e)
  {
    ScheduleGridColumnsUpdate(SoundBoardContainer.Width);
  }

  private static int CalculateGridColumns(double containerWidth)
  {
#if ANDROID
    double available = containerWidth - 8.0;
    return Math.Clamp((int)Math.Floor(available / 134.0), 3, 8);
#else
    double available = containerWidth - 20.0;
    int minCols = available < 480 ? 1 : 2;
    return Math.Clamp((int)Math.Floor(available / 248.0), minCols, 10);
#endif
  }

  private void ScheduleGridColumnsUpdate(double containerWidth)
  {
#if WINDOWS
    if (!AppClosingHandler.IsWindowVisible)
    {
      return;
    }
#endif

    if (containerWidth <= 0 || double.IsNaN(containerWidth) || double.IsInfinity(containerWidth))
    {
      return;
    }

    int columns = CalculateGridColumns(containerWidth);
    if (columns == _viewModel.GridColumns)
    {
#if WINDOWS
      _gridResizeTimer?.Stop();
#endif
      _hasAppliedInitialGridColumns = true;
      return;
    }

    if (!_hasAppliedInitialGridColumns || DeviceInfo.Platform == DevicePlatform.Android)
    {
      _lastBoardWidth = containerWidth;
      if (_gridColumnsDispatchQueued)
      {
        return;
      }

      _gridColumnsDispatchQueued = true;
      Dispatcher.Dispatch(() =>
      {
        _gridColumnsDispatchQueued = false;
        _hasAppliedInitialGridColumns = true;
        ApplyGridColumns(_lastBoardWidth);
      });
      return;
    }

#if WINDOWS
    _pendingGridColumns = columns;
    if (_gridResizeTimer == null)
    {
      _gridResizeTimer = Dispatcher.CreateTimer();
      _gridResizeTimer.Interval = TimeSpan.FromMilliseconds(90);
      _gridResizeTimer.IsRepeating = false;
      _gridResizeTimer.Tick += (_, _) =>
      {
        if (AppClosingHandler.IsWindowVisible && _viewModel.GridColumns != _pendingGridColumns)
        {
          _viewModel.GridColumns = _pendingGridColumns;
        }
      };
    }

    _gridResizeTimer.Stop();
    _gridResizeTimer.Start();
#endif
  }

  private void ApplyGridColumns(double containerWidth)
  {
#if WINDOWS
    if (!AppClosingHandler.IsWindowVisible)
    {
      return;
    }
#endif

    if (containerWidth <= 0 || double.IsNaN(containerWidth) || double.IsInfinity(containerWidth))
    {
      return;
    }

    int columns = CalculateGridColumns(containerWidth);
    if (_viewModel.GridColumns != columns)
    {
      _viewModel.GridColumns = columns;
    }
  }

#if WINDOWS
  private void OnPageHidden(object? sender, EventArgs? e)
  {
    ShowTrayIcon(sender, e);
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
    if (_trayPopup != null && !PageContainer.Contains(_trayPopup))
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
    if (_trayPopup != null)
    {
      _trayPopup.IsEnabled = false;
    }
#endif
  }

  [RelayCommand]
  public void CloseApp()
  {
    _viewModel.CloseApp();
  }

  private void ShowToast(string message, bool isError = false)
  {
    if (!MainThread.IsMainThread)
    {
      MainThread.BeginInvokeOnMainThread(() => ShowToast(message, isError));
      return;
    }

    _toastCts?.Cancel();
    _toastCts?.Dispose();

    if (Application.Current?.Resources.TryGetValue(isError ? "StopButtonColor" : "StatusOnlineColor", out object? colorObj) == true &&
        colorObj is Color dotColor)
    {
      ToastDot.Color = dotColor;
    }

    ToastLabel.Text = message;
    ToastBanner.AnimateToastToggle(true);

    CancellationTokenSource cts = new();
    _toastCts = cts;
    _ = AutoHideToastAsync(cts.Token);
  }

  private async Task AutoHideToastAsync(CancellationToken token)
  {
    try
    {
      await Task.Delay(3200, token);
      MainThread.BeginInvokeOnMainThread(() =>
      {
        if (!token.IsCancellationRequested)
        {
          ToastBanner.AnimateToastToggle(false);
        }
      });
    }
    catch (OperationCanceledException)
    {
    }
  }

  private void OnUpdateAvailable(object? sender, AppCastItem latestVersion)
  {
    MainThread.BeginInvokeOnMainThread(() => _ = HandleUpdateAvailableAsync(latestVersion));
  }

#if WINDOWS
  private void OnWindowShown(object? sender, EventArgs e)
  {
    Dispatcher.Dispatch(() => ScheduleGridColumnsUpdate(SoundBoardContainer.Width));

    if (_pendingUpdateItem is not AppCastItem pending)
    {
      return;
    }

    _pendingUpdateItem = null;
    _ = ShowPendingUpdateAfterDelayAsync(pending);
  }

  private async Task ShowPendingUpdateAfterDelayAsync(AppCastItem pending)
  {
    await Task.Delay(250);
    await MainThread.InvokeOnMainThreadAsync(async () =>
    {
      if (AppClosingHandler.IsWindowVisible && IsLoaded && Handler != null)
      {
        await HandleUpdateAvailableAsync(pending);
      }
      else
      {
        _pendingUpdateItem ??= pending;
      }
    });
  }
#endif

  private async Task HandleUpdateAvailableAsync(AppCastItem latestVersion)
  {
    try
    {
#if WINDOWS
      if (!IsLoaded || Handler == null || !AppClosingHandler.IsWindowVisible)
      {
        _pendingUpdateItem = latestVersion;
        return;
      }

      if (await _dialogService.ShowConfirmAsync(
            "Update Available",
            $"An update to version {latestVersion.Version} is available. Do you want to download it?"))
      {
        _viewModel.DownloadUpdate(latestVersion);
      }
#else
      if (!IsLoaded || Handler == null)
      {
        return;
      }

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
      ShowToast($"Failed to launch installer: {ex.Message}", isError: true);
    }
  }

  public async Task ReloadAppDataAsync()
  {
    if (!MainThread.IsMainThread)
    {
      await MainThread.InvokeOnMainThreadAsync(ReloadAppDataAsync);
      return;
    }

    await _viewModel.ReloadAppDataAsync();
    UpdateStopBindVisualState();
    SoundButtonPanel.InvalidateMeasure();
    StopContainer.InvalidateMeasure();
  }

  public void ShowSettings(object? sender, TappedEventArgs e)
  {
    if (_isSettingsOpen)
    {
      CloseSettingsDrawer();
      return;
    }

    AppConfig config = _viewModel.SettingsStore.LoadNetSettings();
    SettingsPortInput.Text = config.Port.ToString();
    SettingsIpInput.Text = config.IpAddress;

    _isSettingsOpen = true;
    SettingsDrawer.AnimateDrawerToggle(SettingsScrim, true);
  }

  private void CloseSettingsDrawer()
  {
    if (!_isSettingsOpen)
    {
      return;
    }

    _isSettingsOpen = false;
    SettingsDrawer.AnimateDrawerToggle(SettingsScrim, false);
  }

  private void OnSettingsClose(object? sender, TappedEventArgs e) => CloseSettingsDrawer();

  private async void OnSettingsExportClicked(object? sender, TappedEventArgs e)
  {
    try
    {
      if (!_viewModel.BackupService.HasAppData())
      {
        ShowToast("AppData directory is empty", isError: true);
        return;
      }

      string zipName = $"JabberJay_Config_{DateTime.Now:yyyyMMdd_HHmmss}.zip";
      string? destinationPath = await _viewModel.BackupService.PickSaveLocationAsync(zipName);
      if (string.IsNullOrEmpty(destinationPath)) return;

      SettingsExportLabel.Text = "Exporting...";
      await _viewModel.BackupService.CreateBackupAsync(destinationPath);
      SettingsExportLabel.Text = "Export";

      ShowToast(DeviceInfo.Platform == DevicePlatform.WinUI
        ? "Backup exported successfully"
        : "Backup ready to share");
    }
    catch (Exception ex)
    {
      SettingsExportLabel.Text = "Export";
      ShowToast($"Export failed: {ex.Message}", isError: true);
    }
  }

  private async void OnSettingsImportClicked(object? sender, TappedEventArgs e)
  {
    try
    {
      string? zipFilePath = await _viewModel.BackupService.PickImportFileAsync();
      if (string.IsNullOrEmpty(zipFilePath)) return;

      SettingsImportLabel.Text = "Validating...";
      bool isValid = await Task.Run(() => _viewModel.BackupService.ValidateBackupZip(zipFilePath));
      if (!isValid)
      {
        SettingsImportLabel.Text = "Import";
        ShowToast("Selected backup archive is invalid", isError: true);
        return;
      }

      SettingsImportLabel.Text = "Import";
      bool confirm = await _dialogService.ShowConfirmAsync(
        "Confirm Restore",
        "Restoring a backup will replace your current app data files. Do you want to continue?");
      if (!confirm) return;

      SettingsImportLabel.Text = "Restoring...";
      _viewModel.StopPlayback();
      await _viewModel.BackupService.RestoreBackupAsync(zipFilePath);
      SettingsImportLabel.Text = "Import";

      CloseSettingsDrawer();
      await ReloadAppDataAsync();
      ShowToast("Backup restored successfully");
    }
    catch (Exception ex)
    {
      SettingsImportLabel.Text = "Import";
      ShowToast($"Restore failed: {ex.Message}", isError: true);
    }
  }

  private void OnSettingsSaveClicked(object? sender, TappedEventArgs e)
  {
    if (!int.TryParse(SettingsPortInput.Text, out int port) || port is < 1 or > 65535)
    {
      ShowToast("Please enter a valid port (1-65535)", isError: true);
      return;
    }

    AppConfig latest = _viewModel.SettingsStore.LoadNetSettings();
    latest.Port = port;
    latest.IpAddress = SettingsIpInput.Text?.Trim() ?? string.Empty;
    _viewModel.SettingsStore.SaveNetSettings(latest);

    CloseSettingsDrawer();
    ShowToast($"Settings saved (Port {port})");
  }

  private async void AddSoundButton_Clicked(object? sender, EventArgs e)
  {
    try
    {
      IEnumerable<FileResult>? results = await FilePicker.Default.PickMultipleAsync(new PickOptions
      {
        PickerTitle = "Select sound files",
        FileTypes = AudioFileTypes
      });

      if (results == null)
      {
        return;
      }

      List<string> filePaths = [];
      foreach (FileResult? result in results)
      {
        if (!string.IsNullOrWhiteSpace(result?.FullPath))
        {
          filePaths.Add(result.FullPath);
        }
      }

      if (filePaths.Count > 0)
      {
        IReadOnlyList<SoundItem> added = await _viewModel.AddLocalSoundsAsync(filePaths);
        if (added.Count > 0)
        {
          ShowToast(added.Count == 1 ? $"Added '{added[0].DisplayName}'" : $"Added {added.Count} sounds");
        }
      }
    }
    catch (Exception ex)
    {
      ShowToast($"Error adding sound: {ex.Message}", isError: true);
    }
  }

  private void ImportSoundButton_Clicked(object? sender, EventArgs e)
  {
    bool show = !ImportBar.IsVisible;
    if (show)
    {
      InlineImportUrlEntry.Text = string.Empty;
      ImportBar.AnimateSheetToggle(true);
      InlineImportUrlEntry.Focus();
    }
    else
    {
      ImportBar.AnimateSheetToggle(false);
    }
  }

  private void OnInlineImportCancel(object? sender, TappedEventArgs e)
  {
    ImportBar.AnimateSheetToggle(false);
  }

  private async void OnInlineImportSubmit(object? sender, EventArgs e)
  {
    try
    {
      string url = InlineImportUrlEntry.Text?.Trim() ?? string.Empty;
      if (string.IsNullOrWhiteSpace(url))
      {
        ShowToast("URL cannot be empty", isError: true);
        return;
      }

      if (!Uri.TryCreate(url, UriKind.Absolute, out _))
      {
        ShowToast("URL is not valid", isError: true);
        return;
      }

      ImportBar.AnimateSheetToggle(false);

      if (_viewModel.ShowServerControls && !_viewModel.HasLocalDownloader)
      {
        ShowToast("yt-dlp missing; using remote API", isError: true);
      }

      SoundImportResult result = await _viewModel.ImportSoundFromUrlAsync(url);
      if (result.Success)
      {
        if (!string.IsNullOrEmpty(result.FilePath))
        {
          ShowToast($"Downloaded '{Path.GetFileNameWithoutExtension(result.FilePath)}'");
        }
        return;
      }

      ShowToast(result.ErrorMessage ?? "Failed to import sound", isError: true);
    }
    catch (Exception ex)
    {
      ShowToast($"Failed to import sound: {ex.Message}", isError: true);
    }
  }

  private async void ToggleClient_Clicked(object? sender, EventArgs e)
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
      ShowToast($"Remote connection error: {ex.Message}", isError: true);
    }
  }
}
