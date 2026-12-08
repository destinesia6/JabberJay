using JabberJay.Models;

namespace JabberJay.Controls;

public class SoundCardTemplateSelector : DataTemplateSelector
{
  public DataTemplate? LocalTemplate { get; set; }
  public DataTemplate? RemoteTemplate { get; set; }

  protected override DataTemplate OnSelectTemplate(object item, BindableObject container) =>
    item is SoundItem { IsRemote: true } ? RemoteTemplate! : LocalTemplate!;
}
