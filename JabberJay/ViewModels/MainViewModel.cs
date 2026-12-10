using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JabberJay.Helpers;
using JabberJay.Models;
using JabberJay.Services;
using NetSparkleUpdater;
using NetSparkleUpdater.Events;

namespace JabberJay.ViewModels;

public partial class MainViewModel : ObservableObject
{
  private readonly ISettingsStore _settingsStore;
  private readonly ISoundLibraryService _libraryService;
  private readonly IAudioPlaybackService _audioPlayback;
  private readonly IAudioTrimService _trimService;
  private readonly ISoundImportService _soundImportService;
  private readonly IBackupService _backupService;
  private readonly IRemoteControlService _remoteControl;
  private readonly IHotkeyService _hotkeyService;
  private readonly IAutoStartService _autoStartService;
  private readonly IDialogService _dialogService;
  private readonly Updater _updater;

  private bool _suppressSideEffects;
  private int _port = 5000;
  private string _ipConfig = string.Empty;
  private string _pendingBindKey = string.Empty;
  private TaskCompletionSource? _stopPressed;
  private CancellationTokenSource? _savePlaybackSettingsCts;

  private volatile Dictionary<string, List<SoundItem>> _hotkeyMap = new(StringComparer.OrdinalIgnoreCase);
  private volatile Dictionary<string, SoundItem> _soundsByPath = new(StringComparer.OrdinalIgnoreCase);
  private volatile string? _activeStopBinding;
  private readonly List<SoundItem> _allSounds = [];
  private readonly Dictionary<string, (TimeSpan Duration, long StartTicks)> _activeRemotePlaybacks = new(StringComparer.OrdinalIgnoreCase);
  private volatile List<RemoteSoundDto> _shareableSoundsSnapshot = [];
  private bool _suppressSearchFilter;

  public BatchObservableCollection<AudioOutputDevice> OutputDevices { get; } = [];
  public BatchObservableCollection<SoundItem> Sounds { get; } = [];

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(HasSearchQuery))]
  private string _searchQuery = string.Empty;

  [ObservableProperty]
  private int _gridColumns = DeviceInfo.Platform == DevicePlatform.Android ? 3 : 4;

  public bool HasSearchQuery => !string.IsNullOrWhiteSpace(SearchQuery);

  [ObservableProperty]
  private bool _isSoundsEmpty;

  [ObservableProperty]
  private string _emptyStateTitle = "No sounds yet";

  [ObservableProperty]
  private string _emptyStateSubtitle = "Tap Add Sound or Import to build your soundboard.";

  [ObservableProperty]
  private AudioOutputDevice? _selectedOutputDevice;

  [ObservableProperty]
  private bool _autoStart;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(MasterVolumeText))]
  private double _masterVolume = 100;

  public int MasterVolumeInt => Math.Clamp((int)Math.Round(MasterVolume), 0, 100);

  public string MasterVolumeText => SoundItem.GetVolumeLabel(MasterVolumeInt);

  [ObservableProperty]
  private bool _cutPreviousOnPlay;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(IsSystemTheme))]
  [NotifyPropertyChangedFor(nameof(IsDarkTheme))]
  [NotifyPropertyChangedFor(nameof(IsLightTheme))]
  private string _selectedTheme = "System";

  public bool IsSystemTheme => string.Equals(SelectedTheme, "System", StringComparison.Ordinal);
  public bool IsDarkTheme => string.Equals(SelectedTheme, "Dark", StringComparison.Ordinal);
  public bool IsLightTheme => string.Equals(SelectedTheme, "Light", StringComparison.Ordinal);

  [ObservableProperty]
  private bool _serverStart;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(HasServerIp))]
  private string _serverIpText = string.Empty;

  public bool HasServerIp => !string.IsNullOrEmpty(ServerIpText);

  [ObservableProperty]
  private bool _clientToggle;

  [ObservableProperty]
  private string _remoteButtonText = "Start Remote";

  [ObservableProperty]
  private bool _isDownloading;

  [ObservableProperty]
  private string _downloadStatus = "Starting download...";

  [ObservableProperty]
  private double _downloadProgress;

  public string VersionText { get; }

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(StopBindLabelText))]
  [NotifyPropertyChangedFor(nameof(HasStopBinding))]
  private string? _stopBinding;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(StopBindLabelText))]
  [NotifyPropertyChangedFor(nameof(HasStopBinding))]
  private bool _isBindingStopKey;

  public string StopBindLabelText =>
    IsBindingStopKey
      ? "Press Key..."
      : (!string.IsNullOrEmpty(StopBinding) ? HotkeyHelper.FormatDisplay(StopBinding) : "Bind Key");

  public bool HasStopBinding => ShowKeyBindings && !string.IsNullOrEmpty(StopBinding) && !IsBindingStopKey;

  public bool ShowOutputPicker => _remoteControl.IsServerSupported;
  public bool ShowAutoStart => _autoStartService.IsSupported;
  public bool ShowServerControls => _remoteControl.IsServerSupported;
  public bool ShowRemoteClient => _remoteControl.IsClientSupported;
  public bool ShowKeyBindings => _hotkeyService.IsSupported;
  public bool IsRemoteConnected => _remoteControl.IsClientSupported && ClientToggle;
  public bool HasLocalDownloader => _soundImportService.HasLocalDownloader;

  public ISettingsStore SettingsStore => _settingsStore;
  public IBackupService BackupService => _backupService;
  public IAudioTrimService TrimService => _trimService;

  public event EventHandler<SoundItem>? RenameRequested;
  public event EventHandler<SoundItem>? VolumeRequested;
  public event EventHandler<SoundItem>? RemoveRequested;
  public event EventHandler<AppCastItem>? UpdateAvailable;
  public event EventHandler? UpdateDownloadStarted;
  public event EventHandler<double>? UpdateDownloadProgress;
  public event EventHandler<DownloadFinishedEventArgs>? UpdateDownloadFinished;
  public event EventHandler? UpdateDownloadFailed;
  public event EventHandler<(string Title, string Message)>? ErrorOccurred;
  public event EventHandler<string>? RemoteInfoMessage;
  public event EventHandler<int>? ServerFirewallGuideRequested;

  public MainViewModel(
    ISettingsStore settingsStore,
    ISoundLibraryService libraryService,
    IAudioPlaybackService audioPlayback,
    IAudioTrimService trimService,
    ISoundImportService soundImportService,
    IBackupService backupService,
    IRemoteControlService remoteControl,
    IHotkeyService hotkeyService,
    IAutoStartService autoStartService,
    IDialogService dialogService,
    Updater updater)
  {
    _settingsStore = settingsStore;
    _libraryService = libraryService;
    _audioPlayback = audioPlayback;
    _trimService = trimService;
    _soundImportService = soundImportService;
    _backupService = backupService;
    _remoteControl = remoteControl;
    _hotkeyService = hotkeyService;
    _autoStartService = autoStartService;
    _dialogService = dialogService;
    _updater = updater;

    VersionText = Assembly.GetExecutingAssembly()
      .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "Unknown";

    _updater.UpdateDetected += (_, args) => UpdateAvailable?.Invoke(this, args.LatestVersion);
    _updater.DownloadStarted += (_, _) => UpdateDownloadStarted?.Invoke(this, EventArgs.Empty);
    _updater.DownloadMadeProgress += (_, args) => UpdateDownloadProgress?.Invoke(this, args.ProgressPercentage);
    _updater.DownloadFinished += (_, args) => UpdateDownloadFinished?.Invoke(this, args);
    _updater.UpdateFailed += (_, _) => UpdateDownloadFailed?.Invoke(this, EventArgs.Empty);

    _hotkeyService.GlobalKeyPressed += OnGlobalKeyPressed;
    _hotkeyService.CapturedKeyPressed += OnCapturedKeyPressed;

    _remoteControl.RemoteLibraryUpdated += OnRemoteLibraryUpdated;
    _remoteControl.RemotePlaybackStarted += OnRemotePlaybackStarted;
    _remoteControl.RemotePlaybackEnded += OnRemotePlaybackEnded;
    _remoteControl.RemotePlaybackStoppedAll += OnRemotePlaybackStoppedAll;
    _remoteControl.RemoteDisconnected += OnRemoteDisconnected;
  }

  public void Initialize() => _ = InitializeAsync();

  public async Task InitializeAsync()
  {
    bool isServer = _remoteControl.IsServerSupported;
    bool isAutoStartSupported = _autoStartService.IsSupported;

    StartupLoadResult data = await Task.Run(() =>
    {
      bool autoStart = isAutoStartSupported && _autoStartService.GetAutoStart();
      AppConfig netConfig = _settingsStore.LoadNetSettings();
      string ipConfig = isServer ? _remoteControl.GetLocalIpAddress() : netConfig.IpAddress;

      IReadOnlyList<AudioOutputDevice> devices = isServer ? _audioPlayback.GetOutputDevices() : [];
      AudioOutputDevice? selectedDevice = null;
      if (isServer)
      {
        string? savedOutput = _settingsStore.LoadOutputDevice();
        selectedDevice = !string.IsNullOrEmpty(savedOutput)
          ? devices.FirstOrDefault(d => d.ProductName == savedOutput)
          : null;
        selectedDevice ??= _audioPlayback.GetDefaultOutputDevice(devices);
      }

      (string? stopBinding, List<SoundItem> soundItems) = BuildLocalSoundItems();
      return new StartupLoadResult(autoStart, netConfig, ipConfig, devices, selectedDevice, stopBinding, soundItems);
    });

    await MainThread.InvokeOnMainThreadAsync(() =>
    {
      _port = data.NetConfig.Port;
      _ipConfig = data.IpConfig;

      _suppressSideEffects = true;
      try
      {
        AutoStart = data.AutoStart;
        MasterVolume = Math.Clamp(data.NetConfig.MasterVolume, 0, 100);
        CutPreviousOnPlay = data.NetConfig.CutPreviousOnPlay;
        SelectedTheme = NormalizeTheme(data.NetConfig.Theme);
        _audioPlayback.MasterVolume = MasterVolumeInt;

        if (isServer)
        {
          ServerStart = data.NetConfig.ServerStarted;
          OutputDevices.ReplaceAll(data.Devices);
          SelectedOutputDevice = data.SelectedDevice;
          _audioPlayback.SelectedDeviceNumber = data.SelectedDevice?.DeviceNumber ?? -1;
        }
      }
      finally
      {
        _suppressSideEffects = false;
      }

      if (isServer)
      {
        OnPropertyChanged(nameof(SelectedOutputDevice));
      }

      IsBindingStopKey = false;
      StopBinding = data.StopBinding;
      SetAllSounds(data.SoundItems);

      if (isServer)
      {
        _ = ApplyServerStateAsync(data.NetConfig.ServerStarted, persist: false, skipSettingsReload: true);
      }

      if (isServer && !_soundImportService.HasLocalDownloader)
      {
        ErrorOccurred?.Invoke(this, ("Error", "Could not find import tools. Import feature disabled"));
      }
    });

    _ = Task.Run(() => _updater.CheckForUpdates());
  }

  public void ReloadAppData() => _ = ReloadAppDataAsync();

  public async Task ReloadAppDataAsync()
  {
    _audioPlayback.StopAll();
    _settingsStore.InvalidateCache();

    bool isServer = _remoteControl.IsServerSupported;

    if (isServer)
    {
      _remoteControl.StopServer();
      _suppressSideEffects = true;
      try
      {
        ServerStart = false;
        ServerIpText = string.Empty;
      }
      finally
      {
        _suppressSideEffects = false;
      }
    }
    else if (ClientToggle)
    {
      _remoteControl.DisconnectClient();
      _suppressSideEffects = true;
      try
      {
        ClientToggle = false;
      }
      finally
      {
        _suppressSideEffects = false;
      }
      RemoteButtonText = "Start Remote";
    }

    StartupLoadResult data = await Task.Run(() =>
    {
      AppConfig netConfig = _settingsStore.LoadNetSettings();
      string ipConfig = isServer ? _remoteControl.GetLocalIpAddress() : netConfig.IpAddress;

      IReadOnlyList<AudioOutputDevice> devices = isServer ? _audioPlayback.GetOutputDevices() : [];
      AudioOutputDevice? selectedDevice = null;
      if (isServer)
      {
        string? savedOutput = _settingsStore.LoadOutputDevice();
        selectedDevice = !string.IsNullOrEmpty(savedOutput)
          ? devices.FirstOrDefault(d => d.ProductName == savedOutput)
          : null;
        selectedDevice ??= _audioPlayback.GetDefaultOutputDevice(devices);
      }

      (string? stopBinding, List<SoundItem> soundItems) = BuildLocalSoundItems();
      return new StartupLoadResult(false, netConfig, ipConfig, devices, selectedDevice, stopBinding, soundItems);
    });

    await MainThread.InvokeOnMainThreadAsync(() =>
    {
      _port = data.NetConfig.Port;
      _ipConfig = data.IpConfig;

      _suppressSideEffects = true;
      try
      {
        MasterVolume = Math.Clamp(data.NetConfig.MasterVolume, 0, 100);
        CutPreviousOnPlay = data.NetConfig.CutPreviousOnPlay;
        SelectedTheme = NormalizeTheme(data.NetConfig.Theme);
        _audioPlayback.MasterVolume = MasterVolumeInt;

        if (isServer)
        {
          ServerStart = data.NetConfig.ServerStarted;
          OutputDevices.ReplaceAll(data.Devices);
          SelectedOutputDevice = data.SelectedDevice;
          _audioPlayback.SelectedDeviceNumber = data.SelectedDevice?.DeviceNumber ?? -1;
        }
      }
      finally
      {
        _suppressSideEffects = false;
      }

      if (isServer)
      {
        OnPropertyChanged(nameof(SelectedOutputDevice));
        _ = ApplyServerStateAsync(data.NetConfig.ServerStarted, persist: false, skipSettingsReload: true);
      }

      IsBindingStopKey = false;
      StopBinding = data.StopBinding;
      SetAllSounds(data.SoundItems);
    });
  }

  public void RefreshOutputDevices()
  {
    if (!_remoteControl.IsServerSupported) return;

    IReadOnlyList<AudioOutputDevice> devices = _audioPlayback.GetOutputDevices();
    _suppressSideEffects = true;
    try
    {
      OutputDevices.ReplaceAll(devices);

      string? savedOutput = _settingsStore.LoadOutputDevice();
      AudioOutputDevice? matched = !string.IsNullOrEmpty(savedOutput)
        ? OutputDevices.FirstOrDefault(d => d.ProductName == savedOutput)
        : null;

      SelectedOutputDevice = matched ?? _audioPlayback.GetDefaultOutputDevice(OutputDevices);
      _audioPlayback.SelectedDeviceNumber = SelectedOutputDevice?.DeviceNumber ?? -1;
    }
    finally
    {
      _suppressSideEffects = false;
    }

    OnPropertyChanged(nameof(SelectedOutputDevice));
  }

  public void LoadLocalSounds()
  {
    if (!MainThread.IsMainThread)
    {
      MainThread.BeginInvokeOnMainThread(LoadLocalSounds);
      return;
    }

    (string? stopBinding, List<SoundItem> items) = BuildLocalSoundItems();
    IsBindingStopKey = false;
    StopBinding = stopBinding;
    SetAllSounds(items);
  }

  public async Task LoadRemoteSoundsAsync()
  {
    List<RemoteSoundDto>? files = await _remoteControl.GetRemoteSoundsAsync();
    List<SoundItem> items = BuildRemoteSoundItems(files);

    await MainThread.InvokeOnMainThreadAsync(() =>
    {
      IsBindingStopKey = false;
      StopBinding = null;
      SetAllSounds(items);
    });
  }

  private List<SoundItem> BuildRemoteSoundItems(IReadOnlyList<RemoteSoundDto>? files)
  {
    if (files == null || files.Count == 0)
    {
      return [];
    }

    List<SoundItem> items = new(files.Count);
    long now = Environment.TickCount64;
    foreach (RemoteSoundDto dto in files)
    {
      string normalized = dto.Path.Replace('\\', '/');
      string display = !string.IsNullOrWhiteSpace(dto.DisplayName)
        ? dto.DisplayName
        : Path.GetFileNameWithoutExtension(normalized);

      SoundItem item = new()
      {
        FilePath = dto.Path,
        FileName = Path.GetFileName(normalized),
        DisplayName = display,
        IsFavorite = dto.IsFavorite,
        IsRemote = true
      };

      if (_activeRemotePlaybacks.TryGetValue(dto.Path, out (TimeSpan Duration, long StartTicks) active))
      {
        TimeSpan elapsed = TimeSpan.FromMilliseconds(Math.Max(0, now - active.StartTicks));
        if (active.Duration <= TimeSpan.Zero || elapsed < active.Duration)
        {
          item.BeginRemotePlayback(active.Duration, elapsed);
        }
      }

      items.Add(item);
    }

    return items;
  }

  public SoundItem AddLocalSound(string sourceFilePath)
  {
    string destinationPath = _libraryService.AddSoundFile(sourceFilePath);
    if (_soundsByPath.TryGetValue(destinationPath, out SoundItem? existing))
    {
      return existing;
    }

    SoundItem item = new()
    {
      FilePath = destinationPath,
      FileName = Path.GetFileName(destinationPath),
      DisplayName = Path.GetFileNameWithoutExtension(destinationPath),
      Volume = 100
    };
    MainThread.BeginInvokeOnMainThread(() =>
    {
      if (_soundsByPath.ContainsKey(destinationPath))
      {
        return;
      }

      _allSounds.Add(item);
      SortSounds(_allSounds);
      ApplySoundFilter();
      RebuildIndexesAndSyncHook();
      BroadcastServerLibrary();
    });
    return item;
  }

  public async Task<SoundItem?> AddLocalSoundWithTrimAsync(
    string sourceFilePath,
    AudioTrimRange? trim = null,
    string? preferredBaseName = null,
    CancellationToken cancellationToken = default)
  {
    string destinationPath = await Task.Run(async () =>
    {
      if (trim is { HasTrim: true } || !string.IsNullOrWhiteSpace(preferredBaseName))
      {
        return await _trimService.TrimToDirectoryAsync(
          sourceFilePath,
          _libraryService.SoundsDirectory,
          trim,
          preferredBaseName,
          cancellationToken);
      }

      return _libraryService.AddSoundFile(sourceFilePath);
    }, cancellationToken);

    SoundItem item = new()
    {
      FilePath = destinationPath,
      FileName = Path.GetFileName(destinationPath),
      DisplayName = Path.GetFileNameWithoutExtension(destinationPath),
      Volume = 100
    };

    await MainThread.InvokeOnMainThreadAsync(() =>
    {
      if (_soundsByPath.TryGetValue(destinationPath, out SoundItem? existing))
      {
        item = existing;
        return;
      }

      _allSounds.Add(item);
      SortSounds(_allSounds);
      ApplySoundFilter();
      RebuildIndexesAndSyncHook();
      BroadcastServerLibrary();
    });

    return item;
  }

  public async Task<IReadOnlyList<SoundItem>> AddLocalSoundsAsync(IEnumerable<string> sourceFilePaths)
  {
    List<string> paths = [.. sourceFilePaths.Where(p => !string.IsNullOrWhiteSpace(p))];
    if (paths.Count == 0)
    {
      return [];
    }

    List<string> destinationPaths = await Task.Run(() =>
    {
      HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
      List<string> copied = new(paths.Count);
      foreach (string sourcePath in paths)
      {
        string dest = _libraryService.AddSoundFile(sourcePath);
        if (seen.Add(dest))
        {
          copied.Add(dest);
        }
      }
      return copied;
    });

    List<SoundItem> addedItems = new(destinationPaths.Count);
    await MainThread.InvokeOnMainThreadAsync(() =>
    {
      foreach (string destinationPath in destinationPaths)
      {
        if (_soundsByPath.ContainsKey(destinationPath))
        {
          continue;
        }

        SoundItem item = new()
        {
          FilePath = destinationPath,
          FileName = Path.GetFileName(destinationPath),
          DisplayName = Path.GetFileNameWithoutExtension(destinationPath),
          Volume = 100
        };
        _allSounds.Add(item);
        addedItems.Add(item);
      }

      if (addedItems.Count > 0)
      {
        SortSounds(_allSounds);
        ApplySoundFilter();
        RebuildIndexesAndSyncHook();
        BroadcastServerLibrary();
      }
    });

    return addedItems;
  }

  public async Task<SoundImportResult> ImportUrlToStagingAsync(string url)
  {
    string stagingDir = Path.Combine(FileSystem.CacheDirectory, "import_staging");
    IsDownloading = true;
    DownloadProgress = 0;
    DownloadStatus = "Initializing...";

    IProgress<SoundImportProgress> progress = new MainThreadImportProgress(p =>
    {
      DownloadProgress = p.Progress;
      DownloadStatus = p.StatusText;
    });

    try
    {
      return await _soundImportService.ImportFromUrlAsync(url, stagingDir, progress);
    }
    finally
    {
      MainThread.BeginInvokeOnMainThread(() => IsDownloading = false);
    }
  }

  public async Task RenameSoundAsync(SoundItem item, string newName)
  {
    if (item.IsPlaying)
    {
      item.ResetLocalPlayback();
      await _audioPlayback.StopFileAsync(item.FilePath);
    }

    string newPath = _libraryService.RenameSoundFile(item.FilePath, newName);
    item.FilePath = newPath;
    item.FileName = Path.GetFileName(newPath);
    item.DisplayName = Path.GetFileNameWithoutExtension(newPath);
    SortSounds(_allSounds);
    ApplySoundFilter();
    SaveAllBindings();
    RebuildIndexesAndSyncHook();
    BroadcastServerLibrary();
  }

  public void SetSoundVolume(SoundItem item, int volume)
  {
    item.Volume = volume;
    SaveAllBindings();
  }

  [RelayCommand]
  public void ToggleFavorite(SoundItem? item)
  {
    if (item == null || item.IsRemote)
    {
      return;
    }

    item.IsFavorite = !item.IsFavorite;
    SaveAllBindings();
    SortSounds(_allSounds);
    ApplySoundFilter();
    UpdateShareableSoundsSnapshot();
    BroadcastServerLibrary();
  }

  public void RemoveSound(SoundItem item)
  {
    if (string.Equals(_pendingBindKey, item.FilePath, StringComparison.OrdinalIgnoreCase))
    {
      _pendingBindKey = string.Empty;
      _hotkeyService.CancelKeyCapture();
      item.IsBindingKey = false;
    }

    item.ResetLocalPlayback();
    _allSounds.Remove(item);
    Sounds.Remove(item);
    UpdateEmptyState();
    RebuildIndexesAndSyncHook();
    SaveAllBindings();
    BroadcastServerLibrary();

    _ = StopAndDeleteFileAsync(item.FilePath);
  }

  private async Task StopAndDeleteFileAsync(string filePath)
  {
    try
    {
      await _audioPlayback.StopFileAsync(filePath).ConfigureAwait(false);
      await Task.Run(async () =>
      {
        const int maxAttempts = 6;
        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
          try
          {
            _libraryService.DeleteSoundFile(filePath);
            return;
          }
          catch (IOException) when (attempt < maxAttempts)
          {
            await Task.Delay(60 * attempt).ConfigureAwait(false);
          }
        }
      }).ConfigureAwait(false);
    }
    catch (Exception ex)
    {
      ErrorOccurred?.Invoke(this, ("Delete Error", ex.Message));
    }
  }

  [RelayCommand]
  public void ClearSearch() => SearchQuery = string.Empty;

  [RelayCommand]
  public Task PlaySoundItemAsync(SoundItem? item)
  {
    if (item == null) return Task.CompletedTask;
    return item.IsRemote ? PlayRemoteSoundAsync(item) : PlayLocalSoundAsync(item);
  }

  [RelayCommand]
  public async Task StopOrRemoteStopAsync()
  {
    if (IsRemoteConnected)
    {
      _stopPressed?.TrySetResult();
      await _remoteControl.SendRemoteCommandAsync("STOP");
    }
    else
    {
      StopPlayback();
    }
  }

  [RelayCommand]
  public void BindSoundKey(SoundItem? item)
  {
    if (item != null)
    {
      BeginKeyBinding(item.FilePath);
    }
  }

  [RelayCommand]
  public void BindStopKey() => BeginKeyBinding("stop");

  [RelayCommand]
  public void UnbindSoundKey(SoundItem? item)
  {
    if (item == null)
    {
      return;
    }

    if (string.Equals(_pendingBindKey, item.FilePath, StringComparison.OrdinalIgnoreCase))
    {
      _pendingBindKey = string.Empty;
      _hotkeyService.CancelKeyCapture();
      item.IsBindingKey = false;
    }

    if (string.IsNullOrEmpty(item.Binding))
    {
      RebuildIndexesAndSyncHook();
      return;
    }

    item.Binding = null;
    SaveAllBindings();
    RebuildIndexesAndSyncHook();
  }

  [RelayCommand]
  public void UnbindStopKey()
  {
    if (string.Equals(_pendingBindKey, "stop", StringComparison.OrdinalIgnoreCase))
    {
      _pendingBindKey = string.Empty;
      _hotkeyService.CancelKeyCapture();
      IsBindingStopKey = false;
    }

    if (string.IsNullOrEmpty(StopBinding))
    {
      RebuildIndexesAndSyncHook();
      return;
    }

    StopBinding = null;
    SaveAllBindings();
    RebuildIndexesAndSyncHook();
  }

  [RelayCommand]
  public void RequestRename(SoundItem? item)
  {
    if (item != null)
    {
      RenameRequested?.Invoke(this, item);
    }
  }

  [RelayCommand]
  public void RequestSetVolume(SoundItem? item)
  {
    if (item != null)
    {
      VolumeRequested?.Invoke(this, item);
    }
  }

  [RelayCommand]
  public void RequestRemove(SoundItem? item)
  {
    if (item != null)
    {
      RemoveRequested?.Invoke(this, item);
    }
  }

  public void StopPlayback()
  {
    _audioPlayback.StopAll();
    foreach (SoundItem sound in _allSounds)
    {
      if (sound.IsPlaying)
      {
        sound.ResetLocalPlayback();
      }
    }

    if (_remoteControl.IsServerSupported && ServerStart)
    {
      _remoteControl.BroadcastStopAll();
    }
  }

  public void ReportError(string title, string message) => ErrorOccurred?.Invoke(this, (title, message));

  public void BeginKeyBinding(string soundKey)
  {
    if (string.Equals(_pendingBindKey, soundKey, StringComparison.OrdinalIgnoreCase))
    {
      _pendingBindKey = string.Empty;
      _hotkeyService.CancelKeyCapture();
      IsBindingStopKey = false;
      foreach (SoundItem sound in _allSounds)
      {
        sound.IsBindingKey = false;
      }

      RebuildIndexesAndSyncHook();
      return;
    }

    IsBindingStopKey = string.Equals(soundKey, "stop", StringComparison.OrdinalIgnoreCase);
    foreach (SoundItem sound in _allSounds)
    {
      sound.IsBindingKey = !IsBindingStopKey &&
        string.Equals(sound.FilePath, soundKey, StringComparison.OrdinalIgnoreCase);
    }

    _pendingBindKey = soundKey;
    _hotkeyService.BeginKeyCapture();
  }

  public void SaveAllBindings()
  {
    Dictionary<string, SoundBindingEntry> entries = new(StringComparer.OrdinalIgnoreCase);
    if (!string.IsNullOrEmpty(StopBinding))
    {
      entries["stop"] = new SoundBindingEntry { Binding = StopBinding, Volume = 100 };
    }

    foreach (SoundItem sound in _allSounds)
    {
      if (sound.Binding != null || sound.Volume != 100 || sound.IsFavorite)
      {
        entries[_settingsStore.NormalizeSoundKey(sound.FilePath)] = new SoundBindingEntry
        {
          Binding = sound.Binding,
          Volume = sound.Volume,
          IsFavorite = sound.IsFavorite
        };
      }
    }

    _settingsStore.SaveBindings(entries);
  }

  public void DownloadUpdate(AppCastItem updateDetails) => _updater.DownloadLatest(updateDetails);

  public void RefreshPortFromSettings()
  {
    AppConfig config = _settingsStore.LoadNetSettings();
    _port = config.Port;
    if (_remoteControl.IsClientSupported)
    {
      _ipConfig = config.IpAddress;
    }
  }

  public string GetConfiguredRemoteIp()
  {
    RefreshPortFromSettings();
    return _ipConfig;
  }

  public async Task<bool> ConnectRemoteAsync(string serverIp, int? portOverride = null)
  {
    _activeRemotePlaybacks.Clear();
    if (portOverride is > 0 and <= 65535)
    {
      _port = portOverride.Value;
    }
    else
    {
      RefreshPortFromSettings();
    }

    RemoteButtonText = "Connecting...";
    bool isConnected = await _remoteControl.ConnectClientAsync(serverIp, _port);
    if (isConnected)
    {
      _suppressSideEffects = true;
      ClientToggle = true;
      _suppressSideEffects = false;
      RemoteButtonText = "Stop Remote";
      await LoadRemoteSoundsAsync();
      return true;
    }

    RemoteButtonText = "Connection failed";
    _suppressSideEffects = true;
    ClientToggle = false;
    _suppressSideEffects = false;

    _ = ResetRemoteButtonTextAfterDelayAsync();
    return false;
  }

  private async Task ResetRemoteButtonTextAfterDelayAsync()
  {
    await Task.Delay(5000);
    if (!ClientToggle && RemoteButtonText is "Connection failed" or "Server not found")
    {
      RemoteButtonText = "Start Remote";
    }
  }

  public Task<IReadOnlyList<DiscoveredServer>> DiscoverRemoteServersAsync(CancellationToken cancellationToken = default)
  {
    RefreshPortFromSettings();
    return _remoteControl.DiscoverServersAsync(_port, _ipConfig, cancellationToken);
  }

  public void SaveRemoteEndpoint(string ipAddress, int port)
  {
    AppConfig latest = _settingsStore.LoadNetSettings();
    latest.IpAddress = ipAddress.Trim();
    if (port is > 0 and <= 65535)
    {
      latest.Port = port;
      _port = port;
    }

    _ipConfig = latest.IpAddress;
    _settingsStore.SaveNetSettings(latest);
  }

  public (string HostName, string IpAddress, int Port, string PairingUri) GetServerPairingInfo()
  {
    string ip = _remoteControl.GetLocalIpAddress();
    int effectivePort = _port > 0 ? _port : 5000;
    return (Environment.MachineName, ip, effectivePort, RemotePairingHelper.BuildPairingUri(ip, effectivePort));
  }

  public async Task HandleMissingRemoteIpAsync()
  {
    RemoteButtonText = "Server not found";
    _suppressSideEffects = true;
    ClientToggle = false;
    _suppressSideEffects = false;

    await ResetRemoteButtonTextAfterDelayAsync();
  }

  public void DisconnectRemote()
  {
    _activeRemotePlaybacks.Clear();
    _remoteControl.DisconnectClient();
    _suppressSideEffects = true;
    ClientToggle = false;
    _suppressSideEffects = false;
    LoadLocalSounds();
    RemoteButtonText = "Start Remote";
  }

  public void SetClientConnectingState(bool connecting)
  {
    _suppressSideEffects = true;
    ClientToggle = connecting;
    _suppressSideEffects = false;
    RemoteButtonText = connecting ? "Finding server..." : "Disconnecting...";
  }

  [RelayCommand]
  public void CloseApp()
  {
    _audioPlayback.StopAll();
    if (_hotkeyService.IsSupported)
    {
      _hotkeyService.CancelKeyCapture();
      _hotkeyService.StopGlobalHook();
    }

    if (_remoteControl.IsServerSupported)
    {
      _remoteControl.StopServer();
    }

    if (_remoteControl.IsClientSupported)
    {
      _remoteControl.DisconnectClient();
    }

    _updater.StopUpdater();
    Application.Current?.Quit();
  }

  partial void OnSelectedOutputDeviceChanged(AudioOutputDevice? value)
  {
    if (value == null) return;
    _audioPlayback.SelectedDeviceNumber = value.DeviceNumber;
    if (!_suppressSideEffects)
    {
      _settingsStore.SaveOutputDevice(value.ProductName);
    }
  }

  partial void OnAutoStartChanged(bool value)
  {
    if (!_suppressSideEffects && _autoStartService.IsSupported)
    {
      _autoStartService.SetAutoStart(value);
    }
  }

  partial void OnMasterVolumeChanged(double value)
  {
    _audioPlayback.MasterVolume = MasterVolumeInt;
    if (!_suppressSideEffects)
    {
      ScheduleSavePlaybackSettings();
    }
  }

  partial void OnCutPreviousOnPlayChanged(bool value)
  {
    if (!_suppressSideEffects)
    {
      SavePlaybackSettings();
    }
  }

  private void ScheduleSavePlaybackSettings()
  {
    _savePlaybackSettingsCts?.Cancel();
    _savePlaybackSettingsCts?.Dispose();
    CancellationTokenSource cts = new();
    _savePlaybackSettingsCts = cts;
    _ = SavePlaybackSettingsDebouncedAsync(cts.Token);
  }

  private async Task SavePlaybackSettingsDebouncedAsync(CancellationToken token)
  {
    try
    {
      await Task.Delay(250, token);
      SavePlaybackSettings();
    }
    catch (OperationCanceledException)
    {
    }
  }

  public void SavePlaybackSettings()
  {
    _savePlaybackSettingsCts?.Cancel();
    AppConfig latest = _settingsStore.LoadNetSettings();
    latest.MasterVolume = MasterVolumeInt;
    latest.CutPreviousOnPlay = CutPreviousOnPlay;
    _settingsStore.SaveNetSettings(latest);
  }

  partial void OnSelectedThemeChanged(string value)
  {
    ApplyThemeToApplication(value);
  }

  [RelayCommand]
  public void SetTheme(string? theme)
  {
    string normalized = NormalizeTheme(theme);
    SelectedTheme = normalized;

    if (!_suppressSideEffects)
    {
      AppConfig latest = _settingsStore.LoadNetSettings();
      latest.Theme = normalized;
      _settingsStore.SaveNetSettings(latest);
    }
  }

  private static string NormalizeTheme(string? theme) =>
    theme is "Light" or "Dark" or "System" ? theme : "System";

  private static void ApplyThemeToApplication(string theme)
  {
    if (Application.Current == null)
    {
      return;
    }

    Application.Current.UserAppTheme = theme switch
    {
      "Light" => AppTheme.Light,
      "Dark" => AppTheme.Dark,
      _ => AppTheme.Unspecified
    };
  }

  partial void OnServerStartChanged(bool value)
  {
    if (_suppressSideEffects || !_remoteControl.IsServerSupported) return;
    _ = ApplyServerStateAsync(value, persist: true);
  }

  private (string? StopBinding, List<SoundItem> Items) BuildLocalSoundItems()
  {
    Dictionary<string, SoundBindingEntry> bindings = _settingsStore.LoadBindings();
    string? stopBinding = bindings.TryGetValue("stop", out SoundBindingEntry? stopEntry) ? stopEntry.Binding : null;

    List<string> files = _libraryService.GetPlayableSoundFiles();
    List<SoundItem> items = new(files.Count);
    bool hotkeySupported = _hotkeyService.IsSupported;

    foreach (string filePath in files)
    {
      string key = _settingsStore.NormalizeSoundKey(filePath);
      bindings.TryGetValue(key, out SoundBindingEntry? entry);

      items.Add(new SoundItem
      {
        FilePath = filePath,
        FileName = Path.GetFileName(filePath),
        DisplayName = Path.GetFileNameWithoutExtension(filePath),
        Binding = hotkeySupported ? entry?.Binding : null,
        Volume = entry?.Volume ?? 100,
        IsFavorite = entry?.IsFavorite ?? false,
        IsRemote = false
      });
    }

    return (stopBinding, items);
  }

  partial void OnSearchQueryChanged(string value)
  {
    if (_suppressSearchFilter)
    {
      return;
    }

    ApplySoundFilter();
  }

  private static readonly IComparer<SoundItem> SoundSortComparer = Comparer<SoundItem>.Create(static (a, b) =>
  {
    if (ReferenceEquals(a, b)) return 0;
    if (a is null) return -1;
    if (b is null) return 1;

    int favoriteCompare = b.IsFavorite.CompareTo(a.IsFavorite);
    if (favoriteCompare != 0)
    {
      return favoriteCompare;
    }

    int displayCompare = StringComparer.OrdinalIgnoreCase.Compare(a.DisplayName, b.DisplayName);
    return displayCompare != 0
      ? displayCompare
      : StringComparer.OrdinalIgnoreCase.Compare(a.FileName, b.FileName);
  });

  private static void SortSounds(List<SoundItem> items) => items.Sort(SoundSortComparer);

  private void SetAllSounds(IEnumerable<SoundItem> items)
  {
    _allSounds.Clear();
    _allSounds.AddRange(items);
    SortSounds(_allSounds);

    _suppressSearchFilter = true;
    try
    {
      SearchQuery = string.Empty;
    }
    finally
    {
      _suppressSearchFilter = false;
    }

    Sounds.ReplaceAll(_allSounds);
    UpdateEmptyState();
    RebuildIndexesAndSyncHook();
  }

  private void ApplySoundFilter()
  {
    if (!HasSearchQuery)
    {
      Sounds.ReplaceAll(_allSounds);
    }
    else
    {
      string query = SearchQuery.Trim();
      List<SoundItem> filtered = new(_allSounds.Count);
      foreach (SoundItem sound in _allSounds)
      {
        if (sound.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase))
        {
          filtered.Add(sound);
        }
      }
      Sounds.ReplaceAll(filtered);
    }

    UpdateEmptyState();
  }

  private bool MatchesSearchFilter(SoundItem item)
  {
    if (!HasSearchQuery)
    {
      return true;
    }

    return item.DisplayName.Contains(SearchQuery.Trim(), StringComparison.OrdinalIgnoreCase);
  }

  private void UpdateEmptyState()
  {
    IsSoundsEmpty = Sounds.Count == 0;
    if (HasSearchQuery && _allSounds.Count > 0)
    {
      EmptyStateTitle = "No matching sounds";
      EmptyStateSubtitle = "Try a different search term or clear the filter.";
    }
    else if (IsRemoteConnected)
    {
      EmptyStateTitle = "No remote sounds";
      EmptyStateSubtitle = "No playable sounds were found on the connected PC.";
    }
    else
    {
      EmptyStateTitle = "No sounds yet";
      EmptyStateSubtitle = "Tap Add Sound or Import to build your soundboard.";
    }
  }

  private void RebuildIndexesAndSyncHook()
  {
    Dictionary<string, List<SoundItem>> hotkeyMap = new(StringComparer.OrdinalIgnoreCase);
    Dictionary<string, SoundItem> soundsByPath = new(_allSounds.Count, StringComparer.OrdinalIgnoreCase);

    foreach (SoundItem sound in _allSounds)
    {
      if (!string.IsNullOrEmpty(sound.FilePath))
      {
        soundsByPath.TryAdd(sound.FilePath, sound);
      }

      if (!sound.IsRemote && !string.IsNullOrEmpty(sound.Binding))
      {
        string normalizedBinding = HotkeyHelper.NormalizeBinding(sound.Binding);
        if (!string.IsNullOrEmpty(normalizedBinding))
        {
          if (!hotkeyMap.TryGetValue(normalizedBinding, out List<SoundItem>? list))
          {
            list = [];
            hotkeyMap[normalizedBinding] = list;
          }
          list.Add(sound);
        }
      }
    }

    _hotkeyMap = hotkeyMap;
    _soundsByPath = soundsByPath;
    _activeStopBinding = !string.IsNullOrEmpty(StopBinding)
      ? HotkeyHelper.NormalizeBinding(StopBinding)
      : null;

    UpdateShareableSoundsSnapshot();

    if (!_hotkeyService.IsSupported)
    {
      return;
    }

    if (hotkeyMap.Count > 0 || !string.IsNullOrEmpty(_activeStopBinding))
    {
      _hotkeyService.StartGlobalHook();
    }
    else
    {
      _hotkeyService.StopGlobalHook();
    }
  }

  private void UpdateShareableSoundsSnapshot()
  {
    if (!_remoteControl.IsServerSupported)
    {
      return;
    }

    List<RemoteSoundDto> snapshot = new(_allSounds.Count);
    foreach (SoundItem sound in _allSounds)
    {
      if (!sound.IsRemote && !string.IsNullOrEmpty(sound.FilePath))
      {
        snapshot.Add(new RemoteSoundDto
        {
          Path = sound.FilePath,
          DisplayName = sound.DisplayName,
          IsFavorite = sound.IsFavorite
        });
      }
    }

    _shareableSoundsSnapshot = snapshot;
  }

  private List<RemoteSoundDto> GetShareableRemoteSounds() => _shareableSoundsSnapshot;

  private List<RemotePlaybackEntry> GetActiveLocalPlaybackEntries()
  {
    List<RemotePlaybackEntry> ReadEntries()
    {
      List<RemotePlaybackEntry> entries = [];
      long now = Environment.TickCount64;
      foreach (SoundItem sound in _allSounds)
      {
        if (!sound.IsRemote &&
            sound.IsPlaying &&
            sound.ActivePlaybackDuration > TimeSpan.Zero &&
            sound.ActivePlaybackStartTicks > 0)
        {
          long durationMs = Math.Max(0, (long)sound.ActivePlaybackDuration.TotalMilliseconds);
          long elapsedMs = Math.Max(0, now - sound.ActivePlaybackStartTicks);
          if (elapsedMs < durationMs)
          {
            entries.Add(new RemotePlaybackEntry
            {
              Path = sound.FilePath,
              DurationMs = durationMs,
              ElapsedMs = elapsedMs
            });
          }
        }
      }
      return entries;
    }

    if (MainThread.IsMainThread)
    {
      return ReadEntries();
    }

    try
    {
      return MainThread.InvokeOnMainThreadAsync(ReadEntries).GetAwaiter().GetResult();
    }
    catch
    {
      return [];
    }
  }

  private void BroadcastServerLibrary()
  {
    if (_remoteControl.IsServerSupported && ServerStart && !IsRemoteConnected)
    {
      _remoteControl.BroadcastLibraryUpdated(GetShareableRemoteSounds());
    }
  }

  private Task PlayLocalSoundAsync(SoundItem item, bool skipCutPrevious = false)
  {
    if (CutPreviousOnPlay && !skipCutPrevious)
    {
      StopPlayback();
    }

    bool started = false;
    return _audioPlayback.PlayAsync(
      item.FilePath,
      item.Volume,
      onStarted: duration =>
      {
        started = true;
        MainThread.BeginInvokeOnMainThread(() =>
        {
          item.BeginLocalPlayback(duration);
          if (_remoteControl.IsServerSupported && ServerStart)
          {
            _remoteControl.BroadcastPlaybackStarted(item.FilePath, duration);
          }
        });
      },
      onEnded: () =>
      {
        if (started)
        {
          MainThread.BeginInvokeOnMainThread(() =>
          {
            bool wasPlaying = item.IsPlaying;
            item.EndLocalPlayback();
            if (wasPlaying && !item.IsPlaying && _remoteControl.IsServerSupported && ServerStart)
            {
              _remoteControl.BroadcastPlaybackEnded(item.FilePath);
            }
          });
        }
      },
      onError: message => ErrorOccurred?.Invoke(this, ("Error", message)));
  }

  private Task PlayByPathAsync(string filePath)
  {
    if (_soundsByPath.TryGetValue(filePath, out SoundItem? item))
    {
      return PlayLocalSoundAsync(item);
    }

    if (CutPreviousOnPlay)
    {
      StopPlayback();
    }

    return _audioPlayback.PlayAsync(
      filePath,
      100,
      onError: message => ErrorOccurred?.Invoke(this, ("Error", message)));
  }

  private async Task PlayRemoteSoundAsync(SoundItem item)
  {
    bool success = await _remoteControl.SendRemoteCommandAsync(item.FilePath);
    if (!success) return;

    if (_remoteControl.IsLiveSyncActive)
    {
      return;
    }

    using CancellationTokenSource delayCts = new();
    try
    {
      _stopPressed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      Task stopTask = _stopPressed.Task;
      Task timeout = Task.Delay(2500, delayCts.Token);
      MainThread.BeginInvokeOnMainThread(() => item.IsPlayingRemote = true);
      await Task.WhenAny(stopTask, timeout);
      await delayCts.CancelAsync();
    }
    finally
    {
      MainThread.BeginInvokeOnMainThread(() => item.IsPlayingRemote = false);
    }
  }

  private void OnRemoteLibraryUpdated(object? sender, IReadOnlyList<RemoteSoundDto> sounds)
  {
    MainThread.BeginInvokeOnMainThread(() =>
    {
      if (!IsRemoteConnected)
      {
        return;
      }

      List<SoundItem> items = BuildRemoteSoundItems(sounds);
      _allSounds.Clear();
      _allSounds.AddRange(items);
      SortSounds(_allSounds);
      ApplySoundFilter();
      RebuildIndexesAndSyncHook();
    });
  }

  private void OnRemotePlaybackStarted(object? sender, (string Path, TimeSpan Duration, TimeSpan Elapsed) e)
  {
    MainThread.BeginInvokeOnMainThread(() =>
    {
      if (!IsRemoteConnected)
      {
        return;
      }

      long startTicks = Environment.TickCount64 - (long)Math.Max(0, e.Elapsed.TotalMilliseconds);
      _activeRemotePlaybacks[e.Path] = (e.Duration, startTicks);

      if (_soundsByPath.TryGetValue(e.Path, out SoundItem? sound))
      {
        sound.BeginRemotePlayback(e.Duration, e.Elapsed);
      }
    });
  }

  private void OnRemotePlaybackEnded(object? sender, string path)
  {
    MainThread.BeginInvokeOnMainThread(() =>
    {
      _activeRemotePlaybacks.Remove(path);
      if (IsRemoteConnected && _soundsByPath.TryGetValue(path, out SoundItem? sound))
      {
        sound.EndRemotePlayback();
      }
    });
  }

  private void OnRemotePlaybackStoppedAll(object? sender, EventArgs e)
  {
    MainThread.BeginInvokeOnMainThread(() =>
    {
      _activeRemotePlaybacks.Clear();
      _stopPressed?.TrySetResult();
      foreach (SoundItem sound in _allSounds)
      {
        if (sound.IsPlayingRemote)
        {
          sound.EndRemotePlayback();
        }
      }
    });
  }

  private void OnRemoteDisconnected(object? sender, EventArgs e)
  {
    MainThread.BeginInvokeOnMainThread(() =>
    {
      if (!ClientToggle)
      {
        return;
      }

      _activeRemotePlaybacks.Clear();
      _stopPressed?.TrySetResult();
      DisconnectRemote();
      RemoteInfoMessage?.Invoke(this, "Disconnected from PC");
    });
  }

  public bool IsFirewallGuideHidden() => _settingsStore.LoadNetSettings().HideFirewallGuide;

  public void SetHideFirewallGuide(bool hide)
  {
    AppConfig latest = _settingsStore.LoadNetSettings();
    if (latest.HideFirewallGuide == hide)
    {
      return;
    }

    latest.HideFirewallGuide = hide;
    _settingsStore.SaveNetSettings(latest);
  }

  private async Task ApplyServerStateAsync(bool enabled, bool persist, bool skipSettingsReload = false)
  {
    try
    {
      if (!skipSettingsReload)
      {
        RefreshPortFromSettings();
      }

      bool shouldShowFirewallGuide = false;
      if (persist)
      {
        AppConfig latest = _settingsStore.LoadNetSettings();
        latest.ServerStarted = enabled;
        latest.IpAddress = _ipConfig;
        latest.Port = _port;
        _settingsStore.SaveNetSettings(latest);
        shouldShowFirewallGuide = enabled && _remoteControl.IsServerSupported && !latest.HideFirewallGuide;
      }
      else if (enabled && _remoteControl.IsServerSupported)
      {
        shouldShowFirewallGuide = !IsFirewallGuideHidden();
      }

      if (enabled)
      {
        ServerIpText = await _remoteControl.StartServerAsync(
          _port,
          GetShareableRemoteSounds,
          GetActiveLocalPlaybackEntries,
          filePath => _ = PlayByPathAsync(filePath),
          StopPlayback);

        if (shouldShowFirewallGuide)
        {
          ServerFirewallGuideRequested?.Invoke(this, _port > 0 ? _port : 5000);
        }
      }
      else
      {
        _remoteControl.StopServer();
        ServerIpText = string.Empty;
      }
    }
    catch (Exception ex)
    {
      ErrorOccurred?.Invoke(this, ("Error", $"Server error: {ex.Message}"));
    }
  }

  private void OnCapturedKeyPressed(object? sender, string keyCode)
  {
    if (string.IsNullOrEmpty(_pendingBindKey))
    {
      _hotkeyService.CancelKeyCapture();
      RebuildIndexesAndSyncHook();
      return;
    }

    string boundKey = _pendingBindKey;
    _pendingBindKey = string.Empty;

    _hotkeyService.CancelKeyCapture();

    MainThread.BeginInvokeOnMainThread(() => _ = HandleCapturedKeyAsync(boundKey, keyCode));
  }

  private async Task HandleCapturedKeyAsync(string boundKey, string keyCode)
  {
    try
    {
      string normalizedKey = HotkeyHelper.NormalizeBinding(keyCode);
      bool isStopTarget = string.Equals(boundKey, "stop", StringComparison.OrdinalIgnoreCase);
      SoundItem? targetSound = null;

      if (isStopTarget)
      {
        IsBindingStopKey = false;
      }
      else if (_soundsByPath.TryGetValue(boundKey, out targetSound))
      {
        targetSound.IsBindingKey = false;
      }
      else
      {
        return;
      }

      if (string.IsNullOrEmpty(normalizedKey))
      {
        return;
      }

      List<string> conflicts = [];
      if (!isStopTarget &&
          !string.IsNullOrEmpty(StopBinding) &&
          string.Equals(HotkeyHelper.NormalizeBinding(StopBinding), normalizedKey, StringComparison.OrdinalIgnoreCase))
      {
        conflicts.Add("Stop button");
      }

      foreach (SoundItem other in _allSounds)
      {
        if (!other.IsRemote &&
            !ReferenceEquals(other, targetSound) &&
            !string.IsNullOrEmpty(other.Binding) &&
            string.Equals(HotkeyHelper.NormalizeBinding(other.Binding), normalizedKey, StringComparison.OrdinalIgnoreCase))
        {
          conflicts.Add($"\"{other.DisplayName}\"");
        }
      }

      if (conflicts.Count > 0)
      {
        string displayKey = HotkeyHelper.FormatDisplay(normalizedKey);
        string conflictSummary = conflicts.Count <= 3
          ? string.Join(", ", conflicts)
          : $"{string.Join(", ", conflicts.Take(3))}, and {conflicts.Count - 3} more";

        string message = isStopTarget
          ? $"{displayKey} is already bound to {conflictSummary}.\n\nBind the Stop button to {displayKey} as well? Pressing OK will trigger both when {displayKey} is pressed; Cancel keeps the existing binding."
          : conflicts.Contains("Stop button")
            ? $"{displayKey} is already bound to {conflictSummary}.\n\nPress OK to assign it anyway (both will trigger when {displayKey} is pressed), or Cancel to abort."
            : $"{displayKey} is already bound to {conflictSummary}.\n\nPress OK to assign it anyway and play all assigned sounds at the same time when {displayKey} is pressed, or Cancel to abort.";

        bool confirmed = await _dialogService.ShowConfirmAsync(
          "Duplicate Key Binding",
          message,
          accept: "OK",
          cancel: "Cancel");

        if (!confirmed)
        {
          return;
        }
      }

      if (isStopTarget)
      {
        StopBinding = normalizedKey;
      }
      else if (targetSound != null)
      {
        targetSound.Binding = normalizedKey;
      }

      SaveAllBindings();
    }
    finally
    {
      RebuildIndexesAndSyncHook();
    }
  }

  private void OnGlobalKeyPressed(object? sender, string keyCode)
  {
    string normalized = HotkeyHelper.NormalizeBinding(keyCode);
    if (string.IsNullOrEmpty(normalized))
    {
      return;
    }

    bool stoppedAll = false;
    if (string.Equals(_activeStopBinding, normalized, StringComparison.OrdinalIgnoreCase))
    {
      StopPlayback();
      stoppedAll = true;
    }

    if (_hotkeyMap.TryGetValue(normalized, out List<SoundItem>? sounds) && sounds.Count > 0)
    {
      if (CutPreviousOnPlay && !stoppedAll)
      {
        StopPlayback();
      }

      foreach (SoundItem sound in sounds)
      {
        _ = PlayLocalSoundAsync(sound, skipCutPrevious: true);
      }
    }
  }

  private sealed record StartupLoadResult(
    bool AutoStart,
    AppConfig NetConfig,
    string IpConfig,
    IReadOnlyList<AudioOutputDevice> Devices,
    AudioOutputDevice? SelectedDevice,
    string? StopBinding,
    List<SoundItem> SoundItems);

  private sealed class MainThreadImportProgress(Action<SoundImportProgress> handler) : IProgress<SoundImportProgress>
  {
    public void Report(SoundImportProgress value)
    {
      if (MainThread.IsMainThread)
      {
        handler(value);
      }
      else
      {
        MainThread.BeginInvokeOnMainThread(() => handler(value));
      }
    }
  }
}
