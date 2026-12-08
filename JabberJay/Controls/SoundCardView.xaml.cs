using System.ComponentModel;
using JabberJay.Helpers;
using JabberJay.Models;
using JabberJay.ViewModels;
using Microsoft.Maui.Controls.Shapes;

namespace JabberJay.Controls;

public partial class SoundCardView : ContentView
{
  public static readonly BindableProperty CommandTargetProperty =
    BindableProperty.Create(nameof(CommandTarget), typeof(MainViewModel), typeof(SoundCardView));

  public static readonly BindableProperty CardWidthProperty =
    BindableProperty.Create(nameof(CardWidth), typeof(double), typeof(SoundCardView), 150.0, propertyChanged: OnCardWidthChanged);

  private SoundItem? _subscribedItem;
  private bool _lastPlayingState;
  private int _lastSliderVolume = -1;
  private bool _suppressVolumeSync;
  private CancellationTokenSource? _deleteCancelCts;

  public MainViewModel? CommandTarget
  {
    get => (MainViewModel?)GetValue(CommandTargetProperty);
    set => SetValue(CommandTargetProperty, value);
  }

  public double CardWidth
  {
    get => (double)GetValue(CardWidthProperty);
    set => SetValue(CardWidthProperty, value);
  }

  private static void OnCardWidthChanged(BindableObject bindable, object oldValue, object newValue)
  {
    if (bindable is SoundCardView card && newValue is double width && width > 0)
    {
      card.CardShell.WidthRequest = width;
    }
  }

  public SoundCardView()
  {
    InitializeComponent();
    CardShell.WidthRequest = CardWidth;

    Loaded += OnCardLoaded;
    Unloaded += OnCardUnloaded;

#if WINDOWS
    ActionBarGrid.ColumnDefinitions = new ColumnDefinitionCollection(
      new ColumnDefinition(GridLength.Star),
      new ColumnDefinition(GridLength.Auto),
      new ColumnDefinition(GridLength.Auto),
      new ColumnDefinition(GridLength.Auto));
#else
    BindTriggerBorder.Behaviors.Clear();
    ClearBindBorder.Behaviors.Clear();
    BindKeyBorder.Behaviors.Clear();
    ActionBarGrid.Children.Remove(BindKeyBorder);
    ActionBarGrid.ColumnDefinitions = new ColumnDefinitionCollection(
      new ColumnDefinition(GridLength.Star),
      new ColumnDefinition(GridLength.Star),
      new ColumnDefinition(GridLength.Star));

    RenamePanel.Padding = new Thickness(6);
    RenamePanel.RowSpacing = 4;
    RenamePanel.ColumnSpacing = 4;
    RenamePanel.RowDefinitions = new RowDefinitionCollection(
      new RowDefinition(GridLength.Auto),
      new RowDefinition(GridLength.Auto));
    RenamePanel.ColumnDefinitions = new ColumnDefinitionCollection(
      new ColumnDefinition(GridLength.Star),
      new ColumnDefinition(GridLength.Star));
    Grid.SetRow(InlineRenameBorder, 0);
    Grid.SetColumn(InlineRenameBorder, 0);
    Grid.SetColumnSpan(InlineRenameBorder, 2);
    Grid.SetRow(InlineRenameSaveBorder, 1);
    Grid.SetColumn(InlineRenameSaveBorder, 0);
    InlineRenameSaveBorder.WidthRequest = -1;
    InlineRenameSaveBorder.HeightRequest = 28;
    Grid.SetRow(InlineRenameCancelBorder, 1);
    Grid.SetColumn(InlineRenameCancelBorder, 1);
    InlineRenameCancelBorder.WidthRequest = -1;
    InlineRenameCancelBorder.HeightRequest = 28;

    DeleteConfirmPanel.Children.Remove(RemovePromptLabel);
    DeleteConfirmPanel.ColumnDefinitions = new ColumnDefinitionCollection(
      new ColumnDefinition(GridLength.Star),
      new ColumnDefinition(GridLength.Star));
    Grid.SetColumn(InlineDeleteConfirmBorder, 0);
    Grid.SetColumn(InlineDeleteCancelBorder, 1);
#endif
  }

  private void OnCardLoaded(object? sender, EventArgs e)
  {
    if (Application.Current != null)
    {
      Application.Current.RequestedThemeChanged -= OnAppThemeChanged;
      Application.Current.RequestedThemeChanged += OnAppThemeChanged;
    }

    ApplyPlayingVisuals(_subscribedItem != null && (_subscribedItem.IsPlaying || _subscribedItem.IsPlayingRemote), animate: false);
  }

  private void OnCardUnloaded(object? sender, EventArgs e)
  {
    if (Application.Current != null)
    {
      Application.Current.RequestedThemeChanged -= OnAppThemeChanged;
    }

    PlayingDot.AnimatePlayingPulse(false);
    CancelDeleteTimeout();
  }

  private void OnAppThemeChanged(object? sender, AppThemeChangedEventArgs e)
  {
    ApplyPlayingVisuals(_lastPlayingState, animate: false);
  }

  protected override void OnBindingContextChanged()
  {
    if (_subscribedItem != null)
    {
      _subscribedItem.PropertyChanged -= OnSoundItemPropertyChanged;
      _subscribedItem = null;
    }

    ResetInlineModes();
    CardShell.Scale = 1.0;
    CardShell.Opacity = 1.0;

    base.OnBindingContextChanged();

    if (BindingContext is SoundItem item)
    {
      _subscribedItem = item;
      _subscribedItem.PropertyChanged += OnSoundItemPropertyChanged;
      UpdatePlayingState(item, animate: false);
      UpdateBindingState(item, animate: false);
    }
    else
    {
      _lastPlayingState = false;
      ApplyPlayingVisuals(false, animate: false);
    }
  }

  private void OnSoundItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
  {
    if (_subscribedItem == null)
    {
      return;
    }

    if (e.PropertyName is nameof(SoundItem.IsPlaying) or nameof(SoundItem.IsPlayingRemote))
    {
      UpdatePlayingState(_subscribedItem, animate: true);
    }
    else if (e.PropertyName is nameof(SoundItem.IsBindingKey) or nameof(SoundItem.HasBinding))
    {
      UpdateBindingState(_subscribedItem, animate: e.PropertyName == nameof(SoundItem.IsBindingKey));
    }
  }

  private void UpdatePlayingState(SoundItem item, bool animate)
  {
    bool isPlaying = item.IsPlaying || item.IsPlayingRemote;
    if (isPlaying == _lastPlayingState)
    {
      if (!animate)
      {
        ApplyPlayingVisuals(isPlaying, animate: false);
      }

      return;
    }

    _lastPlayingState = isPlaying;
    ApplyPlayingVisuals(isPlaying, animate);
  }

  private void ApplyPlayingVisuals(bool isPlaying, bool animate)
  {
    PlayingDot.AnimatePlayingPulse(isPlaying);

    bool isLight = Application.Current?.RequestedTheme == AppTheme.Light;
    if (isPlaying)
    {
      Brush? accentBrush = GetResourceBrush("AccentStrokeBrush");
      if (accentBrush != null)
      {
        CardShell.Stroke = accentBrush;
      }

      Color? activeBadge = GetResourceColor("PlayBadgeActiveBg");
      if (activeBadge != null)
      {
        if (animate)
        {
          PlayBadge.AnimateBackgroundColorTo(activeBadge, 140);
        }
        else
        {
          PlayBadge.BackgroundColor = activeBadge;
        }
      }

      PlayIconLabel.TextColor = Colors.White;
    }
    else
    {
      Brush? subtleBrush = GetResourceBrush(isLight ? "BorderSubtleBrushLight" : "BorderSubtleBrushDark");
      if (subtleBrush != null)
      {
        CardShell.Stroke = subtleBrush;
      }

      Color? idleBadge = GetResourceColor(isLight ? "PlayBadgeBgLight" : "PlayBadgeBgDark");
      if (idleBadge != null)
      {
        if (animate)
        {
          PlayBadge.AnimateBackgroundColorTo(idleBadge, 140);
        }
        else
        {
          PlayBadge.BackgroundColor = idleBadge;
        }
      }

      Color? accentColor = GetResourceColor("AccentButtonColor");
      if (accentColor != null)
      {
        PlayIconLabel.TextColor = accentColor;
      }
    }
  }

  private void UpdateBindingState(SoundItem item, bool animate)
  {
#if WINDOWS
    BindTriggerBorder.StrokeShape = new RoundRectangle
    {
      CornerRadius = item.HasBinding ? new CornerRadius(8, 0, 8, 0) : new CornerRadius(8)
    };

    Color? targetColor = item.IsBindingKey
      ? GetResourceColor("BindingHighlightColor")
      : BindHoverBehavior.NormalColor;

    if (targetColor == null)
    {
      return;
    }

    if (animate)
    {
      BindTriggerBorder.AnimateBackgroundColorTo(targetColor, 140);
    }
    else
    {
      BindTriggerBorder.BackgroundColor = targetColor;
    }
#endif
  }

  private void ResetInlineModes()
  {
    CancelDeleteTimeout();
    RenamePanel.IsVisible = false;
    PlayPanel.IsVisible = true;
    VolumePanel.IsVisible = false;
    DeleteConfirmPanel.IsVisible = false;
    ActionBarGrid.IsVisible = true;
  }

  private void CancelDeleteTimeout()
  {
    if (_deleteCancelCts != null)
    {
      _deleteCancelCts.Cancel();
      _deleteCancelCts.Dispose();
      _deleteCancelCts = null;
    }
  }

  private static Color? GetResourceColor(string key) =>
    Application.Current?.Resources.TryGetValue(key, out object? value) == true && value is Color color
      ? color
      : null;

  private static Brush? GetResourceBrush(string key) =>
    Application.Current?.Resources.TryGetValue(key, out object? value) == true && value is Brush brush
      ? brush
      : null;

  private void OnPlayTapped(object? sender, TappedEventArgs e)
  {
    if (BindingContext is SoundItem item)
    {
      PlayBadge.AnimateResponsiveTap(0.92, 1.0);
      CommandTarget?.PlaySoundItemCommand.Execute(item);
    }
  }

  private void OnBindKeyTapped(object? sender, TappedEventArgs e)
  {
    if (BindingContext is SoundItem item)
    {
      CommandTarget?.BindSoundKeyCommand.Execute(item);
    }
  }

  private void OnClearBindTapped(object? sender, TappedEventArgs e)
  {
    if (BindingContext is SoundItem item)
    {
      CommandTarget?.UnbindSoundKeyCommand.Execute(item);
    }
  }

  private void OnRenameTapped(object? sender, TappedEventArgs e)
  {
    if (BindingContext is not SoundItem item)
    {
      return;
    }

    PlayPanel.IsVisible = false;
    InlineRenameEntry.Text = item.DisplayName;
    RenamePanel.AnimateLiquidMorphIn();
    InlineRenameEntry.Focus();
  }

  private void OnInlineRenameSave(object? sender, EventArgs e)
  {
    if (BindingContext is SoundItem item)
    {
      string newName = InlineRenameEntry.Text?.Trim() ?? string.Empty;
      if (!string.IsNullOrEmpty(newName) && !string.Equals(newName, item.DisplayName, StringComparison.Ordinal))
      {
        try
        {
          CommandTarget?.RenameSound(item, newName);
        }
        catch (Exception ex)
        {
          CommandTarget?.ReportError("Rename Error", ex.Message);
        }
      }
    }

    RenamePanel.IsVisible = false;
    PlayPanel.AnimateLiquidMorphIn();
  }

  private void OnInlineRenameCancel(object? sender, TappedEventArgs e)
  {
    RenamePanel.IsVisible = false;
    PlayPanel.AnimateLiquidMorphIn();
  }

  private void OnSetVolumeTapped(object? sender, TappedEventArgs e)
  {
    if (BindingContext is not SoundItem item)
    {
      return;
    }

    CancelDeleteTimeout();
    DeleteConfirmPanel.IsVisible = false;
    ActionBarGrid.IsVisible = false;

    _suppressVolumeSync = true;
    try
    {
      int clamped = Math.Clamp(item.Volume, 0, 100);
      _lastSliderVolume = clamped;
      InlineVolumeSlider.Value = clamped;
      InlineVolumeLabel.Text = SoundItem.GetVolumeLabel(clamped);
    }
    finally
    {
      _suppressVolumeSync = false;
    }

    VolumePanel.AnimateLiquidMorphIn();
  }

  private void OnInlineVolumeChanged(object? sender, ValueChangedEventArgs e)
  {
    if (_suppressVolumeSync)
    {
      return;
    }

    int rounded = Math.Clamp((int)Math.Round(e.NewValue), 0, 100);
    if (rounded == _lastSliderVolume)
    {
      return;
    }

    _lastSliderVolume = rounded;
    InlineVolumeLabel.Text = SoundItem.GetVolumeLabel(rounded);
    if (BindingContext is SoundItem item)
    {
      item.Volume = rounded;
    }
  }

  private void OnInlineVolumeDragCompleted(object? sender, EventArgs e)
  {
    if (BindingContext is SoundItem item)
    {
      int rounded = Math.Clamp((int)Math.Round(InlineVolumeSlider.Value), 0, 100);
      CommandTarget?.SetSoundVolume(item, rounded);
    }
  }

  private void OnInlineVolumeDone(object? sender, TappedEventArgs e)
  {
    if (BindingContext is SoundItem item)
    {
      int rounded = Math.Clamp((int)Math.Round(InlineVolumeSlider.Value), 0, 100);
      CommandTarget?.SetSoundVolume(item, rounded);
    }

    VolumePanel.IsVisible = false;
    ActionBarGrid.AnimateLiquidMorphIn();
  }

  private void OnRemoveTapped(object? sender, TappedEventArgs e)
  {
    CancelDeleteTimeout();
    VolumePanel.IsVisible = false;
    ActionBarGrid.IsVisible = false;
    DeleteConfirmPanel.AnimateLiquidMorphIn();

    CancellationTokenSource cts = new();
    _deleteCancelCts = cts;
    _ = AutoCancelDeleteAsync(cts.Token);
  }

  private async Task AutoCancelDeleteAsync(CancellationToken token)
  {
    try
    {
      await Task.Delay(4000, token);
      MainThread.BeginInvokeOnMainThread(() =>
      {
        if (!token.IsCancellationRequested && DeleteConfirmPanel.IsVisible)
        {
          DeleteConfirmPanel.IsVisible = false;
          ActionBarGrid.AnimateLiquidMorphIn();
        }
      });
    }
    catch (OperationCanceledException)
    {
    }
  }

  private void OnInlineDeleteConfirm(object? sender, TappedEventArgs e)
  {
    CancelDeleteTimeout();
    if (BindingContext is not SoundItem item)
    {
      return;
    }

    CardShell.AnimateCardRemove(() => CommandTarget?.RemoveSound(item));
  }

  private void OnInlineDeleteCancel(object? sender, TappedEventArgs e)
  {
    CancelDeleteTimeout();
    DeleteConfirmPanel.IsVisible = false;
    ActionBarGrid.AnimateLiquidMorphIn();
  }
}
