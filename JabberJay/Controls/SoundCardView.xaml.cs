using System.Windows.Input;

namespace JabberJay.Controls;

public partial class SoundCardView : ContentView
{
  public static readonly BindableProperty PlayCommandProperty =
    BindableProperty.Create(nameof(PlayCommand), typeof(ICommand), typeof(SoundCardView));

  public static readonly BindableProperty BindKeyCommandProperty =
    BindableProperty.Create(nameof(BindKeyCommand), typeof(ICommand), typeof(SoundCardView));

  public static readonly BindableProperty RenameCommandProperty =
    BindableProperty.Create(nameof(RenameCommand), typeof(ICommand), typeof(SoundCardView));

  public static readonly BindableProperty SetVolumeCommandProperty =
    BindableProperty.Create(nameof(SetVolumeCommand), typeof(ICommand), typeof(SoundCardView));

  public static readonly BindableProperty RemoveCommandProperty =
    BindableProperty.Create(nameof(RemoveCommand), typeof(ICommand), typeof(SoundCardView));

  public static readonly BindableProperty ShowKeyBindingsProperty =
    BindableProperty.Create(nameof(ShowKeyBindings), typeof(bool), typeof(SoundCardView), false);

  public ICommand? PlayCommand
  {
    get => (ICommand?)GetValue(PlayCommandProperty);
    set => SetValue(PlayCommandProperty, value);
  }

  public ICommand? BindKeyCommand
  {
    get => (ICommand?)GetValue(BindKeyCommandProperty);
    set => SetValue(BindKeyCommandProperty, value);
  }

  public ICommand? RenameCommand
  {
    get => (ICommand?)GetValue(RenameCommandProperty);
    set => SetValue(RenameCommandProperty, value);
  }

  public ICommand? SetVolumeCommand
  {
    get => (ICommand?)GetValue(SetVolumeCommandProperty);
    set => SetValue(SetVolumeCommandProperty, value);
  }

  public ICommand? RemoveCommand
  {
    get => (ICommand?)GetValue(RemoveCommandProperty);
    set => SetValue(RemoveCommandProperty, value);
  }

  public bool ShowKeyBindings
  {
    get => (bool)GetValue(ShowKeyBindingsProperty);
    set => SetValue(ShowKeyBindingsProperty, value);
  }

  public SoundCardView()
  {
    InitializeComponent();

#if WINDOWS
    CardGrid.ColumnDefinitions = new ColumnDefinitionCollection(
      new ColumnDefinition(GridLength.Star),
      new ColumnDefinition(GridLength.Auto),
      new ColumnDefinition(GridLength.Auto),
      new ColumnDefinition(GridLength.Auto));
#else
    CardGrid.ColumnDefinitions = new ColumnDefinitionCollection(
      new ColumnDefinition(GridLength.Star),
      new ColumnDefinition(GridLength.Star),
      new ColumnDefinition(GridLength.Star));
#endif
  }
}
