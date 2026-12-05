using System.Collections.ObjectModel;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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

  public ObservableCollection<AudioOutputDevice> OutputDevices { get; } = [];
  public ObservableCollection<SoundItem> Sounds { get; } = [];

  [ObservableProperty]
  private AudioOutputDevice? _selectedOutputDevice;

  [ObservableProperty]
  private bool _autoStart;

  [ObservableProperty]
  private bool _serverStart;

  [ObservableProperty]
  private string _serverIpText = string.Empty;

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
  private string? _stopBinding;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(StopBindLabelText))]
  private bool _isBindingStopKey;

  public string StopBindLabelText => IsBindingStopKey ? "Press Key..." : (StopBinding ?? "Bind Key");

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

  public void Initialize()
  {
    _suppressSideEffects = true;
    try
    {
      AutoStart = _autoStartService.IsSupported && _autoStartService.GetAutoStart();
    }
    finally
    {
      _suppressSideEffects = false;
    }

    ApplyNetSettings();
    RefreshOutputDevices();
    LoadLocalSounds();

    if (_hotkeyService.IsSupported)
    {
      _hotkeyService.StartGlobalHook();
    }

    if (_remoteControl.IsServerSupported && !_soundImportService.HasLocalDownloader)
    {
      ErrorOccurred?.Invoke(this, ("Error", "Could not find import tools. Import feature disabled"));
    }

    _updater.CheckForUpdates();
  }

  public void ReloadAppData()
  {
    _audioPlayback.StopAll();

    if (_remoteControl.IsServerSupported)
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

      ApplyNetSettings();
      RefreshOutputDevices();
    }
    else
    {
      if (ClientToggle)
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

      ApplyNetSettings();
    }

    LoadLocalSounds();
  }

  public void RefreshOutputDevices()
  {
    if (!_remoteControl.IsServerSupported) return;

    IReadOnlyList<AudioOutputDevice> devices = _audioPlayback.GetOutputDevices();
    _suppressSideEffects = true;
    try
    {
      OutputDevices.Clear();
      foreach (AudioOutputDevice device in devices)
      {
        OutputDevices.Add(device);
      }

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

    Dictionary<string, SoundBindingEntry> bindings = _settingsStore.LoadBindings();
    IsBindingStopKey = false;
    StopBinding = bindings.TryGetValue("stop", out SoundBindingEntry? stopEntry) ? stopEntry.Binding : null;

    Sounds.Clear();
    foreach (string filePath in _libraryService.GetPlayableSoundFiles())
    {
      string key = _settingsStore.NormalizeSoundKey(filePath);
      bindings.TryGetValue(key, out SoundBindingEntry? entry);

      Sounds.Add(new SoundItem
      {
        FilePath = filePath,
        FileName = Path.GetFileName(filePath),
        DisplayName = Path.GetFileNameWithoutExtension(filePath),
        Binding = _hotkeyService.IsSupported ? entry?.Binding : null,
        Volume = entry?.Volume ?? 100,
        IsRemote = false
      });
    }
  }

  public async Task LoadRemoteSoundsAsync()
  {
    List<string>? files = await _remoteControl.GetRemoteSoundsAsync();

    await MainThread.InvokeOnMainThreadAsync(() =>
    {
      IsBindingStopKey = false;
      StopBinding = null;
      Sounds.Clear();

      if (files is { Count: > 0 })
      {
        foreach (string filePath in files)
        {
          string normalized = filePath.Replace('\\', '/');
          Sounds.Add(new SoundItem
          {
            FilePath = filePath,
            FileName = Path.GetFileName(normalized),
            DisplayName = Path.GetFileNameWithoutExtension(normalized),
            IsRemote = true
          });
        }
      }
    });
  }

  public SoundItem AddLocalSound(string sourceFilePath)
  {
    string destinationPath = _libraryService.AddSoundFile(sourceFilePath);
    SoundItem? existing = Sounds.FirstOrDefault(s =>
      string.Equals(s.FilePath, destinationPath, StringComparison.OrdinalIgnoreCase));

    if (existing != null)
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
    MainThread.BeginInvokeOnMainThread(() => Sounds.Add(item));
    return item;
  }

  public async Task<SoundImportResult> ImportSoundFromUrlAsync(string url)
  {
    IsDownloading = true;
    DownloadProgress = 0;
    DownloadStatus = "Initializing...";

    IProgress<SoundImportProgress> progress = new Progress<SoundImportProgress>(p =>
    {
      MainThread.BeginInvokeOnMainThread(() =>
      {
        DownloadProgress = p.Progress;
        DownloadStatus = p.StatusText;
      });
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
          Sounds.Add(item);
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
    SaveAllBindings();
  }

  public void SetSoundVolume(SoundItem item, int volume)
  {
    item.Volume = volume;
    SaveAllBindings();
  }

  public void RemoveSound(SoundItem item)
  {
    Sounds.Remove(item);

    if (_remoteControl.IsServerSupported)
    {
      SaveAllBindings();
    }

    _libraryService.DeleteSoundFile(item.FilePath);
  }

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

  public void BeginKeyBinding(string soundKey)
  {
    IsBindingStopKey = string.Equals(soundKey, "stop", StringComparison.OrdinalIgnoreCase);
    foreach (SoundItem sound in Sounds)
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

    foreach (SoundItem sound in Sounds)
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
    SoundItem? item = Sounds.FirstOrDefault(s =>
      string.Equals(s.FilePath, filePath, StringComparison.OrdinalIgnoreCase));
    if (item != null)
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

    try
    {
      _stopPressed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      Task stopTask = _stopPressed.Task;
      Task timeout = Task.Delay(5000);
      MainThread.BeginInvokeOnMainThread(() => item.IsPlayingRemote = true);
      await Task.WhenAny(stopTask, timeout);
    }
    finally
    {
      MainThread.BeginInvokeOnMainThread(() => item.IsPlayingRemote = false);
    }
  }

  private void ApplyNetSettings()
  {
    AppConfig config = _settingsStore.LoadNetSettings();
    _port = config.Port;

    if (_remoteControl.IsServerSupported)
    {
      _ipConfig = _remoteControl.GetLocalIpAddress();
      _suppressSideEffects = true;
      ServerStart = config.ServerStarted;
      _suppressSideEffects = false;
      _ = ApplyServerStateAsync(config.ServerStarted, persist: false);
    }
    else
    {
      _ipConfig = config.IpAddress;
    }
  }

  private async Task ApplyServerStateAsync(bool enabled, bool persist)
  {
    try
    {
      RefreshPortFromSettings();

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
      _hotkeyService.StartGlobalHook();
      return;
    }

    string boundKey = _pendingBindKey;
    _pendingBindKey = string.Empty;

    _hotkeyService.CancelKeyCapture();
    _hotkeyService.StartGlobalHook();

    MainThread.BeginInvokeOnMainThread(() =>
    {
      if (string.Equals(boundKey, "stop", StringComparison.OrdinalIgnoreCase))
      {
        IsBindingStopKey = false;
        StopBinding = keyCode;
      }
      else
      {
        SoundItem? sound = Sounds.FirstOrDefault(s =>
          string.Equals(s.FilePath, boundKey, StringComparison.OrdinalIgnoreCase));
        if (sound != null)
        {
          sound.IsBindingKey = false;
          sound.Binding = keyCode;
        }
      }

      SaveAllBindings();
    });
  }

  private void OnGlobalKeyPressed(object? sender, string keyCode)
  {
    if (string.Equals(StopBinding, keyCode, StringComparison.Ordinal))
    {
      MainThread.BeginInvokeOnMainThread(StopPlayback);
      return;
    }

    SoundItem? sound = Sounds.FirstOrDefault(s => string.Equals(s.Binding, keyCode, StringComparison.Ordinal));
    if (sound != null)
    {
      MainThread.BeginInvokeOnMainThread(() => _ = PlayLocalSoundAsync(sound));
    }
  }
}
