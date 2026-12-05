using CommunityToolkit.Maui.Views;

namespace JabberJay.Views.Popups;

public partial class VolumePopup : Popup
{
  public VolumePopup(string title, int currentVolume)
  {
    InitializeComponent();
    TitleLabel.Text = title;
    VolumeSlider.Value = Math.Clamp(currentVolume, 0, 100);
    ValueLabel.Text = $"{(int)Math.Round(VolumeSlider.Value)}%";
  }

  private void OnSliderValueChanged(object? sender, ValueChangedEventArgs e)
  {
    ValueLabel.Text = $"{(int)Math.Round(e.NewValue)}%";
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
