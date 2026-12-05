namespace JabberJay.Helpers;

public class PointerHoverBehavior : Behavior<View>
{
  public static readonly BindableProperty NormalColorProperty =
    BindableProperty.Create(nameof(NormalColor), typeof(Color), typeof(PointerHoverBehavior), null, propertyChanged: OnNormalColorChanged);

  public static readonly BindableProperty HoverColorProperty =
    BindableProperty.Create(nameof(HoverColor), typeof(Color), typeof(PointerHoverBehavior));

  public static readonly BindableProperty PressColorProperty =
    BindableProperty.Create(nameof(PressColor), typeof(Color), typeof(PointerHoverBehavior));

  public static readonly BindableProperty AnimationSpeedProperty =
    BindableProperty.Create(nameof(AnimationSpeed), typeof(uint), typeof(PointerHoverBehavior), 125u);

  private View? _attachedView;
  private PointerGestureRecognizer? _gestureRecognizer;

  public Color? NormalColor
  {
    get => (Color?)GetValue(NormalColorProperty);
    set => SetValue(NormalColorProperty, value);
  }

  public Color? HoverColor
  {
    get => (Color?)GetValue(HoverColorProperty);
    set => SetValue(HoverColorProperty, value);
  }

  public Color? PressColor
  {
    get => (Color?)GetValue(PressColorProperty);
    set => SetValue(PressColorProperty, value);
  }

  public uint AnimationSpeed
  {
    get => (uint)GetValue(AnimationSpeedProperty);
    set => SetValue(AnimationSpeedProperty, value);
  }

  private static void OnNormalColorChanged(BindableObject bindable, object oldValue, object newValue)
  {
    if (bindable is PointerHoverBehavior behavior && behavior._attachedView != null && newValue is Color color)
    {
      behavior._attachedView.BackgroundColor = color;
    }
  }

  protected override void OnAttachedTo(View bindable)
  {
    base.OnAttachedTo(bindable);
    _attachedView = bindable;

    if (NormalColor != null)
    {
      bindable.BackgroundColor = NormalColor;
    }

    _gestureRecognizer = new PointerGestureRecognizer();
    _gestureRecognizer.PointerEntered += OnPointerEntered;
    _gestureRecognizer.PointerExited += OnPointerExited;
    _gestureRecognizer.PointerPressed += OnPointerPressed;
    _gestureRecognizer.PointerReleased += OnPointerReleased;
    bindable.GestureRecognizers.Add(_gestureRecognizer);
  }

  protected override void OnDetachingFrom(View bindable)
  {
    if (_gestureRecognizer != null)
    {
      _gestureRecognizer.PointerEntered -= OnPointerEntered;
      _gestureRecognizer.PointerExited -= OnPointerExited;
      _gestureRecognizer.PointerPressed -= OnPointerPressed;
      _gestureRecognizer.PointerReleased -= OnPointerReleased;
      bindable.GestureRecognizers.Remove(_gestureRecognizer);
      _gestureRecognizer = null;
    }

    _attachedView = null;
    base.OnDetachingFrom(bindable);
  }

  private async void OnPointerEntered(object? sender, PointerEventArgs e)
  {
    if (_attachedView != null && HoverColor != null)
    {
      await _attachedView.ColorTo(HoverColor, AnimationSpeed);
    }
  }

  private async void OnPointerExited(object? sender, PointerEventArgs e)
  {
    if (_attachedView != null && NormalColor != null)
    {
      await _attachedView.ColorTo(NormalColor, AnimationSpeed);
    }
  }

  private void OnPointerPressed(object? sender, PointerEventArgs e)
  {
    if (_attachedView != null && PressColor != null)
    {
      _attachedView.BackgroundColor = PressColor;
    }
  }

  private async void OnPointerReleased(object? sender, PointerEventArgs e)
  {
    Color? target = HoverColor ?? NormalColor;
    if (_attachedView != null && target != null)
    {
      await _attachedView.ColorTo(target, AnimationSpeed);
    }
  }
}
