using JabberJay.Helpers;

namespace JabberJay.Controls;

public partial class CompactToggleSwitch : ContentView
{
  private const string ThumbAnimationName = "ToggleThumb";

  public static readonly BindableProperty IsToggledProperty =
    BindableProperty.Create(
      nameof(IsToggled),
      typeof(bool),
      typeof(CompactToggleSwitch),
      false,
      BindingMode.TwoWay,
      propertyChanged: OnIsToggledChanged);

  private bool _isLoaded;

  public bool IsToggled
  {
    get => (bool)GetValue(IsToggledProperty);
    set => SetValue(IsToggledProperty, value);
  }

  public CompactToggleSwitch()
  {
    InitializeComponent();

    Loaded += OnControlLoaded;
    Unloaded += OnControlUnloaded;
    UpdateVisualState(animate: false);
  }

  private static void OnIsToggledChanged(BindableObject bindable, object oldValue, object newValue)
  {
    if (bindable is CompactToggleSwitch toggle)
    {
      toggle.UpdateVisualState(animate: toggle._isLoaded);
    }
  }

  private void OnControlLoaded(object? sender, EventArgs e)
  {
    _isLoaded = true;
    if (Application.Current != null)
    {
      Application.Current.RequestedThemeChanged -= OnAppThemeChanged;
      Application.Current.RequestedThemeChanged += OnAppThemeChanged;
    }

    UpdateVisualState(animate: false);
  }

  private void OnControlUnloaded(object? sender, EventArgs e)
  {
    _isLoaded = false;
    Thumb.AbortAnimation(ThumbAnimationName);
    TrackBorder.AbortAnimation("ColorTo");
    TrackBorder.AbortAnimation("ScaleTo");
    if (Application.Current != null)
    {
      Application.Current.RequestedThemeChanged -= OnAppThemeChanged;
    }
  }

  private void OnAppThemeChanged(object? sender, AppThemeChangedEventArgs e)
  {
    UpdateVisualState(animate: false);
  }

  private void OnTapped(object? sender, TappedEventArgs e)
  {
    HapticsHelper.Trigger(HapticStyle.Click, this);
    TrackBorder.AnimateResponsiveTap(0.95, 1.0);
    IsToggled = !IsToggled;
  }

  private void UpdateVisualState(bool animate)
  {
    double targetX = IsToggled ? 20.0 : 2.0;
    bool isLight = Application.Current?.RequestedTheme == AppTheme.Light;

    Color? targetColor = IsToggled
      ? GetResourceColor("AccentButtonColor")
      : GetResourceColor(isLight ? "SurfaceControlLight" : "SurfaceControlDark");

    Brush? targetStroke = IsToggled
      ? GetResourceBrush("AccentStrokeBrush")
      : GetResourceBrush(isLight ? "BorderStrongBrushLight" : "BorderStrongBrushDark");

    if (targetStroke != null)
    {
      TrackBorder.Stroke = targetStroke;
    }

    Thumb.AbortAnimation(ThumbAnimationName);
    if (animate && _isLoaded)
    {
      double fromX = Thumb.TranslationX;
      double delta = targetX - fromX;
      if (Math.Abs(delta) > 0.01)
      {
        new Animation(t => Thumb.TranslationX = fromX + delta * t)
          .Commit(Thumb, ThumbAnimationName, length: 130, easing: Easing.CubicOut);
      }
      else
      {
        Thumb.TranslationX = targetX;
      }

      if (targetColor != null)
      {
        TrackBorder.AnimateBackgroundColorTo(targetColor, 130, Easing.CubicOut);
      }
    }
    else
    {
      Thumb.TranslationX = targetX;
      if (targetColor != null)
      {
        TrackBorder.AbortAnimation("ColorTo");
        TrackBorder.BackgroundColor = targetColor;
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
}
