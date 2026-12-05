using CommunityToolkit.Mvvm.ComponentModel;

namespace JabberJay.Models;

public partial class SoundItem : ObservableObject
{
  [ObservableProperty]
  private string _filePath = string.Empty;

  [ObservableProperty]
  private string _fileName = string.Empty;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(PlayLabelText))]
  private string _displayName = string.Empty;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(BindLabelText))]
  private string? _binding;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(BindLabelText))]
  private bool _isBindingKey;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(VolumeLabelText))]
  private int _volume = 100;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(PlayLabelText))]
  private bool _isPlaying;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(PlayLabelText))]
  private bool _isPlayingRemote;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(ShowLocalControls))]
  private bool _isRemote;

  public string PlayLabelText =>
    IsPlayingRemote ? "Playing" : (IsPlaying ? "Playing..." : $"▶  {DisplayName}");

  public string BindLabelText =>
    IsBindingKey ? "Press Key..." : (Binding ?? "Bind Key");

  public string VolumeLabelText => $"{Volume}%";

  public bool ShowLocalControls => !IsRemote;
}
