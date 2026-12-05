using CommunityToolkit.Maui.Views;

namespace JabberJay.Views.Popups;

public partial class ImportSoundPopup : Popup
{
  public ImportSoundPopup()
  {
    InitializeComponent();
  }

  private void OnDownloadClicked(object? sender, TappedEventArgs e)
  {
    Close(UrlEntry.Text ?? string.Empty);
  }

  private void OnDownloadCompleted(object? sender, EventArgs e)
  {
    Close(UrlEntry.Text ?? string.Empty);
  }

  private void OnCancelClicked(object? sender, TappedEventArgs e)
  {
    Close();
  }
}
