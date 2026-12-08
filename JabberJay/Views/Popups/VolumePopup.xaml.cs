using CommunityToolkit.Maui.Views;
using JabberJay.Helpers;
using JabberJay.Models;

namespace JabberJay.Views.Popups;

public partial class VolumePopup : Popup
{
  private int _lastDisplayedVolume = -1;

  public VolumePopup(string title, int currentVolume)
  {
    InitializeComponent();
    TitleLabel.Text = title;
    int clamped = Math.Clamp(currentVolume, 0, 100);
    VolumeSlider.Value = clamped;
    _lastDisplayedVolume = clamped;
    ValueLabel.Text = SoundItem.GetVolumeLabel(clamped);
  }

  private void OnPopupOpened(object? sender, EventArgs e)
  {
    PopupCard.AnimatePopupEntrance();
  }

  private void OnSliderValueChanged(object? sender, ValueChangedEventArgs e)
  {
    int rounded = (int)Math.Round(e.NewValue);
    if (rounded == _lastDisplayedVolume)
    {
      return;
    }

    _lastDisplayedVolume = rounded;
    ValueLabel.Text = SoundItem.GetVolumeLabel(rounded);
  }

  private void OnPresetClicked(object? sender, TappedEventArgs e)
  {
    if (int.TryParse(e.Parameter?.ToString(), out int preset))
    {
      VolumeSlider.Value = Math.Clamp(preset, 0, 100);
    }
  }

  private void OnOkClicked(object? sender, TappedEventArgs e)
  {
    Close((int)Math.Round(VolumeSlider.Value));
  }

  private void OnCancelClicked(object? sender, TappedEventArgs e)
  {
    Close();
  }
}
