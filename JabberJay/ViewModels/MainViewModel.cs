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
  private readonly ISoundImportService _soundImportService;
  private readonly IBackupService _backupService;
  private readonly IRemoteControlService _remoteControl;
  private readonly IHotkeyService _hotkeyService;
  private readonly IAutoStartService _autoStartService;
  private readonly Updater _updater;

  private bool _suppressSideEffects;
  private int _port = 5000;
  private string _ipConfig = string.Empty;
  private string _pendingBindKey = string.Empty;
  private TaskCompletionSource? _stopPressed;

  private volatile Dictionary<string, SoundItem> _hotkeyMap = new(StringComparer.Ordinal);
  private volatile Dictionary<string, SoundItem> _soundsByPath = new(StringComparer.OrdinalIgnoreCase);
  private volatile string? _activeStopBinding;
  private readonly List<SoundItem> _allSounds = [];
  private bool _suppressSearchFilter;

  public BatchObservableCollection<AudioOutputDevice> OutputDevices { get; } = [];
  public BatchObservableCollection<SoundItem> Sounds { get; } = [];

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(HasSearchQuery))]
  private string _searchQuery = string.Empty;

  [ObservableProperty]
  private double _cardWidth = DeviceInfo.Platform == DevicePlatform.Android ? 116 : 248;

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

  public string StopBindLabelText => IsBindingStopKey ? "Press Key..." : (StopBinding ?? "Bind Key");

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

  public event EventHandler<SoundItem>? RenameRequested;
  public event EventHandler<SoundItem>? VolumeRequested;
  public event EventHandler<SoundItem>? RemoveRequested;
  public event EventHandler<AppCastItem>? UpdateAvailable;
  public event EventHandler? UpdateDownloadStarted;
  public event EventHandler<double>? UpdateDownloadProgress;
  public event EventHandler<DownloadFinishedEventArgs>? UpdateDownloadFinished;
  public event EventHandler? UpdateDownloadFailed;
  public event EventHandler<(string Title, string Message)>? ErrorOccurred;

  public MainViewModel(
    ISettingsStore settingsStore,
    ISoundLibraryService libraryService,
    IAudioPlaybackService audioPlayback,
    ISoundImportService soundImportService,
    IBackupService backupService,
    IRemoteControlService remoteControl,
    IHotkeyService hotkeyService,
    IAutoStartService autoStartService,
    Updater updater)
  {
    _settingsStore = settingsStore;
    _libraryService = libraryService;
    _audioPlayback = audioPlayback;
    _soundImportService = soundImportService;
    _backupService = backupService;
    _remoteControl = remoteControl;
    _hotkeyService = hotkeyService;
    _autoStartService = autoStartService;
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

      if (isServer)
      {
        _suppressSideEffects = true;
        try
        {
          ServerStart = data.NetConfig.ServerStarted;
          OutputDevices.ReplaceAll(data.Devices);
          SelectedOutputDevice = data.SelectedDevice;
          _audioPlayback.SelectedDeviceNumber = data.SelectedDevice?.DeviceNumber ?? -1;
        }
        finally
        {
          _suppressSideEffects = false;
        }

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
    List<string>? files = await _remoteControl.GetRemoteSoundsAsync();
    List<SoundItem> items = files is { Count: > 0 } ? new List<SoundItem>(files.Count) : [];

    if (files is { Count: > 0 })
    {
      foreach (string filePath in files)
      {
        string normalized = filePath.Replace('\\', '/');
        items.Add(new SoundItem
        {
          FilePath = filePath,
          FileName = Path.GetFileName(normalized),
          DisplayName = Path.GetFileNameWithoutExtension(normalized),
          IsRemote = true
        });
      }
    }

    await MainThread.InvokeOnMainThreadAsync(() =>
    {
      IsBindingStopKey = false;
      StopBinding = null;
      SetAllSounds(items);
    });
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
      if (MatchesSearchFilter(item))
      {
        Sounds.Add(item);
      }
      UpdateEmptyState();
      RebuildIndexesAndSyncHook();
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
        if (MatchesSearchFilter(item))
        {
          Sounds.Add(item);
        }
        addedItems.Add(item);
      }

      if (addedItems.Count > 0)
      {
        UpdateEmptyState();
        RebuildIndexesAndSyncHook();
      }
    });

    return addedItems;
  }

  public async Task<SoundImportResult> ImportSoundFromUrlAsync(string url)
  {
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
      SoundImportResult result = await _soundImportService.ImportFromUrlAsync(url, progress);
      if (result.Success && !string.IsNullOrEmpty(result.FilePath))
      {
        await MainThread.InvokeOnMainThreadAsync(() =>
        {
          DownloadStatus = "Adding button...";
          SoundItem item = new()
          {
            FilePath = result.FilePath,
            FileName = Path.GetFileName(result.FilePath),
            DisplayName = Path.GetFileNameWithoutExtension(result.FilePath),
            Volume = 100
          };
          _allSounds.Add(item);
          if (MatchesSearchFilter(item))
          {
            Sounds.Add(item);
          }
          UpdateEmptyState();
          RebuildIndexesAndSyncHook();
        });
      }

      return result;
    }
    finally
    {
      MainThread.BeginInvokeOnMainThread(() => IsDownloading = false);
    }
  }

  public void RenameSound(SoundItem item, string newName)
  {
    string newPath = _libraryService.RenameSoundFile(item.FilePath, newName);
    item.FilePath = newPath;
    item.FileName = Path.GetFileName(newPath);
    item.DisplayName = Path.GetFileNameWithoutExtension(newPath);
    if (MatchesSearchFilter(item))
    {
      if (!Sounds.Contains(item))
      {
        Sounds.Add(item);
      }
    }
    else
    {
      Sounds.Remove(item);
    }
    UpdateEmptyState();
    SaveAllBindings();
    RebuildIndexesAndSyncHook();
  }

  public void SetSoundVolume(SoundItem item, int volume)
  {
    item.Volume = volume;
    SaveAllBindings();
  }

  public void RemoveSound(SoundItem item)
  {
    _allSounds.Remove(item);
    Sounds.Remove(item);
    UpdateEmptyState();
    RebuildIndexesAndSyncHook();

    if (_remoteControl.IsServerSupported)
    {
      SaveAllBindings();
    }

    _libraryService.DeleteSoundFile(item.FilePath);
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

  public void StopPlayback() => _audioPlayback.StopAll();

  public void ReportError(string title, string message) => ErrorOccurred?.Invoke(this, (title, message));

  public void BeginKeyBinding(string soundKey)
  {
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
      if (sound.Binding != null || sound.Volume != 100)
      {
        entries[_settingsStore.NormalizeSoundKey(sound.FilePath)] = new SoundBindingEntry
        {
          Binding = sound.Binding,
          Volume = sound.Volume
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

  public async Task<bool> ConnectRemoteAsync(string serverIp)
  {
    RemoteButtonText = "Connecting...";
    bool isConnected = await _remoteControl.ConnectClientAsync(serverIp, _port);
    if (isConnected)
    {
      RemoteButtonText = "Stop Remote";
      await LoadRemoteSoundsAsync();
      return true;
    }

    RemoteButtonText = "Connection failed";
    _suppressSideEffects = true;
    ClientToggle = false;
    _suppressSideEffects = false;

    await Task.Delay(5000);
    RemoteButtonText = "Start Remote";
    return false;
  }

  public async Task HandleMissingRemoteIpAsync()
  {
    RemoteButtonText = "Server not found";
    _suppressSideEffects = true;
    ClientToggle = false;
    _suppressSideEffects = false;

    await Task.Delay(5000);
    RemoteButtonText = "Start Remote";
  }

  public void DisconnectRemote()
  {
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

  private void SetAllSounds(IEnumerable<SoundItem> items)
  {
    _allSounds.Clear();
    _allSounds.AddRange(items);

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
    Dictionary<string, SoundItem> hotkeyMap = new(StringComparer.Ordinal);
    Dictionary<string, SoundItem> soundsByPath = new(_allSounds.Count, StringComparer.OrdinalIgnoreCase);

    foreach (SoundItem sound in _allSounds)
    {
      if (!string.IsNullOrEmpty(sound.FilePath))
      {
        soundsByPath.TryAdd(sound.FilePath, sound);
      }

      if (!sound.IsRemote && !string.IsNullOrEmpty(sound.Binding))
      {
        hotkeyMap.TryAdd(sound.Binding, sound);
      }
    }

    _hotkeyMap = hotkeyMap;
    _soundsByPath = soundsByPath;
    _activeStopBinding = StopBinding;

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

  private Task PlayLocalSoundAsync(SoundItem item)
  {
    return _audioPlayback.PlayAsync(
      item.FilePath,
      item.Volume,
      onStarted: () => MainThread.BeginInvokeOnMainThread(() => item.IsPlaying = true),
      onEnded: () => MainThread.BeginInvokeOnMainThread(() => item.IsPlaying = false),
      onError: message => ErrorOccurred?.Invoke(this, ("Error", message)));
  }

  private Task PlayByPathAsync(string filePath)
  {
    if (_soundsByPath.TryGetValue(filePath, out SoundItem? item))
    {
      return PlayLocalSoundAsync(item);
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

    using CancellationTokenSource delayCts = new();
    try
    {
      _stopPressed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      Task stopTask = _stopPressed.Task;
      Task timeout = Task.Delay(5000, delayCts.Token);
      MainThread.BeginInvokeOnMainThread(() => item.IsPlayingRemote = true);
      await Task.WhenAny(stopTask, timeout);
      await delayCts.CancelAsync();
    }
    finally
    {
      MainThread.BeginInvokeOnMainThread(() => item.IsPlayingRemote = false);
    }
  }

  private async Task ApplyServerStateAsync(bool enabled, bool persist, bool skipSettingsReload = false)
  {
    try
    {
      if (!skipSettingsReload)
      {
        RefreshPortFromSettings();
      }

      if (persist)
      {
        _settingsStore.SaveNetSettings(new AppConfig
        {
          ServerStarted = enabled,
          IpAddress = _ipConfig,
          Port = _port
        });
      }

      if (enabled)
      {
        ServerIpText = await _remoteControl.StartServerAsync(
          _port,
          _libraryService.GetShareableSoundFiles,
          filePath => _ = PlayByPathAsync(filePath),
          StopPlayback);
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

    MainThread.BeginInvokeOnMainThread(() =>
    {
      if (string.Equals(boundKey, "stop", StringComparison.OrdinalIgnoreCase))
      {
        IsBindingStopKey = false;
        StopBinding = keyCode;
      }
      else if (_soundsByPath.TryGetValue(boundKey, out SoundItem? sound))
      {
        sound.IsBindingKey = false;
        sound.Binding = keyCode;
      }

      SaveAllBindings();
      RebuildIndexesAndSyncHook();
    });
  }

  private void OnGlobalKeyPressed(object? sender, string keyCode)
  {
    if (string.Equals(_activeStopBinding, keyCode, StringComparison.Ordinal))
    {
      StopPlayback();
      return;
    }

    if (_hotkeyMap.TryGetValue(keyCode, out SoundItem? sound))
    {
      _ = PlayLocalSoundAsync(sound);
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
