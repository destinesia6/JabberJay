using CommunityToolkit.Maui.Views;

namespace JabberJay.Views.Popups;

public partial class RenamePopup : Popup
{
  public RenamePopup()
  {
    InitializeComponent();
  }

  private void OkButton_Clicked(object sender, EventArgs e)
  {
    Close(NewTextEntry.Text);
  }

  private void CancelButton_Clicked(object sender, EventArgs e)
  {
    Close();
  }
}