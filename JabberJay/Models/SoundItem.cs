using CommunityToolkit.Mvvm.ComponentModel;

namespace JabberJay.Models;

public partial class SoundItem : ObservableObject
{
  private static readonly string[] CachedVolumeLabels = Enumerable.Range(0, 101).Select(i => $"{i}%").ToArray();

  private string _formattedDisplayName = "▶  ";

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

  public string PlayLabelText =>
    IsPlayingRemote ? "Playing" : (IsPlaying ? "Playing..." : _formattedDisplayName);

  public string CardTitleText =>
    IsPlayingRemote ? "Playing" : (IsPlaying ? "Playing..." : DisplayName);

  public string BindLabelText =>
    IsBindingKey ? "Press Key..." : (Binding ?? "Bind Key");

  public bool HasBinding => !string.IsNullOrEmpty(Binding) && !IsBindingKey;

  public string VolumeLabelText => GetVolumeLabel(Volume);

  public bool ShowLocalControls => !IsRemote;

  partial void OnDisplayNameChanged(string value)
  {
    _formattedDisplayName = $"▶  {value}";
  }

  public static string GetVolumeLabel(int volume) =>
    (uint)volume < (uint)CachedVolumeLabels.Length ? CachedVolumeLabels[volume] : $"{volume}%";
}
