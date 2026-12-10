using System.Collections.Specialized;

namespace JabberJay.Helpers;

public class PointerHoverBehavior : Behavior<View>
{
  public static readonly BindableProperty NormalColorProperty =
    BindableProperty.Create(nameof(NormalColor), typeof(Color), typeof(PointerHoverBehavior), null, propertyChanged: OnThemeColorChanged);

  public static readonly BindableProperty NormalColorLightProperty =
    BindableProperty.Create(nameof(NormalColorLight), typeof(Color), typeof(PointerHoverBehavior), null, propertyChanged: OnThemeColorChanged);

  public static readonly BindableProperty NormalColorDarkProperty =
    BindableProperty.Create(nameof(NormalColorDark), typeof(Color), typeof(PointerHoverBehavior), null, propertyChanged: OnThemeColorChanged);

  public static readonly BindableProperty HoverColorProperty =
    BindableProperty.Create(nameof(HoverColor), typeof(Color), typeof(PointerHoverBehavior));

  public static readonly BindableProperty HoverColorLightProperty =
    BindableProperty.Create(nameof(HoverColorLight), typeof(Color), typeof(PointerHoverBehavior));

  public static readonly BindableProperty HoverColorDarkProperty =
    BindableProperty.Create(nameof(HoverColorDark), typeof(Color), typeof(PointerHoverBehavior));

  public static readonly BindableProperty PressColorProperty =
    BindableProperty.Create(nameof(PressColor), typeof(Color), typeof(PointerHoverBehavior));

  public static readonly BindableProperty PressColorLightProperty =
    BindableProperty.Create(nameof(PressColorLight), typeof(Color), typeof(PointerHoverBehavior));

  public static readonly BindableProperty PressColorDarkProperty =
    BindableProperty.Create(nameof(PressColorDark), typeof(Color), typeof(PointerHoverBehavior));

  public static readonly BindableProperty AnimationSpeedProperty =
    BindableProperty.Create(nameof(AnimationSpeed), typeof(uint), typeof(PointerHoverBehavior), 160u);

  public static readonly BindableProperty EnableScaleEffectProperty =
    BindableProperty.Create(nameof(EnableScaleEffect), typeof(bool), typeof(PointerHoverBehavior), true);

  public static readonly BindableProperty HoverScaleProperty =
    BindableProperty.Create(nameof(HoverScale), typeof(double), typeof(PointerHoverBehavior), 1.0);

  public static readonly BindableProperty PressScaleProperty =
    BindableProperty.Create(nameof(PressScale), typeof(double), typeof(PointerHoverBehavior), 0.972);

  public static readonly BindableProperty ScaleTargetProperty =
    BindableProperty.Create(nameof(ScaleTarget), typeof(VisualElement), typeof(PointerHoverBehavior));

  public static readonly BindableProperty HapticStyleProperty =
    BindableProperty.Create(nameof(HapticStyle), typeof(HapticStyle), typeof(PointerHoverBehavior), HapticStyle.Click);

  private readonly List<TapGestureRecognizer> _subscribedTaps = [];
  private View? _attachedView;
  private INotifyCollectionChanged? _gestureCollection;
#if !ANDROID
  private PointerGestureRecognizer? _gestureRecognizer;
  private bool _isPointerOver;
  private bool _isPressed;
  private Point? _pressOrigin;
  private long _lastPointerReleaseTicks;
#endif

  public Color? NormalColor
  {
    get => (Color?)GetValue(NormalColorProperty);
    set => SetValue(NormalColorProperty, value);
  }

  public Color? NormalColorLight
  {
    get => (Color?)GetValue(NormalColorLightProperty);
    set => SetValue(NormalColorLightProperty, value);
  }

  public Color? NormalColorDark
  {
    get => (Color?)GetValue(NormalColorDarkProperty);
    set => SetValue(NormalColorDarkProperty, value);
  }

  public Color? HoverColor
  {
    get => (Color?)GetValue(HoverColorProperty);
    set => SetValue(HoverColorProperty, value);
  }

  public Color? HoverColorLight
  {
    get => (Color?)GetValue(HoverColorLightProperty);
    set => SetValue(HoverColorLightProperty, value);
  }

  public Color? HoverColorDark
  {
    get => (Color?)GetValue(HoverColorDarkProperty);
    set => SetValue(HoverColorDarkProperty, value);
  }

  public Color? PressColor
  {
    get => (Color?)GetValue(PressColorProperty);
    set => SetValue(PressColorProperty, value);
  }

  public Color? PressColorLight
  {
    get => (Color?)GetValue(PressColorLightProperty);
    set => SetValue(PressColorLightProperty, value);
  }

  public Color? PressColorDark
  {
    get => (Color?)GetValue(PressColorDarkProperty);
    set => SetValue(PressColorDarkProperty, value);
  }

  public uint AnimationSpeed
  {
    get => (uint)GetValue(AnimationSpeedProperty);
    set => SetValue(AnimationSpeedProperty, value);
  }

  public bool EnableScaleEffect
  {
    get => (bool)GetValue(EnableScaleEffectProperty);
    set => SetValue(EnableScaleEffectProperty, value);
  }

  public double HoverScale
  {
    get => (double)GetValue(HoverScaleProperty);
    set => SetValue(HoverScaleProperty, value);
  }

  public double PressScale
  {
    get => (double)GetValue(PressScaleProperty);
    set => SetValue(PressScaleProperty, value);
  }

  public VisualElement? ScaleTarget
  {
    get => (VisualElement?)GetValue(ScaleTargetProperty);
    set => SetValue(ScaleTargetProperty, value);
  }

  public HapticStyle HapticStyle
  {
    get => (HapticStyle)GetValue(HapticStyleProperty);
    set => SetValue(HapticStyleProperty, value);
  }

  internal Color? EffectiveNormalColor =>
    ResolveThemedColor(NormalColorLight, NormalColorDark, NormalColor);

  internal Color? EffectiveHoverColor =>
    ResolveThemedColor(HoverColorLight, HoverColorDark, HoverColor);

  internal Color? EffectivePressColor =>
    ResolveThemedColor(PressColorLight, PressColorDark, PressColor);

  private VisualElement? TargetElement => ScaleTarget ?? _attachedView;

  private static Color? ResolveThemedColor(Color? light, Color? dark, Color? fallback)
  {
    bool isLight = Application.Current?.RequestedTheme == AppTheme.Light;
    return (isLight ? light : dark) ?? fallback;
  }

  private static bool IsViewLive(VisualElement? view) =>
    view is { Handler: not null, Window: not null, IsVisible: true };

#if !ANDROID
  private static Point? TryGetPosition(PointerEventArgs e, View view)
  {
    try
    {
      return e.GetPosition(view);
    }
    catch
    {
      return null;
    }
  }
#endif

  private static void OnThemeColorChanged(BindableObject bindable, object oldValue, object newValue)
  {
    if (bindable is PointerHoverBehavior behavior)
    {
      behavior.ApplyEffectiveNormalColor();
    }
  }

  private void ApplyEffectiveNormalColor()
  {
    if (_attachedView == null)
    {
      return;
    }

    if (EffectiveNormalColor is Color color)
    {
      _attachedView.AbortAnimation("ColorTo");
      _attachedView.BackgroundColor = color;
    }
  }

  protected override void OnAttachedTo(View bindable)
  {
    base.OnAttachedTo(bindable);
    _attachedView = bindable;
    bindable.Loaded += OnAttachedViewLoaded;
    bindable.Unloaded += OnAttachedViewUnloaded;

    if (Application.Current != null)
    {
      Application.Current.RequestedThemeChanged -= OnAppThemeChanged;
      Application.Current.RequestedThemeChanged += OnAppThemeChanged;
    }

    ApplyEffectiveNormalColor();

#if !ANDROID
    _gestureRecognizer = new PointerGestureRecognizer();
    _gestureRecognizer.PointerEntered += OnPointerEntered;
    _gestureRecognizer.PointerExited += OnPointerExited;
    _gestureRecognizer.PointerMoved += OnPointerMoved;
    _gestureRecognizer.PointerPressed += OnPointerPressed;
    _gestureRecognizer.PointerReleased += OnPointerReleased;
    bindable.GestureRecognizers.Add(_gestureRecognizer);
#endif

    SyncTapRecognizers(bindable);
    if (bindable.GestureRecognizers is INotifyCollectionChanged ncc)
    {
      _gestureCollection = ncc;
      _gestureCollection.CollectionChanged += OnGestureRecognizersChanged;
    }
  }

  private void OnAttachedViewLoaded(object? sender, EventArgs e)
  {
    ApplyEffectiveNormalColor();
  }

  private void OnAppThemeChanged(object? sender, AppThemeChangedEventArgs e)
  {
    ApplyEffectiveNormalColor();
  }

  private void OnAttachedViewUnloaded(object? sender, EventArgs e)
  {
#if !ANDROID
    _isPointerOver = false;
    _isPressed = false;
    _pressOrigin = null;
#endif

    if (_attachedView != null)
    {
      _attachedView.AbortAnimation("ColorTo");
    }

    if (TargetElement is VisualElement target)
    {
      target.AbortAnimation("ScaleTo");
      if (Math.Abs(target.Scale - 1.0) > 0.0001)
      {
        target.Scale = 1.0;
      }
    }
  }

  protected override void OnDetachingFrom(View bindable)
  {
    bindable.Loaded -= OnAttachedViewLoaded;
    bindable.Unloaded -= OnAttachedViewUnloaded;
    if (Application.Current != null)
    {
      Application.Current.RequestedThemeChanged -= OnAppThemeChanged;
    }

#if !ANDROID
    _isPointerOver = false;
    _isPressed = false;
    _pressOrigin = null;
#endif

    if (_gestureCollection != null)
    {
      _gestureCollection.CollectionChanged -= OnGestureRecognizersChanged;
      _gestureCollection = null;
    }

    ClearTapRecognizers();

    bindable.AbortAnimation("ColorTo");
    VisualElement? target = TargetElement;
    if (target != null)
    {
      target.AbortAnimation("ScaleTo");
      if (Math.Abs(target.Scale - 1.0) > 0.0001)
      {
        target.Scale = 1.0;
      }
    }

#if !ANDROID
    if (_gestureRecognizer != null)
    {
      _gestureRecognizer.PointerEntered -= OnPointerEntered;
      _gestureRecognizer.PointerExited -= OnPointerExited;
      _gestureRecognizer.PointerMoved -= OnPointerMoved;
      _gestureRecognizer.PointerPressed -= OnPointerPressed;
      _gestureRecognizer.PointerReleased -= OnPointerReleased;
      bindable.GestureRecognizers.Remove(_gestureRecognizer);
      _gestureRecognizer = null;
    }
#endif

    _attachedView = null;
    base.OnDetachingFrom(bindable);
  }

  private void SyncTapRecognizers(View view)
  {
    foreach (IGestureRecognizer recognizer in view.GestureRecognizers)
    {
      if (recognizer is TapGestureRecognizer tap && !_subscribedTaps.Contains(tap))
      {
        tap.Tapped += OnTapTriggered;
        _subscribedTaps.Add(tap);
      }
    }
  }

  private void ClearTapRecognizers()
  {
    foreach (TapGestureRecognizer tap in _subscribedTaps)
    {
      tap.Tapped -= OnTapTriggered;
    }

    _subscribedTaps.Clear();
  }

  private void OnGestureRecognizersChanged(object? sender, NotifyCollectionChangedEventArgs e)
  {
    if (_attachedView == null)
    {
      return;
    }

    if (e.Action == NotifyCollectionChangedAction.Reset)
    {
      ClearTapRecognizers();
      SyncTapRecognizers(_attachedView);
      return;
    }

    if (e.OldItems != null)
    {
      foreach (object item in e.OldItems)
      {
        if (item is TapGestureRecognizer tap && _subscribedTaps.Remove(tap))
        {
          tap.Tapped -= OnTapTriggered;
        }
      }
    }

    if (e.NewItems != null)
    {
      foreach (object item in e.NewItems)
      {
        if (item is TapGestureRecognizer tap && !_subscribedTaps.Contains(tap))
        {
          tap.Tapped += OnTapTriggered;
          _subscribedTaps.Add(tap);
        }
      }
    }
  }

  private void OnTapTriggered(object? sender, TappedEventArgs e)
  {
    if (_attachedView == null || !IsViewLive(_attachedView))
    {
      return;
    }

#if !ANDROID
    if (Environment.TickCount64 - _lastPointerReleaseTicks < 120)
    {
      return;
    }

    bool isPointerOver = _isPointerOver;
#else
    const bool isPointerOver = false;
#endif

    HapticsHelper.Trigger(HapticStyle, _attachedView);

    Color? pressColor = EffectivePressColor;
    Color? restColor = isPointerOver ? (EffectiveHoverColor ?? EffectiveNormalColor) : EffectiveNormalColor;
    if (pressColor != null && restColor != null)
    {
      _attachedView.AnimateBackgroundColorPulse(pressColor, restColor, 90, 210);
    }

    if (EnableScaleEffect && TargetElement is VisualElement target && IsViewLive(target))
    {
      double restScale = isPointerOver ? HoverScale : 1.0;
      target.AnimateResponsiveTap(PressScale, restScale);
    }
  }

#if !ANDROID
  private void OnPointerEntered(object? sender, PointerEventArgs e)
  {
    if (_attachedView == null || !IsViewLive(_attachedView)) return;

    _isPointerOver = true;

    Color? hoverColor = EffectiveHoverColor;
    if (hoverColor != null)
    {
      _attachedView.AnimateBackgroundColorTo(hoverColor, AnimationSpeed, Easing.CubicOut);
    }

    if (EnableScaleEffect && Math.Abs(HoverScale - 1.0) > 0.001 && TargetElement is VisualElement target && IsViewLive(target))
    {
      target.AnimateScaleTo(HoverScale, 120, Easing.CubicOut);
    }
  }

  private void OnPointerExited(object? sender, PointerEventArgs e)
  {
    _isPointerOver = false;
    _isPressed = false;
    _pressOrigin = null;

    if (_attachedView == null || !IsViewLive(_attachedView)) return;

    Color? normalColor = EffectiveNormalColor;
    if (normalColor != null)
    {
      _attachedView.AnimateBackgroundColorTo(normalColor, AnimationSpeed, Easing.CubicOut);
    }

    if (EnableScaleEffect && TargetElement is VisualElement target && IsViewLive(target))
    {
      target.AnimateScaleTo(1.0, 180, Easing.CubicOut);
    }
  }

  private void OnPointerPressed(object? sender, PointerEventArgs e)
  {
    if (_attachedView == null || !IsViewLive(_attachedView)) return;

    _isPressed = true;
    _pressOrigin = TryGetPosition(e, _attachedView);

    Color? pressColor = EffectivePressColor;
    if (pressColor != null)
    {
      _attachedView.AnimateBackgroundColorTo(pressColor, 90, Easing.CubicOut);
    }

    if (EnableScaleEffect && TargetElement is VisualElement target && IsViewLive(target))
    {
      target.AnimateScaleTo(PressScale, 110, Easing.CubicOut);
    }
  }

  private void OnPointerMoved(object? sender, PointerEventArgs e)
  {
    if (_attachedView == null || !_isPressed || !IsViewLive(_attachedView) || _pressOrigin is not Point origin)
    {
      return;
    }

    Point? current = TryGetPosition(e, _attachedView);
    if (current is null)
    {
      return;
    }

    if (Math.Abs(current.Value.X - origin.X) > 18 || Math.Abs(current.Value.Y - origin.Y) > 18)
    {
      _isPressed = false;
      _pressOrigin = null;

      Color? targetColor = _isPointerOver ? (EffectiveHoverColor ?? EffectiveNormalColor) : EffectiveNormalColor;
      if (targetColor != null)
      {
        _attachedView.AnimateBackgroundColorTo(targetColor, 180, Easing.CubicOut);
      }

      if (EnableScaleEffect && TargetElement is VisualElement target && IsViewLive(target))
      {
        double restScale = _isPointerOver ? HoverScale : 1.0;
        target.AnimateScaleTo(restScale, 180, Easing.CubicOut);
      }
    }
  }

  private void OnPointerReleased(object? sender, PointerEventArgs e)
  {
    bool wasPressed = _isPressed;
    _isPressed = false;
    _pressOrigin = null;

    if (_attachedView == null || !IsViewLive(_attachedView)) return;

    if (wasPressed)
    {
      _lastPointerReleaseTicks = Environment.TickCount64;
      HapticsHelper.Trigger(HapticStyle, _attachedView);
    }

    Color? targetColor = _isPointerOver ? (EffectiveHoverColor ?? EffectiveNormalColor) : EffectiveNormalColor;
    if (targetColor != null)
    {
      _attachedView.AnimateBackgroundColorTo(targetColor, 210, Easing.CubicOut);
    }

    if (EnableScaleEffect && TargetElement is VisualElement target && IsViewLive(target))
    {
      double restScale = _isPointerOver ? HoverScale : 1.0;
      if (wasPressed && target.Scale > PressScale + 0.012)
      {
        target.AnimateResponsiveTap(PressScale, restScale);
      }
      else
      {
        target.AnimateScaleTo(restScale, 220, Easing.CubicOut);
      }
    }
  }
#endif
}
