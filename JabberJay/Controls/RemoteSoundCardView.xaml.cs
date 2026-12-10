using System.ComponentModel;
using JabberJay.Helpers;
using JabberJay.Models;
using JabberJay.ViewModels;

namespace JabberJay.Controls;

public partial class RemoteSoundCardView : ContentView
{
  public static readonly BindableProperty CommandTargetProperty =
    BindableProperty.Create(nameof(CommandTarget), typeof(MainViewModel), typeof(RemoteSoundCardView));

  private SoundItem? _subscribedItem;
  private bool _lastPlayingState;
  private bool? _appliedPlayingState;
  private AppTheme _appliedTheme = AppTheme.Unspecified;
  private long _appliedPlaybackVersion = -1;

  public MainViewModel? CommandTarget
  {
    get => (MainViewModel?)GetValue(CommandTargetProperty);
    set => SetValue(CommandTargetProperty, value);
  }

  public RemoteSoundCardView()
  {
    InitializeComponent();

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
    SyncPlaybackProgress(_subscribedItem, force: true);
  }

  private void OnCardUnloaded(object? sender, EventArgs e)
  {
    if (Application.Current != null)
    {
      Application.Current.RequestedThemeChanged -= OnAppThemeChanged;
    }

    _appliedPlaybackVersion = -1;
    PlaybackProgressBar.StopPlaybackProgress(DurationLabel);

    if (PlayingDot.IsVisible || PlayingDot.AnimationIsRunning("PlayingPulse"))
    {
      PlayingDot.StopPlayingPulseImmediate();
    }

    CardShell.AbortAnimation("ScaleTo");
    PlayBadge.AbortAnimation("ColorTo");
    PlayBadge.AbortAnimation("ScaleTo");
  }

  private void OnAppThemeChanged(object? sender, AppThemeChangedEventArgs e)
  {
    ApplyPlayingVisuals(_lastPlayingState, animate: false, force: true);
  }

  protected override void OnBindingContextChanged()
  {
    if (_subscribedItem != null)
    {
      _subscribedItem.PropertyChanged -= OnSoundItemPropertyChanged;
      _subscribedItem = null;
    }

    if (Math.Abs(CardShell.Scale - 1.0) > 0.0001)
    {
      CardShell.Scale = 1.0;
    }

    base.OnBindingContextChanged();

    _appliedPlaybackVersion = -1;
    if (BindingContext is SoundItem item)
    {
      _subscribedItem = item;
      _subscribedItem.PropertyChanged += OnSoundItemPropertyChanged;
      UpdatePlayingState(item, animate: false);
      SyncPlaybackProgress(item);
    }
    else
    {
      _lastPlayingState = false;
      ApplyPlayingVisuals(false, animate: false);
      SyncPlaybackProgress(null);
    }
  }

  private void OnSoundItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
  {
    if (!MainThread.IsMainThread)
    {
      MainThread.BeginInvokeOnMainThread(() => OnSoundItemPropertyChanged(sender, e));
      return;
    }

    if (_subscribedItem == null)
    {
      return;
    }

    if (e.PropertyName is nameof(SoundItem.IsPlaying) or nameof(SoundItem.IsPlayingRemote))
    {
      UpdatePlayingState(_subscribedItem, animate: IsLoaded && Handler != null);
      SyncPlaybackProgress(_subscribedItem);
    }
    else if (e.PropertyName == nameof(SoundItem.ActivePlaybackVersion))
    {
      SyncPlaybackProgress(_subscribedItem);
    }
  }

  private void SyncPlaybackProgress(SoundItem? item, bool force = false)
  {
    if (item == null ||
        (!item.IsPlaying && !item.IsPlayingRemote) ||
        item.ActivePlaybackDuration <= TimeSpan.Zero ||
        item.ActivePlaybackStartTicks <= 0)
    {
      _appliedPlaybackVersion = -1;
      PlaybackProgressBar.StopPlaybackProgress(DurationLabel);
      return;
    }

    if (!force && _appliedPlaybackVersion == item.ActivePlaybackVersion)
    {
      return;
    }

    _appliedPlaybackVersion = item.ActivePlaybackVersion;
    PlaybackProgressBar.StartPlaybackProgress(DurationLabel, item.ActivePlaybackDuration, item.ActivePlaybackStartTicks);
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

  private void ApplyPlayingVisuals(bool isPlaying, bool animate, bool force = false)
  {
    AppTheme currentTheme = Application.Current?.RequestedTheme ?? AppTheme.Unspecified;
    if (!force && !animate && _appliedPlayingState == isPlaying && _appliedTheme == currentTheme)
    {
      return;
    }

    _appliedPlayingState = isPlaying;
    _appliedTheme = currentTheme;

    if (isPlaying || PlayingDot.IsVisible || PlayingDot.AnimationIsRunning("PlayingPulse"))
    {
      PlayingDot.AnimatePlayingPulse(isPlaying);
    }

    bool isLight = currentTheme == AppTheme.Light;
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
