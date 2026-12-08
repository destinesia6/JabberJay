using CommunityToolkit.Maui.Views;
using JabberJay.Helpers;

namespace JabberJay.Views.Popups;

public partial class RenamePopup : Popup
{
  public RenamePopup(string? currentName = null)
  {
    InitializeComponent();
    if (!string.IsNullOrEmpty(currentName))
    {
      NewTextEntry.Text = currentName;
    }
  }

  private void OnPopupOpened(object? sender, EventArgs e)
  {
    PopupCard.AnimatePopupEntrance();
  }

  private void OkButton_Clicked(object? sender, EventArgs e)
  {
    Close(NewTextEntry.Text);
  }

  private void CancelButton_Clicked(object? sender, EventArgs e)
  {
    Close();
  }
}
