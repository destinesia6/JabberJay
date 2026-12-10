using System.ComponentModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.Input;
using JabberJay.Controls;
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
    { DevicePlatform.WinUI, [".mp3", ".wav", ".mpeg", ".m4a", ".aac", ".flac"] },
    { DevicePlatform.Android, ["audio/*"] },
    { DevicePlatform.iOS, ["public.audio"] }
  });

  private readonly MainViewModel _viewModel;
  private readonly IDialogService _dialogService;
  private readonly QrCodeDrawable _qrDrawable = new();

  private CancellationTokenSource? _toastCts;
  private CancellationTokenSource? _discoveryCts;
  private int _firewallGuidePort = 5000;
  private bool _isSettingsOpen;
  private double _lastBoardWidth = -1;
  private bool _gridColumnsDispatchQueued;
  private bool _hasAppliedInitialGridColumns;

#if WINDOWS
  private TaskbarIcon? _trayPopup;
  private AppCastItem? _pendingUpdateItem;
  private int? _pendingFirewallGuidePort;
  private IDispatcherTimer? _gridResizeTimer;
  private int _pendingGridColumns;
  private Microsoft.UI.Xaml.UIElement? _dropTargetElement;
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
    _viewModel.RemoteInfoMessage += (_, msg) => MainThread.BeginInvokeOnMainThread(() => ShowToast(msg));
    _viewModel.ServerFirewallGuideRequested += OnServerFirewallGuideRequested;

    QrCodeView.Drawable = _qrDrawable;
    RemotePairingHelper.PairingUriReceived += OnPairingUriReceived;

    AudioTrimmer.TrimConfirmed += OnAudioTrimmerConfirmed;
    AudioTrimmer.TrimCancelled += OnAudioTrimmerCancelled;

#if WINDOWS
    AddTrayIcon();
    AppClosingHandler.PageHide += OnPageHidden;
    AppClosingHandler.WindowShown += OnWindowShown;
    PageContainer.HandlerChanged += OnPageContainerHandlerChanged;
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
#if ANDROID
      UpdateAndroidBottomVolumeVisibility(SoundBoardContainer.Width);
#endif
      if (_viewModel.ShowServerControls && !_viewModel.HasLocalDownloader)
      {
        ImportSound.IsEnabled = false;
        ImportSound.Opacity = 0.45;
      }

      if (_viewModel.ShowRemoteClient && RemotePairingHelper.ConsumePendingPairingUri() is string pendingUri)
      {
        await HandlePairingUriAsync(pendingUri);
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
    if (_pendingFirewallGuidePort is int pendingFirewallPort &&
        IsLoaded &&
        Handler != null &&
        AppClosingHandler.IsWindowVisible)
    {
      _pendingFirewallGuidePort = null;
      TryShowFirewallGuide(pendingFirewallPort);
    }
#elif ANDROID
    UpdateAndroidBottomVolumeVisibility(SoundBoardContainer.Width);
    if (RemotePairingHelper.ConsumePendingPairingUri() is string pendingUri)
    {
      _ = HandlePairingUriAsync(pendingUri);
    }
#endif
  }

  private void OnSoundBoardSizeChanged(object? sender, EventArgs e)
  {
    ScheduleGridColumnsUpdate(SoundBoardContainer.Width);
    UpdateToastMaxWidth(SoundBoardContainer.Width);
#if ANDROID
    UpdateAndroidBottomVolumeVisibility(SoundBoardContainer.Width);
#endif
  }

#if ANDROID
  private void UpdateAndroidBottomVolumeVisibility(double containerWidth)
  {
    if (containerWidth <= 0 || double.IsNaN(containerWidth) || double.IsInfinity(containerWidth))
    {
      return;
    }

    bool shouldShow = containerWidth >= 580.0;
    if (AndroidMasterVolumeContainer.IsVisible != shouldShow)
    {
      AndroidMasterVolumeContainer.IsVisible = shouldShow;
    }
  }
#endif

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

  private void UpdateToastMaxWidth(double availableWidth)
  {
    if (availableWidth <= 0 || double.IsNaN(availableWidth) || double.IsInfinity(availableWidth))
    {
      return;
    }

    double horizontalMargin = DeviceInfo.Platform == DevicePlatform.Android ? 24.0 : 32.0;
    double maxBannerWidth = Math.Clamp(availableWidth - horizontalMargin, 180.0, 560.0);
    double maxLabelWidth = Math.Max(120.0, maxBannerWidth - 48.0);

    if (Math.Abs(ToastBanner.MaximumWidthRequest - maxBannerWidth) > 1.0)
    {
      ToastBanner.MaximumWidthRequest = maxBannerWidth;
    }

    if (Math.Abs(ToastLabel.MaximumWidthRequest - maxLabelWidth) > 1.0)
    {
      ToastLabel.MaximumWidthRequest = maxLabelWidth;
    }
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

    UpdateToastMaxWidth(SoundBoardContainer.Width > 0 ? SoundBoardContainer.Width : Width);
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

    if (_pendingFirewallGuidePort is int pendingFirewallPort)
    {
      _pendingFirewallGuidePort = null;
      Dispatcher.Dispatch(() => TryShowFirewallGuide(pendingFirewallPort));
    }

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
    UpdateThemeSelectorVisuals();

    _isSettingsOpen = true;
    SettingsDrawer.AnimateDrawerToggle(SettingsScrim, true);
  }

  private void OnThemeOptionTapped(object? sender, TappedEventArgs e)
  {
    if (e.Parameter is string theme)
    {
      _viewModel.SetTheme(theme);
      UpdateThemeSelectorVisuals();
    }
  }

  private void UpdateThemeSelectorVisuals()
  {
    bool isLight = Application.Current?.RequestedTheme == AppTheme.Light;
    Color accentColor = GetThemeColor("AccentButtonColor", Colors.MediumSlateBlue);
    Color idleBg = GetThemeColor(isLight ? "SurfaceControlLight" : "SurfaceControlDark", Colors.Transparent);
    Color idleText = GetThemeColor(isLight ? "TextPrimaryLight" : "TextPrimaryDark", Colors.White);

    ApplyThemeChipVisual(ThemeSystemBorder, ThemeSystemLabel, _viewModel.IsSystemTheme, accentColor, idleBg, idleText);
    ApplyThemeChipVisual(ThemeDarkBorder, ThemeDarkLabel, _viewModel.IsDarkTheme, accentColor, idleBg, idleText);
    ApplyThemeChipVisual(ThemeLightBorder, ThemeLightLabel, _viewModel.IsLightTheme, accentColor, idleBg, idleText);
  }

  private static void ApplyThemeChipVisual(
    Border border,
    Label label,
    bool isSelected,
    Color accentColor,
    Color idleBg,
    Color idleText)
  {
    border.BackgroundColor = isSelected ? accentColor : idleBg;
    label.TextColor = isSelected ? Colors.White : idleText;
  }

  private static Color GetThemeColor(string key, Color fallback) =>
    Application.Current?.Resources.TryGetValue(key, out object? val) == true && val is Color c ? c : fallback;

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

  private void OnRefreshOutputDevicesClicked(object? sender, TappedEventArgs e)
  {
    _viewModel.RefreshOutputDevices();
    ShowToast("Output devices refreshed");
  }

  private void OnMasterVolumeDragCompleted(object? sender, EventArgs e)
  {
    _viewModel.SavePlaybackSettings();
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

      await ProcessPickedOrDroppedFilesAsync(filePaths);
    }
    catch (Exception ex)
    {
      ShowToast($"Error adding sound: {ex.Message}", isError: true);
    }
  }

  private async Task ProcessPickedOrDroppedFilesAsync(IReadOnlyList<string> rawPaths)
  {
    if (rawPaths.Count == 0)
    {
      return;
    }

    List<string> validPaths = [];
    bool skippedUnsupported = false;
    foreach (string path in rawPaths)
    {
      if (SoundLibraryService.IsSupportedAudioFile(path))
      {
        validPaths.Add(path);
      }
      else
      {
        skippedUnsupported = true;
      }
    }

    if (validPaths.Count == 0)
    {
      ShowToast("Unsupported format. Use MP3, WAV, M4A, AAC, or FLAC.", isError: true);
      return;
    }

    if (skippedUnsupported)
    {
      ShowToast("Skipped unsupported files (use MP3, WAV, M4A, AAC, FLAC)", isError: true);
    }

    if (validPaths.Count == 1)
    {
      await OpenAudioTrimmerAsync(validPaths[0], deleteSourceWhenDone: false);
      return;
    }

    IReadOnlyList<SoundItem> added = await _viewModel.AddLocalSoundsAsync(validPaths);
    if (added.Count > 0)
    {
      ShowToast(added.Count == 1 ? $"Added '{added[0].DisplayName}'" : $"Added {added.Count} sounds");
    }
  }

  private void OnAudioTrimmerOverlaySizeChanged(object? sender, EventArgs e)
  {
    UpdateAudioTrimmerWidth(AudioTrimmerOverlay.Width);
  }

  private void UpdateAudioTrimmerWidth(double availableWidth)
  {
    if (availableWidth <= 0 || double.IsNaN(availableWidth) || double.IsInfinity(availableWidth))
    {
      return;
    }

    double margin = DeviceInfo.Platform == DevicePlatform.Android ? 24.0 : 56.0;
    double targetWidth = Math.Clamp(availableWidth - margin, 260.0, 640.0);
    if (Math.Abs(AudioTrimmer.WidthRequest - targetWidth) > 1.0)
    {
      AudioTrimmer.WidthRequest = targetWidth;
    }
  }

  private async Task OpenAudioTrimmerAsync(string filePath, bool deleteSourceWhenDone)
  {
    if (ImportBar.IsVisible)
    {
      ImportBar.AnimateSheetToggle(false);
    }

    UpdateAudioTrimmerWidth(AudioTrimmerOverlay.Width > 0 ? AudioTrimmerOverlay.Width : Width);
    AudioTrimmerOverlay.IsVisible = true;
    await AudioTrimmer.LoadAsync(_viewModel.TrimService, filePath, deleteSourceWhenDone);
  }

  private void OnAudioTrimmerCancelled(object? sender, (string SourcePath, bool DeleteSourceWhenDone) e)
  {
    AudioTrimmerOverlay.IsVisible = false;
    if (e.DeleteSourceWhenDone)
    {
      TryDeleteStagingFile(e.SourcePath);
    }
  }

  private async void OnAudioTrimmerConfirmed(object? sender, (string SourcePath, string PreferredName, AudioTrimRange? Trim, bool DeleteSourceWhenDone) e)
  {
    AudioTrimmerOverlay.IsVisible = false;
    try
    {
      if (e.Trim?.HasTrim == true)
      {
        ShowToast("Trimming audio...");
      }

      SoundItem? added = await _viewModel.AddLocalSoundWithTrimAsync(e.SourcePath, e.Trim, e.PreferredName);
      if (added != null)
      {
        ShowToast($"Added '{added.DisplayName}'");
      }
    }
    catch (Exception ex)
    {
      ShowToast($"Failed to add sound: {ex.Message}", isError: true);
    }
    finally
    {
      if (e.DeleteSourceWhenDone)
      {
        TryDeleteStagingFile(e.SourcePath);
      }
    }
  }

  private static void TryDeleteStagingFile(string? path)
  {
    if (string.IsNullOrEmpty(path))
    {
      return;
    }

    try
    {
      if (File.Exists(path))
      {
        File.Delete(path);
      }
    }
    catch
    {
    }
  }

  private async void ImportSoundButton_Clicked(object? sender, EventArgs e)
  {
    bool show = !ImportBar.IsVisible;
    if (show)
    {
      InlineImportUrlEntry.Text = string.Empty;
      ImportBar.AnimateSheetToggle(true);
      InlineImportUrlEntry.Focus();

      try
      {
        if (Clipboard.Default.HasText)
        {
          string? clip = (await Clipboard.Default.GetTextAsync())?.Trim();
          if (IsHttpLink(clip) && ImportBar.IsVisible && string.IsNullOrEmpty(InlineImportUrlEntry.Text))
          {
            InlineImportUrlEntry.Text = clip;
            InlineImportUrlEntry.CursorPosition = clip!.Length;
          }
        }
      }
      catch
      {
      }
    }
    else
    {
      ImportBar.AnimateSheetToggle(false);
    }
  }

  private static bool IsHttpLink(string? value)
  {
    if (string.IsNullOrWhiteSpace(value) || value.Any(char.IsWhiteSpace))
    {
      return false;
    }

    return Uri.TryCreate(value, UriKind.Absolute, out Uri? uri)
      && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
      && !string.IsNullOrWhiteSpace(uri.Host)
      && (uri.Host.Contains('.') || uri.IsLoopback);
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

      SoundImportResult result = await _viewModel.ImportUrlToStagingAsync(url);
      if (result.Success && !string.IsNullOrEmpty(result.FilePath))
      {
        await OpenAudioTrimmerAsync(result.FilePath, deleteSourceWhenDone: true);
        return;
      }

      ShowToast(result.ErrorMessage ?? "Failed to import sound", isError: true);
    }
    catch (Exception ex)
    {
      ShowToast($"Failed to import sound: {ex.Message}", isError: true);
    }
  }

#if WINDOWS
  private void OnPageContainerHandlerChanged(object? sender, EventArgs e)
  {
    if (_dropTargetElement != null)
    {
      _dropTargetElement.DragOver -= OnNativeDragOver;
      _dropTargetElement.DragLeave -= OnNativeDragLeave;
      _dropTargetElement.Drop -= OnNativeDrop;
      _dropTargetElement = null;
    }

    if (PageContainer.Handler?.PlatformView is Microsoft.UI.Xaml.UIElement uiElement)
    {
      uiElement.AllowDrop = true;
      uiElement.DragOver += OnNativeDragOver;
      uiElement.DragLeave += OnNativeDragLeave;
      uiElement.Drop += OnNativeDrop;
      _dropTargetElement = uiElement;
    }
  }

  private void OnNativeDragOver(object sender, Microsoft.UI.Xaml.DragEventArgs e)
  {
    if (e.DataView.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems))
    {
      e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Copy;
      DropOverlay.IsVisible = true;
    }
    else
    {
      e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.None;
    }
  }

  private void OnNativeDragLeave(object sender, Microsoft.UI.Xaml.DragEventArgs e)
  {
    DropOverlay.IsVisible = false;
  }

  private async void OnNativeDrop(object sender, Microsoft.UI.Xaml.DragEventArgs e)
  {
    DropOverlay.IsVisible = false;

    try
    {
      if (!e.DataView.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems))
      {
        return;
      }

      IReadOnlyList<Windows.Storage.IStorageItem> items = await e.DataView.GetStorageItemsAsync();
      List<string> paths = [];
      foreach (Windows.Storage.IStorageItem item in items)
      {
        if (item is Windows.Storage.StorageFile file && !string.IsNullOrWhiteSpace(file.Path))
        {
          paths.Add(file.Path);
        }
      }

      await ProcessPickedOrDroppedFilesAsync(paths);
    }
    catch (Exception ex)
    {
      ShowToast($"Drop failed: {ex.Message}", isError: true);
    }
  }
#endif

  private async void ToggleClient_Clicked(object? sender, EventArgs e)
  {
    try
    {
      if (_viewModel.ClientToggle)
      {
        CancelDiscovery();
        _viewModel.SetClientConnectingState(false);
        _viewModel.DisconnectRemote();
        return;
      }

      OpenRemoteConnectOverlay();
      await RunRemoteDiscoveryAsync();
    }
    catch (Exception ex)
    {
      ShowToast($"Remote connection error: {ex.Message}", isError: true);
    }
  }

  private void OnShowQrPairingClicked(object? sender, TappedEventArgs e)
  {
    (string hostName, string ip, int port, string uri) = _viewModel.GetServerPairingInfo();
    if (string.IsNullOrWhiteSpace(ip) || ip is "Not Found" or "Error")
    {
      ShowToast("No active LAN or Wi-Fi IPv4 address found", isError: true);
      return;
    }

    _qrDrawable.Matrix = QrCodeEncoder.Encode(uri);
    QrCodeView.Invalidate();
    QrEndpointLabel.Text = $"{hostName}  •  {ip}:{port}";
    QrPairingOverlay.IsVisible = true;
  }

  private void OnCloseQrPairingClicked(object? sender, TappedEventArgs e)
  {
    QrPairingOverlay.IsVisible = false;
  }

  private void OnRemoteConnectOverlaySizeChanged(object? sender, EventArgs e)
  {
    UpdateRemoteConnectCardWidth(RemoteConnectOverlay.Width);
  }

  private void UpdateRemoteConnectCardWidth(double availableWidth)
  {
    if (availableWidth <= 0 || double.IsNaN(availableWidth) || double.IsInfinity(availableWidth))
    {
      return;
    }

    double targetWidth = Math.Clamp(availableWidth - 32.0, 260.0, 400.0);
    if (Math.Abs(RemoteConnectCard.WidthRequest - targetWidth) > 1.0)
    {
      RemoteConnectCard.WidthRequest = targetWidth;
    }
  }

  private void OpenRemoteConnectOverlay()
  {
    UpdateRemoteConnectCardWidth(RemoteConnectOverlay.Width > 0 ? RemoteConnectOverlay.Width : Width);
    RemoteManualAddressEntry.Text = _viewModel.GetConfiguredRemoteIp();
    DiscoveredServersList.Children.Clear();
    DiscoveredServersList.IsVisible = false;
    RemoteConnectOverlay.IsVisible = true;
  }

  private void OnCloseRemoteConnectClicked(object? sender, TappedEventArgs e)
  {
    CancelDiscovery();
    RemoteConnectOverlay.IsVisible = false;
  }

  private async void OnScanAgainClicked(object? sender, TappedEventArgs e)
  {
    await RunRemoteDiscoveryAsync();
  }

  private async void OnManualRemoteConnectClicked(object? sender, EventArgs e)
  {
    string rawInput = RemoteManualAddressEntry.Text?.Trim() ?? string.Empty;
    int defaultPort = _viewModel.SettingsStore.LoadNetSettings().Port;
    if (!RemotePairingHelper.TryParsePairingInput(rawInput, defaultPort, out string ip, out int port))
    {
      ShowToast("Enter a valid PC IP:Port (e.g. 192.168.1.50:5000)", isError: true);
      return;
    }

    await ConnectToRemoteServerAsync(ip, port);
  }

  private void OnPairingUriReceived(object? sender, string uri)
  {
    MainThread.BeginInvokeOnMainThread(() => _ = HandlePairingUriAsync(uri));
  }

  private async Task HandlePairingUriAsync(string uri)
  {
    if (!_viewModel.ShowRemoteClient)
    {
      return;
    }

    int defaultPort = _viewModel.SettingsStore.LoadNetSettings().Port;
    if (!RemotePairingHelper.TryParsePairingInput(uri, defaultPort, out string ip, out int port))
    {
      ShowToast("Invalid pairing QR code", isError: true);
      return;
    }

    OpenRemoteConnectOverlay();
    RemoteManualAddressEntry.Text = $"{ip}:{port}";
    await ConnectToRemoteServerAsync(ip, port);
  }

  private void CancelDiscovery()
  {
    _discoveryCts?.Cancel();
    _discoveryCts?.Dispose();
    _discoveryCts = null;
  }

  private async Task RunRemoteDiscoveryAsync()
  {
    CancelDiscovery();
    CancellationTokenSource cts = new();
    _discoveryCts = cts;

    DiscoveredServersList.Children.Clear();
    DiscoveredServersList.IsVisible = false;
    DiscoverySpinner.IsVisible = true;
    DiscoverySpinner.IsRunning = true;
    DiscoveryStatusLabel.Text = "Scanning Wi-Fi for JabberJay...";
    ScanAgainButton.IsEnabled = false;
    ScanAgainButton.Opacity = 0.55;

    try
    {
      IReadOnlyList<DiscoveredServer> servers = await _viewModel.DiscoverRemoteServersAsync(cts.Token);
      if (cts.IsCancellationRequested || !RemoteConnectOverlay.IsVisible)
      {
        return;
      }

      if (servers.Count == 1)
      {
        DiscoveredServer only = servers[0];
        DiscoveryStatusLabel.Text = $"Found {only.HostName} — connecting...";
        await ConnectToRemoteServerAsync(only.IpAddress, only.Port, only.HostName);
        return;
      }

      DiscoverySpinner.IsRunning = false;
      DiscoverySpinner.IsVisible = false;

      if (servers.Count > 1)
      {
        DiscoveryStatusLabel.Text = $"Found {servers.Count} PCs on your Wi-Fi:";
        foreach (DiscoveredServer server in servers)
        {
          DiscoveredServersList.Children.Add(BuildDiscoveredServerRow(server));
        }

        DiscoveredServersList.IsVisible = true;
      }
      else
      {
        DiscoveryStatusLabel.Text = "No PC found automatically. Check Wi-Fi, enter IP, or scan the PC's QR code.";
      }
    }
    catch (OperationCanceledException)
    {
    }
    catch (Exception ex)
    {
      DiscoverySpinner.IsRunning = false;
      DiscoverySpinner.IsVisible = false;
      DiscoveryStatusLabel.Text = $"Scan failed: {ex.Message}";
    }
    finally
    {
      ScanAgainButton.IsEnabled = true;
      ScanAgainButton.Opacity = 1.0;
    }
  }

  private Border BuildDiscoveredServerRow(DiscoveredServer server)
  {
    Border rowBorder = new()
    {
      StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 9 },
      StrokeThickness = 1,
      Padding = new Thickness(12, 9)
    };
    rowBorder.SetAppTheme(
      Border.StrokeProperty,
      Application.Current?.Resources["BorderSubtleBrushLight"] as Brush,
      Application.Current?.Resources["BorderSubtleBrushDark"] as Brush);
    rowBorder.Behaviors.Add(new PointerHoverBehavior
    {
      NormalColorLight = GetThemeColor("SurfaceControlLight", Colors.LightGray),
      NormalColorDark = GetThemeColor("SurfaceControlDark", Colors.DarkSlateGray),
      HoverColorLight = GetThemeColor("SurfaceControlHoverLight", Colors.Gray),
      HoverColorDark = GetThemeColor("SurfaceControlHoverDark", Colors.SlateGray),
      PressColorLight = GetThemeColor("SurfaceControlPressLight", Colors.DimGray),
      PressColorDark = GetThemeColor("SurfaceControlPressDark", Colors.DimGray)
    });

    TapGestureRecognizer tap = new();
    tap.Tapped += (_, _) => _ = ConnectToRemoteServerAsync(server.IpAddress, server.Port, server.HostName);
    rowBorder.GestureRecognizers.Add(tap);

    VerticalStackLayout textStack = new() { Spacing = 1, InputTransparent = true };
    Label hostLabel = new()
    {
      Text = server.HostName,
      FontFamily = "OpenSansSemibold",
      FontSize = 13.5,
      InputTransparent = true
    };
    hostLabel.SetAppThemeColor(
      Label.TextColorProperty,
      GetThemeColor("TextPrimaryLight", Colors.Black),
      GetThemeColor("TextPrimaryDark", Colors.White));

    Label addrLabel = new()
    {
      Text = $"{server.IpAddress}:{server.Port}",
      FontSize = 11.5,
      InputTransparent = true
    };
    addrLabel.SetAppThemeColor(
      Label.TextColorProperty,
      GetThemeColor("TextSecondaryLight", Colors.Gray),
      GetThemeColor("TextSecondaryDark", Colors.LightGray));

    textStack.Children.Add(hostLabel);
    textStack.Children.Add(addrLabel);

    Label connectTag = new()
    {
      Text = "Connect",
      FontFamily = "OpenSansSemibold",
      FontSize = 12,
      TextColor = GetThemeColor("AccentButtonColor", Colors.MediumSlateBlue),
      VerticalOptions = LayoutOptions.Center,
      InputTransparent = true
    };

    Grid rowGrid = new()
    {
      ColumnDefinitions = new ColumnDefinitionCollection(
        new ColumnDefinition(GridLength.Star),
        new ColumnDefinition(GridLength.Auto)),
      ColumnSpacing = 8,
      InputTransparent = true
    };
    rowGrid.Add(textStack, 0, 0);
    rowGrid.Add(connectTag, 1, 0);
    rowBorder.Content = rowGrid;
    return rowBorder;
  }

  private async Task ConnectToRemoteServerAsync(string ip, int port, string? displayName = null)
  {
    CancelDiscovery();

    DiscoverySpinner.IsVisible = true;
    DiscoverySpinner.IsRunning = true;
    DiscoveryStatusLabel.Text = $"Connecting to {displayName ?? ip}...";
    ManualConnectButton.IsEnabled = false;
    ManualConnectButton.Opacity = 0.6;
    ScanAgainButton.IsEnabled = false;
    ScanAgainButton.Opacity = 0.55;

    try
    {
      _viewModel.SaveRemoteEndpoint(ip, port);
      _viewModel.SetClientConnectingState(true);
      bool connected = await _viewModel.ConnectRemoteAsync(ip, port);
      if (connected)
      {
        RemoteConnectOverlay.IsVisible = false;
        ShowToast($"Connected to {displayName ?? ip}");
      }
      else
      {
        DiscoveryStatusLabel.Text = $"Could not connect to {ip}:{port}. Make sure Server is ON and Windows Firewall allows JabberJay.";
      }
    }
    catch (Exception ex)
    {
      DiscoveryStatusLabel.Text = $"Connection error: {ex.Message}";
    }
    finally
    {
      DiscoverySpinner.IsRunning = false;
      DiscoverySpinner.IsVisible = false;
      ManualConnectButton.IsEnabled = true;
      ManualConnectButton.Opacity = 1.0;
      ScanAgainButton.IsEnabled = true;
      ScanAgainButton.Opacity = 1.0;
    }
  }

  private static string BuildFirewallCommands(int port)
  {
    int safePort = port > 0 ? port : 5000;
    return
      $"netsh advfirewall firewall add rule name=\"JabberJay Remote Sync (TCP {safePort})\" dir=in action=allow protocol=TCP localport={safePort} profile=any\n" +
      "netsh advfirewall firewall add rule name=\"JabberJay Discovery (UDP 45678)\" dir=in action=allow protocol=UDP localport=45678 profile=any";
  }

  private void OnServerFirewallGuideRequested(object? sender, int port)
  {
    MainThread.BeginInvokeOnMainThread(() => TryShowFirewallGuide(port));
  }

  private void TryShowFirewallGuide(int port)
  {
    if (FirewallGuideOverlay.IsVisible || _viewModel.IsFirewallGuideHidden() || !_viewModel.ServerStart)
    {
      return;
    }

#if WINDOWS
    if (!IsLoaded || Handler == null || !AppClosingHandler.IsWindowVisible)
    {
      _pendingFirewallGuidePort = port > 0 ? port : 5000;
      return;
    }

    _pendingFirewallGuidePort = null;
#endif

    _firewallGuidePort = port > 0 ? port : 5000;
    FirewallCommandsLabel.Text = BuildFirewallCommands(_firewallGuidePort);
    FirewallDontShowAgainCheckBox.IsChecked = false;
    FirewallGuideOverlay.IsVisible = true;
  }

  private void OnFirewallDontShowAgainLabelTapped(object? sender, TappedEventArgs e)
  {
    FirewallDontShowAgainCheckBox.IsChecked = !FirewallDontShowAgainCheckBox.IsChecked;
  }

  private void OnCloseFirewallGuideClicked(object? sender, TappedEventArgs e)
  {
#if WINDOWS
    _pendingFirewallGuidePort = null;
#endif
    _viewModel.SetHideFirewallGuide(FirewallDontShowAgainCheckBox.IsChecked);
    FirewallGuideOverlay.IsVisible = false;
  }

  private async void OnCopyFirewallCommandsClicked(object? sender, TappedEventArgs e)
  {
    try
    {
      string commands = BuildFirewallCommands(_firewallGuidePort).Replace("\n", Environment.NewLine);
      await Clipboard.Default.SetTextAsync(commands);
      ShowToast("Firewall commands copied");
    }
    catch (Exception ex)
    {
      ShowToast($"Copy failed: {ex.Message}", isError: true);
    }
  }

  private async void OnRunFirewallRulesAdminClicked(object? sender, TappedEventArgs e)
  {
#if WINDOWS
    try
    {
      int safePort = _firewallGuidePort > 0 ? _firewallGuidePort : 5000;
      string tcpRuleName = $"JabberJay Remote Sync (TCP {safePort})";
      string udpRuleName = "JabberJay Discovery (UDP 45678)";
      string args =
        $"/c netsh advfirewall firewall delete rule name=\"{tcpRuleName}\" >nul 2>&1 & " +
        $"netsh advfirewall firewall delete rule name=\"{udpRuleName}\" >nul 2>&1 & " +
        $"netsh advfirewall firewall add rule name=\"{tcpRuleName}\" dir=in action=allow protocol=TCP localport={safePort} profile=any && " +
        $"netsh advfirewall firewall add rule name=\"{udpRuleName}\" dir=in action=allow protocol=UDP localport=45678 profile=any";

      using Process? proc = Process.Start(new ProcessStartInfo("cmd.exe", args)
      {
        UseShellExecute = true,
        Verb = "runas",
        WindowStyle = ProcessWindowStyle.Hidden
      });

      if (proc == null)
      {
        ShowToast("Could not start elevation prompt", isError: true);
        return;
      }

      await proc.WaitForExitAsync();
      if (proc.ExitCode == 0)
      {
        ShowToast("Firewall rules added");
      }
      else
      {
        ShowToast("Failed to add firewall rules", isError: true);
      }
    }
    catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
    {
      ShowToast("Admin prompt canceled");
    }
    catch (Exception ex)
    {
      ShowToast($"Failed to add rules: {ex.Message}", isError: true);
    }
#else
    await Task.CompletedTask;
#endif
  }
}
