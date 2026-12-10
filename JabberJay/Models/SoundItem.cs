using CommunityToolkit.Mvvm.ComponentModel;
using JabberJay.Helpers;

namespace JabberJay.Models;

public partial class SoundItem : ObservableObject
{
  private static readonly string[] CachedVolumeLabels = Enumerable.Range(0, 101).Select(i => $"{i}%").ToArray();

  private string _formattedDisplayName = "▶  ";
  private int _activeLocalPlays;

  public TimeSpan ActivePlaybackDuration { get; private set; }
  public long ActivePlaybackStartTicks { get; private set; }
  public long ActivePlaybackVersion { get; private set; }

  [ObservableProperty]
  private string _filePath = string.Empty;

  [ObservableProperty]
  private string _fileName = string.Empty;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(PlayLabelText))]
  [NotifyPropertyChangedFor(nameof(CardTitleText))]
  private string _displayName = string.Empty;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(BindLabelText))]
  [NotifyPropertyChangedFor(nameof(HasBinding))]
  private string? _binding;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(BindLabelText))]
  [NotifyPropertyChangedFor(nameof(HasBinding))]
  private bool _isBindingKey;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(VolumeLabelText))]
  private int _volume = 100;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(PlayLabelText))]
  [NotifyPropertyChangedFor(nameof(CardTitleText))]
  private bool _isPlaying;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(PlayLabelText))]
  [NotifyPropertyChangedFor(nameof(CardTitleText))]
  private bool _isPlayingRemote;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(ShowLocalControls))]
  private bool _isRemote;

  [ObservableProperty]
  private bool _isFavorite;

  public string PlayLabelText =>
    IsPlayingRemote ? "Playing" : (IsPlaying ? "Playing..." : _formattedDisplayName);

  public string CardTitleText =>
    IsPlayingRemote ? "Playing" : (IsPlaying ? "Playing..." : DisplayName);

  public string BindLabelText =>
    IsBindingKey
      ? "Press Key..."
      : (!string.IsNullOrEmpty(Binding) ? HotkeyHelper.FormatDisplay(Binding) : "Bind Key");

  public bool HasBinding => !string.IsNullOrEmpty(Binding) && !IsBindingKey;

  public string VolumeLabelText => GetVolumeLabel(Volume);

  public bool ShowLocalControls => !IsRemote;

  partial void OnDisplayNameChanged(string value)
  {
    _formattedDisplayName = $"▶  {value}";
  }

  public void BeginLocalPlayback(TimeSpan duration)
  {
    _activeLocalPlays++;
    ActivePlaybackDuration = duration;
    ActivePlaybackStartTicks = Environment.TickCount64;
    ActivePlaybackVersion++;
    IsPlaying = true;
    OnPropertyChanged(nameof(ActivePlaybackVersion));
  }

  public void EndLocalPlayback()
  {
    if (_activeLocalPlays > 1)
    {
      _activeLocalPlays--;
      return;
    }

    _activeLocalPlays = 0;
    ActivePlaybackDuration = TimeSpan.Zero;
    ActivePlaybackStartTicks = 0;
    IsPlaying = false;
  }

  public void ResetLocalPlayback()
  {
    _activeLocalPlays = 0;
    ActivePlaybackDuration = TimeSpan.Zero;
    ActivePlaybackStartTicks = 0;
    IsPlaying = false;
  }

  public void BeginRemotePlayback(TimeSpan duration, TimeSpan elapsed = default)
  {
    long elapsedMs = elapsed > TimeSpan.Zero ? (long)elapsed.TotalMilliseconds : 0;
    ActivePlaybackDuration = duration;
    ActivePlaybackStartTicks = Environment.TickCount64 - Math.Max(0, elapsedMs);
    ActivePlaybackVersion++;
    IsPlayingRemote = true;
    OnPropertyChanged(nameof(ActivePlaybackVersion));
  }

  public void EndRemotePlayback()
  {
    ActivePlaybackDuration = TimeSpan.Zero;
    ActivePlaybackStartTicks = 0;
    IsPlayingRemote = false;
  }

  public static string GetVolumeLabel(int volume) =>
    (uint)volume < (uint)CachedVolumeLabels.Length ? CachedVolumeLabels[volume] : $"{volume}%";
}
