using System.ComponentModel;
using JabberJay.Helpers;
using JabberJay.Models;
using JabberJay.ViewModels;

namespace JabberJay.Controls;

public partial class RemoteSoundCardView : ContentView
{
  public static readonly BindableProperty CommandTargetProperty =
    BindableProperty.Create(nameof(CommandTarget), typeof(MainViewModel), typeof(RemoteSoundCardView));

  public static readonly BindableProperty CardWidthProperty =
    BindableProperty.Create(nameof(CardWidth), typeof(double), typeof(RemoteSoundCardView), 150.0, propertyChanged: OnCardWidthChanged);

  private SoundItem? _subscribedItem;
  private bool _lastPlayingState;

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
    if (bindable is RemoteSoundCardView card && newValue is double width && width > 0)
    {
      card.CardShell.WidthRequest = width;
    }
  }

  public RemoteSoundCardView()
  {
    InitializeComponent();
    CardShell.WidthRequest = CardWidth;

    Loaded += OnCardLoaded;
    Unloaded += OnCardUnloaded;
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

    base.OnBindingContextChanged();

    if (BindingContext is SoundItem item)
    {
      _subscribedItem = item;
      _subscribedItem.PropertyChanged += OnSoundItemPropertyChanged;
      UpdatePlayingState(item, animate: false);
    }
    else
    {
      _lastPlayingState = false;
      ApplyPlayingVisuals(false, animate: false);
    }
  }

  private void OnSoundItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
  {
    if (_subscribedItem != null &&
        e.PropertyName is nameof(SoundItem.IsPlaying) or nameof(SoundItem.IsPlayingRemote))
    {
      UpdatePlayingState(_subscribedItem, animate: true);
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
}
