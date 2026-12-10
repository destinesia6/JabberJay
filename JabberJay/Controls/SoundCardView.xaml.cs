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

  private SoundItem? _subscribedItem;
  private bool _lastPlayingState;
  private bool? _appliedPlayingState;
  private bool _appliedFavoriteState;
  private AppTheme _appliedTheme = AppTheme.Unspecified;
  private long _appliedPlaybackVersion = -1;
  private bool _hasActiveInlineMode;
  private int _lastSliderVolume = -1;
  private bool _suppressVolumeSync;
  private CancellationTokenSource? _deleteCancelCts;

#if WINDOWS
  private Border _bindKeyBorder = null!;
  private Grid _bindTriggerGrid = null!;
  private PointerHoverBehavior _bindHoverBehavior = null!;
  private Label _bindLabel = null!;
  private BoxView _clearBindDivider = null!;
  private Grid _clearBindGrid = null!;
#endif

  private Grid? _renamePanel;
  private Entry? _inlineRenameEntry;

  private Grid? _volumePanel;
  private Label? _inlineVolumeLabel;
  private Slider? _inlineVolumeSlider;

  private Grid? _deleteConfirmPanel;
  private Border? _inlineDeleteConfirmBorder;

  public MainViewModel? CommandTarget
  {
    get => (MainViewModel?)GetValue(CommandTargetProperty);
    set => SetValue(CommandTargetProperty, value);
  }

  public SoundCardView()
  {
    InitializeComponent();

    Loaded += OnCardLoaded;
    Unloaded += OnCardUnloaded;

#if WINDOWS
    ActionBarGrid.ColumnDefinitions = new ColumnDefinitionCollection(
      new ColumnDefinition(GridLength.Star),
      new ColumnDefinition(GridLength.Auto),
      new ColumnDefinition(GridLength.Auto),
      new ColumnDefinition(GridLength.Auto));
    BuildWindowsBindKeyControl();
#else
    ActionBarGrid.ColumnDefinitions = new ColumnDefinitionCollection(
      new ColumnDefinition(GridLength.Star),
      new ColumnDefinition(GridLength.Star),
      new ColumnDefinition(GridLength.Star));
#endif
  }

#if WINDOWS
  private void BuildWindowsBindKeyControl()
  {
    _bindKeyBorder = new Border
    {
      StrokeThickness = 0,
      StrokeShape = new RoundRectangle { CornerRadius = 8 }
    };
    BindAppThemeColor(_bindKeyBorder, BackgroundColorProperty, "SurfaceControlLight", "SurfaceControlDark");
    Grid.SetColumn(_bindKeyBorder, 0);

    _bindTriggerGrid = new Grid();
    BindAppThemeColor(_bindTriggerGrid, BackgroundColorProperty, "SurfaceControlLight", "SurfaceControlDark");

    _bindHoverBehavior = CreateSurfaceHoverBehavior(_bindKeyBorder);
    _bindTriggerGrid.Behaviors.Add(_bindHoverBehavior);
    TapGestureRecognizer bindTap = new();
    bindTap.Tapped += OnBindKeyTapped;
    _bindTriggerGrid.GestureRecognizers.Add(bindTap);

    _bindLabel = new Label
    {
      ClassId = "BindButton",
      Text = "Bind Key",
      FontFamily = "OpenSansSemibold",
      FontSize = 12,
      LineBreakMode = LineBreakMode.TailTruncation,
      MaxLines = 1,
      Padding = new Thickness(6, 7),
      Margin = Thickness.Zero,
      HorizontalTextAlignment = TextAlignment.Center,
      VerticalTextAlignment = TextAlignment.Center
    };
    BindAppThemeColor(_bindLabel, Label.TextColorProperty, "TextSecondaryLight", "TextSecondaryDark");
    _bindTriggerGrid.Children.Add(_bindLabel);

    _clearBindDivider = new BoxView
    {
      IsVisible = false,
      WidthRequest = 1,
      Margin = new Thickness(0, 5)
    };
    BindAppThemeColor(_clearBindDivider, BoxView.ColorProperty, "BorderStrongLight", "BorderStrongDark");

    _clearBindGrid = new Grid
    {
      IsVisible = false,
      WidthRequest = 26
    };
    BindAppThemeColor(_clearBindGrid, BackgroundColorProperty, "SurfaceControlLight", "SurfaceControlDark");

    PointerHoverBehavior clearHover = CreateHoverBehavior(
      "SurfaceControlLight",
      "SurfaceControlDark",
      GetResourceColor("RemoveButtonHoverColor"),
      GetResourceColor("RemoveButtonPressColor"),
      scaleTarget: _bindKeyBorder);
    _clearBindGrid.Behaviors.Add(clearHover);
    TapGestureRecognizer clearTap = new();
    clearTap.Tapped += OnClearBindTapped;
    _clearBindGrid.GestureRecognizers.Add(clearTap);

    Label clearLabel = new()
    {
      Text = "\u2715",
      FontFamily = "OpenSansSemibold",
      FontSize = 10,
      HorizontalOptions = LayoutOptions.Center,
      VerticalOptions = LayoutOptions.Center
    };
    BindAppThemeColor(clearLabel, Label.TextColorProperty, "TextPrimaryLight", "TextPrimaryDark");
    _clearBindGrid.Children.Add(clearLabel);

    Grid containerGrid = new()
    {
      ColumnSpacing = 0,
      ColumnDefinitions = new ColumnDefinitionCollection(
        new ColumnDefinition(GridLength.Star),
        new ColumnDefinition(GridLength.Auto),
        new ColumnDefinition(GridLength.Auto))
    };
    containerGrid.Add(_bindTriggerGrid, 0, 0);
    containerGrid.Add(_clearBindDivider, 1, 0);
    containerGrid.Add(_clearBindGrid, 2, 0);

    _bindKeyBorder.Content = containerGrid;
    ActionBarGrid.Add(_bindKeyBorder, 0, 0);
  }
#endif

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
    CardShell.AbortAnimation("CardRemove");
    PlayBadge.AbortAnimation("ColorTo");
    PlayBadge.AbortAnimation("ScaleTo");
#if WINDOWS
    _bindTriggerGrid.AbortAnimation("ColorTo");
#endif
    _renamePanel?.AbortAnimation("SubtlePanelIn");
    _volumePanel?.AbortAnimation("SubtlePanelIn");
    _deleteConfirmPanel?.AbortAnimation("SubtlePanelIn");
    ActionBarGrid.AbortAnimation("SubtlePanelIn");
    CancelDeleteTimeout();
  }

  private void OnAppThemeChanged(object? sender, AppThemeChangedEventArgs e)
  {
    ApplyPlayingVisuals(_lastPlayingState, animate: false, force: true);
    UpdateFavoriteVisual(_subscribedItem?.IsFavorite ?? false, force: true);
#if WINDOWS
    if (_subscribedItem != null)
    {
      UpdateBindingState(_subscribedItem, animate: false);
    }
#endif
  }

  protected override void OnBindingContextChanged()
  {
    if (_subscribedItem != null)
    {
      _subscribedItem.PropertyChanged -= OnSoundItemPropertyChanged;
      _subscribedItem = null;
    }

    ResetInlineModes();

    if (Math.Abs(CardShell.Scale - 1.0) > 0.0001)
    {
      CardShell.Scale = 1.0;
    }

    if (Math.Abs(CardShell.Opacity - 1.0) > 0.0001)
    {
      CardShell.Opacity = 1.0;
    }

    base.OnBindingContextChanged();

    _appliedPlaybackVersion = -1;
    if (BindingContext is SoundItem item)
    {
      _subscribedItem = item;
      _subscribedItem.PropertyChanged += OnSoundItemPropertyChanged;
      UpdatePlayingState(item, animate: false);
      UpdateFavoriteVisual(item.IsFavorite);
      UpdateBindingState(item, animate: false);
      SyncPlaybackProgress(item);
    }
    else
    {
      _lastPlayingState = false;
      ApplyPlayingVisuals(false, animate: false);
      UpdateFavoriteVisual(false);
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

    bool canAnimate = IsLoaded && Handler != null;
    if (e.PropertyName is nameof(SoundItem.IsPlaying) or nameof(SoundItem.IsPlayingRemote))
    {
      UpdatePlayingState(_subscribedItem, animate: canAnimate);
      SyncPlaybackProgress(_subscribedItem);
    }
    else if (e.PropertyName == nameof(SoundItem.ActivePlaybackVersion))
    {
      SyncPlaybackProgress(_subscribedItem);
    }
    else if (e.PropertyName == nameof(SoundItem.IsFavorite))
    {
      UpdateFavoriteVisual(_subscribedItem.IsFavorite);
    }
    else if (e.PropertyName is nameof(SoundItem.Binding) or nameof(SoundItem.IsBindingKey) or nameof(SoundItem.HasBinding))
    {
      UpdateBindingState(_subscribedItem, animate: canAnimate && e.PropertyName == nameof(SoundItem.IsBindingKey));
    }
  }

  private void UpdateFavoriteVisual(bool isFavorite, bool force = false)
  {
    if (!force && _appliedFavoriteState == isFavorite)
    {
      return;
    }

    _appliedFavoriteState = isFavorite;
    if (isFavorite)
    {
      FavoriteIconLabel.Text = "\u2605";
      FavoriteIconLabel.TextColor = Color.FromArgb("#F59E0B");
      FavoriteIconLabel.Opacity = 1.0;
    }
    else
    {
      FavoriteIconLabel.Text = "\u2606";
      BindAppThemeColor(FavoriteIconLabel, Label.TextColorProperty, "TextMutedLight", "TextMutedDark");
      FavoriteIconLabel.Opacity = 0.45;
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

  private void UpdateBindingState(SoundItem item, bool animate)
  {
#if WINDOWS
    _bindLabel.Text = item.BindLabelText;
    ToolTipProperties.SetText(
      _bindTriggerGrid,
      item.HasBinding ? HotkeyHelper.FormatDisplay(item.Binding!) : "Click to bind a hotkey or key combination");
    if (item.IsBindingKey)
    {
      _bindLabel.TextColor = Colors.White;
    }
    else
    {
      BindAppThemeColor(_bindLabel, Label.TextColorProperty, "TextSecondaryLight", "TextSecondaryDark");
    }

    bool hasBinding = item.HasBinding;
    _clearBindDivider.IsVisible = hasBinding;
    _clearBindGrid.IsVisible = hasBinding;

    Color? targetColor = item.IsBindingKey
      ? GetResourceColor("BindingHighlightColor")
      : _bindHoverBehavior.EffectiveNormalColor;

    if (targetColor == null)
    {
      return;
    }

    if (animate)
    {
      _bindTriggerGrid.AnimateBackgroundColorTo(targetColor, 140);
    }
    else
    {
      _bindTriggerGrid.BackgroundColor = targetColor;
    }
#endif
  }

  private void ResetInlineModes()
  {
    if (!_hasActiveInlineMode)
    {
      return;
    }

    _hasActiveInlineMode = false;
    CancelDeleteTimeout();

    if (_renamePanel != null)
    {
      _renamePanel.IsVisible = false;
    }

    if (!PlayPanel.IsVisible)
    {
      PlayPanel.IsVisible = true;
    }

    if (_volumePanel != null)
    {
      _volumePanel.IsVisible = false;
    }

    if (_deleteConfirmPanel != null)
    {
      _deleteConfirmPanel.IsVisible = false;
    }

    if (!ActionBarGrid.IsVisible)
    {
      ActionBarGrid.IsVisible = true;
    }
  }

  private Grid EnsureRenamePanel()
  {
    if (_renamePanel != null)
    {
      return _renamePanel;
    }

    bool isWindows = DeviceInfo.Platform == DevicePlatform.WinUI;

    _inlineRenameEntry = new Entry
    {
      StyleId = "GlassEntry",
      Placeholder = "Sound name",
      FontSize = isWindows ? 13 : 12,
      MinimumHeightRequest = 34,
      VerticalOptions = LayoutOptions.Center
    };
    BindAppThemeColor(_inlineRenameEntry, Entry.PlaceholderColorProperty, "TextMutedLight", "TextMutedDark");
    BindAppThemeColor(_inlineRenameEntry, Entry.TextColorProperty, "TextPrimaryLight", "TextPrimaryDark");
    _inlineRenameEntry.Completed += OnInlineRenameSave;

    Border entryBorder = new()
    {
      StrokeShape = new RoundRectangle { CornerRadius = 8 },
      StrokeThickness = 1,
      Padding = new Thickness(10, 0),
      Content = _inlineRenameEntry
    };
    BindAppThemeColor(entryBorder, BackgroundColorProperty, "SurfaceRecessedLight", "SurfaceRecessedDark");
    BindAppThemeBrush(entryBorder, Border.StrokeProperty, "BorderStrongBrushLight", "BorderStrongBrushDark");

    Border saveBorder = new()
    {
      StrokeShape = new RoundRectangle { CornerRadius = 8 },
      StrokeThickness = 0,
      VerticalOptions = LayoutOptions.Center,
      WidthRequest = isWindows ? 34 : -1,
      HeightRequest = isWindows ? 34 : 28
    };
    saveBorder.Behaviors.Add(CreateFixedHoverBehavior("ConfirmButtonColor", "ConfirmButtonHoverColor", "ConfirmButtonPressColor"));
    TapGestureRecognizer saveTap = new();
    saveTap.Tapped += OnInlineRenameSave;
    saveBorder.GestureRecognizers.Add(saveTap);
    saveBorder.Content = new Label
    {
      Text = "\u2713",
      TextColor = Colors.White,
      FontFamily = "OpenSansSemibold",
      FontSize = 14,
      HorizontalOptions = LayoutOptions.Center,
      VerticalOptions = LayoutOptions.Center
    };

    Border cancelBorder = new()
    {
      StrokeShape = new RoundRectangle { CornerRadius = 8 },
      StrokeThickness = 0,
      VerticalOptions = LayoutOptions.Center,
      WidthRequest = isWindows ? 34 : -1,
      HeightRequest = isWindows ? 34 : 28
    };
    cancelBorder.Behaviors.Add(CreateSurfaceHoverBehavior());
    TapGestureRecognizer cancelTap = new();
    cancelTap.Tapped += OnInlineRenameCancel;
    cancelBorder.GestureRecognizers.Add(cancelTap);
    cancelBorder.Content = new Label
    {
      Text = "\u2715",
      FontFamily = "OpenSansSemibold",
      FontSize = 12,
      HorizontalOptions = LayoutOptions.Center,
      VerticalOptions = LayoutOptions.Center
    };

    Grid renamePanel = new()
    {
      IsVisible = false,
      VerticalOptions = LayoutOptions.Center
    };

    if (isWindows)
    {
      renamePanel.Padding = new Thickness(8, 10);
      renamePanel.ColumnSpacing = 5;
      renamePanel.ColumnDefinitions = new ColumnDefinitionCollection(
        new ColumnDefinition(GridLength.Star),
        new ColumnDefinition(GridLength.Auto),
        new ColumnDefinition(GridLength.Auto));
      renamePanel.Add(entryBorder, 0, 0);
      renamePanel.Add(saveBorder, 1, 0);
      renamePanel.Add(cancelBorder, 2, 0);
    }
    else
    {
      renamePanel.Padding = new Thickness(6);
      renamePanel.RowSpacing = 4;
      renamePanel.ColumnSpacing = 4;
      renamePanel.RowDefinitions = new RowDefinitionCollection(
        new RowDefinition(GridLength.Auto),
        new RowDefinition(GridLength.Auto));
      renamePanel.ColumnDefinitions = new ColumnDefinitionCollection(
        new ColumnDefinition(GridLength.Star),
        new ColumnDefinition(GridLength.Star));
      Grid.SetColumnSpan(entryBorder, 2);
      renamePanel.Add(entryBorder, 0, 0);
      renamePanel.Add(saveBorder, 0, 1);
      renamePanel.Add(cancelBorder, 1, 1);
    }

    _renamePanel = renamePanel;
    CardGrid.Add(_renamePanel, 0, 0);
    return _renamePanel;
  }

  private Grid EnsureVolumePanel()
  {
    if (_volumePanel != null)
    {
      return _volumePanel;
    }

    bool isWindows = DeviceInfo.Platform == DevicePlatform.WinUI;

    _inlineVolumeLabel = new Label
    {
      FontFamily = "OpenSansSemibold",
      FontSize = isWindows ? 11.5 : 10.5,
      HorizontalOptions = LayoutOptions.Start,
      VerticalOptions = LayoutOptions.Center,
      Margin = new Thickness(2, 0, 0, 0)
    };
    BindAppThemeColor(_inlineVolumeLabel, Label.TextColorProperty, "TextSecondaryLight", "TextSecondaryDark");

    Border doneBorder = new()
    {
      StrokeShape = new RoundRectangle { CornerRadius = 6 },
      StrokeThickness = 0,
      WidthRequest = 26,
      HeightRequest = 22,
      VerticalOptions = LayoutOptions.Center
    };
    doneBorder.Behaviors.Add(CreateFixedHoverBehavior("ConfirmButtonColor", "ConfirmButtonHoverColor", "ConfirmButtonPressColor"));
    TapGestureRecognizer doneTap = new();
    doneTap.Tapped += OnInlineVolumeDone;
    doneBorder.GestureRecognizers.Add(doneTap);
    doneBorder.Content = new Label
    {
      Text = "\u2713",
      TextColor = Colors.White,
      FontFamily = "OpenSansSemibold",
      FontSize = 11,
      HorizontalOptions = LayoutOptions.Center,
      VerticalOptions = LayoutOptions.Center
    };

    Grid headerGrid = new()
    {
      ColumnDefinitions = new ColumnDefinitionCollection(
        new ColumnDefinition(GridLength.Star),
        new ColumnDefinition(GridLength.Auto))
    };
    headerGrid.Add(_inlineVolumeLabel, 0, 0);
    headerGrid.Add(doneBorder, 1, 0);

    _inlineVolumeSlider = new Slider
    {
      Minimum = 0,
      Maximum = 100,
      HorizontalOptions = LayoutOptions.Fill,
      VerticalOptions = LayoutOptions.Center,
      Margin = new Thickness(0, -2, 0, 0)
    };
    _inlineVolumeSlider.ValueChanged += OnInlineVolumeChanged;
    _inlineVolumeSlider.DragCompleted += OnInlineVolumeDragCompleted;

    Grid volumePanel = new()
    {
      IsVisible = false,
      Padding = isWindows ? new Thickness(10, 6) : new Thickness(6, 5),
      RowSpacing = 2,
      RowDefinitions = new RowDefinitionCollection(
        new RowDefinition(GridLength.Auto),
        new RowDefinition(GridLength.Auto))
    };
    volumePanel.Add(headerGrid, 0, 0);
    volumePanel.Add(_inlineVolumeSlider, 0, 1);

    _volumePanel = volumePanel;
    FooterGrid.Children.Add(_volumePanel);
    return _volumePanel;
  }

  private Grid EnsureDeleteConfirmPanel()
  {
    if (_deleteConfirmPanel != null)
    {
      return _deleteConfirmPanel;
    }

    bool isWindows = DeviceInfo.Platform == DevicePlatform.WinUI;

    Border confirmBorder = new()
    {
      StrokeShape = new RoundRectangle { CornerRadius = 8 },
      StrokeThickness = 0
    };
    confirmBorder.Behaviors.Add(CreateFixedHoverBehavior("DangerConfirmColor", "DangerConfirmHoverColor", "DangerConfirmPressColor", HapticStyle.Confirm));
    TapGestureRecognizer confirmTap = new();
    confirmTap.Tapped += OnInlineDeleteConfirm;
    confirmBorder.GestureRecognizers.Add(confirmTap);
    confirmBorder.Content = new Label
    {
      Text = "Delete",
      TextColor = Colors.White,
      FontFamily = "OpenSansSemibold",
      FontSize = isWindows ? 12 : 10.5,
      Padding = isWindows ? new Thickness(10, 7) : new Thickness(2, 6),
      MaxLines = 1,
      LineBreakMode = LineBreakMode.NoWrap,
      HorizontalTextAlignment = TextAlignment.Center,
      HorizontalOptions = LayoutOptions.Center,
      VerticalOptions = LayoutOptions.Center,
      InputTransparent = true
    };
    _inlineDeleteConfirmBorder = confirmBorder;

    Border cancelBorder = new()
    {
      StrokeShape = new RoundRectangle { CornerRadius = 8 },
      StrokeThickness = 0
    };
    cancelBorder.Behaviors.Add(CreateSurfaceHoverBehavior());
    TapGestureRecognizer cancelTap = new();
    cancelTap.Tapped += OnInlineDeleteCancel;
    cancelBorder.GestureRecognizers.Add(cancelTap);
    cancelBorder.Content = new Label
    {
      Text = "Cancel",
      FontFamily = "OpenSansSemibold",
      FontSize = isWindows ? 12 : 10.5,
      Padding = isWindows ? new Thickness(10, 7) : new Thickness(2, 6),
      MaxLines = 1,
      LineBreakMode = LineBreakMode.NoWrap,
      HorizontalTextAlignment = TextAlignment.Center,
      HorizontalOptions = LayoutOptions.Center,
      VerticalOptions = LayoutOptions.Center,
      InputTransparent = true
    };

    Grid deletePanel = new()
    {
      IsVisible = false,
      Padding = isWindows ? new Thickness(6) : new Thickness(4),
      ColumnSpacing = isWindows ? 5 : 4
    };

    if (isWindows)
    {
      Label promptLabel = new()
      {
        Text = "Remove?",
        FontFamily = "OpenSansSemibold",
        FontSize = 12,
        VerticalOptions = LayoutOptions.Center,
        Margin = new Thickness(6, 0, 0, 0)
      };

      deletePanel.ColumnDefinitions = new ColumnDefinitionCollection(
        new ColumnDefinition(GridLength.Star),
        new ColumnDefinition(GridLength.Auto),
        new ColumnDefinition(GridLength.Auto));
      deletePanel.Add(promptLabel, 0, 0);
      deletePanel.Add(confirmBorder, 1, 0);
      deletePanel.Add(cancelBorder, 2, 0);
    }
    else
    {
      deletePanel.ColumnDefinitions = new ColumnDefinitionCollection(
        new ColumnDefinition(GridLength.Star),
        new ColumnDefinition(GridLength.Star));
      deletePanel.Add(confirmBorder, 0, 0);
      deletePanel.Add(cancelBorder, 1, 0);
    }

    _deleteConfirmPanel = deletePanel;
    FooterGrid.Children.Add(_deleteConfirmPanel);
    return _deleteConfirmPanel;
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

  private static PointerHoverBehavior CreateSurfaceHoverBehavior(VisualElement? scaleTarget = null) =>
    CreateHoverBehavior(
      "SurfaceControlLight",
      "SurfaceControlDark",
      GetResourceColor(Application.Current?.RequestedTheme == AppTheme.Light ? "SurfaceControlHoverLight" : "SurfaceControlHoverDark"),
      GetResourceColor(Application.Current?.RequestedTheme == AppTheme.Light ? "SurfaceControlPressLight" : "SurfaceControlPressDark"),
      scaleTarget,
      hoverKeyLight: "SurfaceControlHoverLight",
      hoverKeyDark: "SurfaceControlHoverDark",
      pressKeyLight: "SurfaceControlPressLight",
      pressKeyDark: "SurfaceControlPressDark");

  private static PointerHoverBehavior CreateFixedHoverBehavior(
    string normalKey,
    string hoverKey,
    string pressKey,
    HapticStyle hapticStyle = HapticStyle.Click) =>
    new()
    {
      NormalColor = GetResourceColor(normalKey),
      HoverColor = GetResourceColor(hoverKey),
      PressColor = GetResourceColor(pressKey),
      HapticStyle = hapticStyle
    };

  private static PointerHoverBehavior CreateHoverBehavior(
    string normalKeyLight,
    string normalKeyDark,
    Color? hoverFallback,
    Color? pressFallback,
    VisualElement? scaleTarget = null,
    string? hoverKeyLight = null,
    string? hoverKeyDark = null,
    string? pressKeyLight = null,
    string? pressKeyDark = null)
  {
    return new PointerHoverBehavior
    {
      NormalColorLight = GetResourceColor(normalKeyLight),
      NormalColorDark = GetResourceColor(normalKeyDark),
      HoverColorLight = hoverKeyLight != null ? GetResourceColor(hoverKeyLight) : hoverFallback,
      HoverColorDark = hoverKeyDark != null ? GetResourceColor(hoverKeyDark) : hoverFallback,
      PressColorLight = pressKeyLight != null ? GetResourceColor(pressKeyLight) : pressFallback,
      PressColorDark = pressKeyDark != null ? GetResourceColor(pressKeyDark) : pressFallback,
      ScaleTarget = scaleTarget
    };
  }

  private static void BindAppThemeColor(BindableObject target, BindableProperty property, string lightKey, string darkKey)
  {
    if (GetResourceColor(lightKey) is Color light && GetResourceColor(darkKey) is Color dark)
    {
      target.SetAppThemeColor(property, light, dark);
    }
  }

  private static void BindAppThemeBrush(BindableObject target, BindableProperty property, string lightKey, string darkKey)
  {
    if (GetResourceBrush(lightKey) is Brush light && GetResourceBrush(darkKey) is Brush dark)
    {
      target.SetAppTheme(property, light, dark);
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

  private void OnFavoriteTapped(object? sender, TappedEventArgs e)
  {
    if (BindingContext is SoundItem item)
    {
      FavoriteIconLabel.AnimateResponsiveTap(0.84, 1.0);
      CommandTarget?.ToggleFavoriteCommand.Execute(item);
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

    _hasActiveInlineMode = true;
    Grid renamePanel = EnsureRenamePanel();
    PlayPanel.IsVisible = false;
    _inlineRenameEntry!.Text = item.DisplayName;
    renamePanel.AnimateLiquidMorphIn();
    _inlineRenameEntry.Focus();
  }

  private async void OnInlineRenameSave(object? sender, EventArgs e)
  {
    if (BindingContext is SoundItem item && _inlineRenameEntry != null)
    {
      string newName = _inlineRenameEntry.Text?.Trim() ?? string.Empty;
      if (!string.IsNullOrEmpty(newName) && !string.Equals(newName, item.DisplayName, StringComparison.Ordinal))
      {
        try
        {
          if (CommandTarget != null)
          {
            await CommandTarget.RenameSoundAsync(item, newName);
          }
        }
        catch (Exception ex)
        {
          CommandTarget?.ReportError("Rename Error", ex.Message);
        }
      }
    }

    if (_renamePanel != null)
    {
      _renamePanel.IsVisible = false;
    }

    PlayPanel.AnimateLiquidMorphIn();
  }

  private void OnInlineRenameCancel(object? sender, TappedEventArgs e)
  {
    if (_renamePanel != null)
    {
      _renamePanel.IsVisible = false;
    }

    PlayPanel.AnimateLiquidMorphIn();
  }

  private void OnSetVolumeTapped(object? sender, TappedEventArgs e)
  {
    if (BindingContext is not SoundItem item)
    {
      return;
    }

    _hasActiveInlineMode = true;
    CancelDeleteTimeout();
    if (_deleteConfirmPanel != null)
    {
      _deleteConfirmPanel.IsVisible = false;
    }

    ActionBarGrid.IsVisible = false;
    Grid volumePanel = EnsureVolumePanel();

    _suppressVolumeSync = true;
    try
    {
      int clamped = Math.Clamp(item.Volume, 0, 100);
      _lastSliderVolume = clamped;
      _inlineVolumeSlider!.Value = clamped;
      _inlineVolumeLabel!.Text = SoundItem.GetVolumeLabel(clamped);
    }
    finally
    {
      _suppressVolumeSync = false;
    }

    volumePanel.AnimateLiquidMorphIn();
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
    if (_inlineVolumeLabel != null)
    {
      _inlineVolumeLabel.Text = SoundItem.GetVolumeLabel(rounded);
    }

    if (BindingContext is SoundItem item)
    {
      item.Volume = rounded;
    }
  }

  private void OnInlineVolumeDragCompleted(object? sender, EventArgs e)
  {
    if (BindingContext is SoundItem item && _inlineVolumeSlider != null)
    {
      int rounded = Math.Clamp((int)Math.Round(_inlineVolumeSlider.Value), 0, 100);
      CommandTarget?.SetSoundVolume(item, rounded);
    }
  }

  private void OnInlineVolumeDone(object? sender, TappedEventArgs e)
  {
    if (BindingContext is SoundItem item && _inlineVolumeSlider != null)
    {
      int rounded = Math.Clamp((int)Math.Round(_inlineVolumeSlider.Value), 0, 100);
      CommandTarget?.SetSoundVolume(item, rounded);
    }

    if (_volumePanel != null)
    {
      _volumePanel.IsVisible = false;
    }

    ActionBarGrid.AnimateLiquidMorphIn();
  }

  private void OnRemoveTapped(object? sender, TappedEventArgs e)
  {
    _hasActiveInlineMode = true;
    CancelDeleteTimeout();
    if (_volumePanel != null)
    {
      _volumePanel.IsVisible = false;
    }

    ActionBarGrid.IsVisible = false;
    Grid deleteConfirmPanel = EnsureDeleteConfirmPanel();
    deleteConfirmPanel.AnimateLiquidMorphIn();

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
        if (!token.IsCancellationRequested && _deleteConfirmPanel is { IsVisible: true })
        {
          _deleteConfirmPanel.IsVisible = false;
          if (IsLoaded && Handler != null)
          {
            ActionBarGrid.AnimateLiquidMorphIn();
          }
          else
          {
            ActionBarGrid.Opacity = 1;
            ActionBarGrid.Scale = 1.0;
            ActionBarGrid.TranslationY = 0;
            ActionBarGrid.IsVisible = true;
          }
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

    _appliedPlaybackVersion = -1;
    PlaybackProgressBar.StopPlaybackProgress(DurationLabel);
    if (PlayingDot.IsVisible || PlayingDot.AnimationIsRunning("PlayingPulse"))
    {
      PlayingDot.StopPlayingPulseImmediate();
    }

    PlayBadge.AbortAnimation("ColorTo");
    PlayBadge.AbortAnimation("ScaleTo");
    _inlineDeleteConfirmBorder?.AbortAnimation("ColorTo");
    _inlineDeleteConfirmBorder?.AbortAnimation("ScaleTo");
    CardShell.AnimateCardRemove(() =>
    {
      try
      {
        CommandTarget?.RemoveSound(item);
      }
      catch (Exception ex)
      {
        CommandTarget?.ReportError("Delete Error", ex.Message);
      }
    });
  }

  private void OnInlineDeleteCancel(object? sender, TappedEventArgs e)
  {
    CancelDeleteTimeout();
    if (_deleteConfirmPanel != null)
    {
      _deleteConfirmPanel.IsVisible = false;
    }

    ActionBarGrid.AnimateLiquidMorphIn();
  }
}
