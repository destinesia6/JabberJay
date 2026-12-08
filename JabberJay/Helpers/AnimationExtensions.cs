namespace JabberJay.Helpers;

public static class AnimationExtensions
{
  private const string ColorAnimationName = "ColorTo";
  private const string ScaleAnimationName = "ScaleTo";
  private const string PulseAnimationName = "PlayingPulse";
  private const string PopupEntranceAnimationName = "PopupEntrance";
  private const string MorphAnimationName = "SubtlePanelIn";
  private const string SheetAnimationName = "SheetToggle";
  private const string DrawerAnimationName = "DrawerToggle";
  private const string ScrimAnimationName = "ScrimToggle";
  private const string ToastAnimationName = "ToastToggle";
  private const string RemoveAnimationName = "CardRemove";

  public static void SetupPointerEffects(View element, Color originalColor, Color? hoverColor = null, Color? pressColor = null, uint animationSpeed = 120)
  {
    element.BackgroundColor = originalColor;

    PointerGestureRecognizer? gestureRecognizer = element.GestureRecognizers.OfType<PointerGestureRecognizer>().FirstOrDefault();
    if (gestureRecognizer == null && (hoverColor != null || pressColor != null))
    {
      gestureRecognizer = new PointerGestureRecognizer();
      if (hoverColor != null)
      {
        gestureRecognizer.PointerEntered += (_, _) => element.AnimateBackgroundColorTo(hoverColor, animationSpeed);
        gestureRecognizer.PointerExited += (_, _) => element.AnimateBackgroundColorTo(originalColor, animationSpeed);
      }

      if (pressColor != null)
      {
        gestureRecognizer.PointerPressed += (_, _) =>
        {
          element.AbortAnimation(ColorAnimationName);
          element.BackgroundColor = pressColor;
        };

        gestureRecognizer.PointerReleased += (_, _) => element.AnimateBackgroundColorTo(hoverColor ?? originalColor, animationSpeed);
      }

      element.GestureRecognizers.Add(gestureRecognizer);
    }
  }

  internal static void AnimateBackgroundColorTo(this VisualElement element, Color color, uint length = 140, Easing? easing = null)
  {
    element.AbortAnimation(ColorAnimationName);

    Color fromColor = element.BackgroundColor ?? Colors.Transparent;
    if (fromColor.Equals(color))
    {
      return;
    }

    if (length == 0)
    {
      element.BackgroundColor = color;
      return;
    }

    float r0 = fromColor.Red;
    float g0 = fromColor.Green;
    float b0 = fromColor.Blue;
    float a0 = fromColor.Alpha;

    float dr = color.Red - r0;
    float dg = color.Green - g0;
    float db = color.Blue - b0;
    float da = color.Alpha - a0;

    new Animation(t =>
    {
      float f = (float)t;
      element.BackgroundColor = Color.FromRgba(
        r0 + dr * f,
        g0 + dg * f,
        b0 + db * f,
        a0 + da * f);
    }).Commit(element, ColorAnimationName, length: length, easing: easing ?? Easing.CubicOut);
  }

  internal static void AnimateBackgroundColorPulse(this VisualElement element, Color pulseColor, Color restColor, uint downLength = 90, uint upLength = 210)
  {
    element.AbortAnimation(ColorAnimationName);

    Color fromColor = element.BackgroundColor ?? Colors.Transparent;
    float r0 = fromColor.Red;
    float g0 = fromColor.Green;
    float b0 = fromColor.Blue;
    float a0 = fromColor.Alpha;

    float dr = pulseColor.Red - r0;
    float dg = pulseColor.Green - g0;
    float db = pulseColor.Blue - b0;
    float da = pulseColor.Alpha - a0;

    new Animation(t =>
    {
      float f = (float)t;
      element.BackgroundColor = Color.FromRgba(
        r0 + dr * f,
        g0 + dg * f,
        b0 + db * f,
        a0 + da * f);
    }).Commit(element, ColorAnimationName, length: downLength, easing: Easing.CubicOut, finished: (_, cancelled) =>
    {
      if (cancelled)
      {
        return;
      }

      float pr = pulseColor.Red;
      float pg = pulseColor.Green;
      float pb = pulseColor.Blue;
      float pa = pulseColor.Alpha;

      float rr = restColor.Red - pr;
      float rg = restColor.Green - pg;
      float rb = restColor.Blue - pb;
      float ra = restColor.Alpha - pa;

      new Animation(t =>
      {
        float f = (float)t;
        element.BackgroundColor = Color.FromRgba(
          pr + rr * f,
          pg + rg * f,
          pb + rb * f,
          pa + ra * f);
      }).Commit(element, ColorAnimationName, length: upLength, easing: Easing.CubicOut);
    });
  }

  internal static void AnimateScaleTo(this VisualElement element, double targetScale, uint length = 120, Easing? easing = null)
  {
    element.AbortAnimation(ScaleAnimationName);

    double fromScale = element.Scale;
    if (Math.Abs(fromScale - targetScale) < 0.001)
    {
      return;
    }

    if (length == 0)
    {
      element.Scale = targetScale;
      return;
    }

    double delta = targetScale - fromScale;
    new Animation(t => element.Scale = fromScale + delta * t)
      .Commit(element, ScaleAnimationName, length: length, easing: easing ?? Easing.CubicOut);
  }

  internal static void AnimateSubtlePress(this VisualElement element)
  {
    element.AbortAnimation(ScaleAnimationName);
    element.Scale = 0.975;
    new Animation(t => element.Scale = 0.975 + 0.025 * t)
      .Commit(element, ScaleAnimationName, length: 200, easing: Easing.CubicOut);
  }

  internal static void AnimateResponsiveTap(this VisualElement element, double dipScale = 0.972, double restScale = 1.0)
  {
    element.AbortAnimation(ScaleAnimationName);

    double fromScale = element.Scale;
    double downDelta = dipScale - fromScale;
    new Animation(t => element.Scale = fromScale + downDelta * t)
      .Commit(element, ScaleAnimationName, length: 95, easing: Easing.CubicOut, finished: (_, cancelled) =>
      {
        if (cancelled)
        {
          return;
        }

        double upDelta = restScale - dipScale;
        new Animation(t => element.Scale = dipScale + upDelta * t)
          .Commit(element, ScaleAnimationName, length: 220, easing: Easing.CubicOut);
      });
  }

  internal static void AnimatePopupEntrance(this VisualElement element)
  {
    element.AbortAnimation(PopupEntranceAnimationName);
    element.Opacity = 0;
    element.Scale = 0.98;
    element.TranslationY = 6;

    new Animation(t =>
    {
      element.Opacity = t;
      element.Scale = 0.98 + 0.02 * t;
      element.TranslationY = 6.0 * (1.0 - t);
    }).Commit(element, PopupEntranceAnimationName, length: 160, easing: Easing.CubicOut);
  }

  internal static void AnimatePlayingPulse(this VisualElement element, bool isPlaying)
  {
    element.AbortAnimation(PulseAnimationName);

    if (isPlaying)
    {
      element.Opacity = 0.55;
      element.IsVisible = true;
      new Animation(t =>
      {
        double wave = 0.5 - 0.5 * Math.Cos(t * Math.PI * 2.0);
        element.Opacity = 0.55 + 0.45 * wave;
      }).Commit(element, PulseAnimationName, length: 1300, repeat: () => true);
      return;
    }

    if (!element.IsVisible)
    {
      element.Opacity = 0;
      return;
    }

    double startOpacity = element.Opacity;
    if (startOpacity <= 0.01)
    {
      element.Opacity = 0;
      element.IsVisible = false;
      return;
    }

    new Animation(t => element.Opacity = startOpacity * (1.0 - t))
      .Commit(element, PulseAnimationName, length: 120, easing: Easing.CubicOut, finished: (_, cancelled) =>
      {
        if (!cancelled)
        {
          element.Opacity = 0;
          element.IsVisible = false;
        }
      });
  }

  internal static void AnimateLiquidMorphIn(this VisualElement element)
  {
    element.AbortAnimation(MorphAnimationName);
    element.Opacity = 0;
    element.Scale = 1.0;
    element.TranslationY = 3;
    element.IsVisible = true;

    new Animation(t =>
    {
      element.Opacity = t;
      element.TranslationY = 3.0 * (1.0 - t);
    }).Commit(element, MorphAnimationName, length: 160, easing: Easing.CubicOut);
  }

  internal static void AnimateSheetToggle(this VisualElement element, bool show)
  {
    element.AbortAnimation(SheetAnimationName);

    if (show)
    {
      element.Opacity = 0;
      element.TranslationY = 10;
      element.Scale = 1.0;
      element.IsVisible = true;

      new Animation(t =>
      {
        element.Opacity = t;
        element.TranslationY = 10.0 * (1.0 - t);
      }).Commit(element, SheetAnimationName, length: 180, easing: Easing.CubicOut);
      return;
    }

    if (!element.IsVisible)
    {
      return;
    }

    double startOpacity = element.Opacity;
    new Animation(t =>
    {
      element.Opacity = startOpacity * (1.0 - t);
      element.TranslationY = 8.0 * t;
    }).Commit(element, SheetAnimationName, length: 140, easing: Easing.CubicIn, finished: (_, cancelled) =>
    {
      if (!cancelled)
      {
        element.IsVisible = false;
        element.Opacity = 1;
        element.TranslationY = 0;
      }
    });
  }

  internal static void AnimateDrawerToggle(this VisualElement drawer, VisualElement scrim, bool show)
  {
    drawer.AbortAnimation(DrawerAnimationName);
    scrim.AbortAnimation(ScrimAnimationName);

    if (show)
    {
      scrim.Opacity = 0;
      scrim.IsVisible = true;
      drawer.Opacity = 0;
      drawer.TranslationX = -320;
      drawer.Scale = 1.0;
      drawer.IsVisible = true;

      new Animation(t => scrim.Opacity = t)
        .Commit(scrim, ScrimAnimationName, length: 180, easing: Easing.CubicOut);

      new Animation(t =>
      {
        drawer.Opacity = t;
        drawer.TranslationX = -320.0 * (1.0 - t);
      }).Commit(drawer, DrawerAnimationName, length: 220, easing: Easing.CubicOut);
      return;
    }

    if (!drawer.IsVisible && !scrim.IsVisible)
    {
      return;
    }

    double startScrim = scrim.Opacity;
    double startDrawer = drawer.Opacity;

    new Animation(t => scrim.Opacity = startScrim * (1.0 - t))
      .Commit(scrim, ScrimAnimationName, length: 160, easing: Easing.CubicIn, finished: (_, cancelled) =>
      {
        if (!cancelled)
        {
          scrim.IsVisible = false;
          scrim.Opacity = 0;
        }
      });

    new Animation(t =>
    {
      drawer.Opacity = startDrawer * (1.0 - t);
      drawer.TranslationX = -320.0 * t;
    }).Commit(drawer, DrawerAnimationName, length: 160, easing: Easing.CubicIn, finished: (_, cancelled) =>
    {
      if (!cancelled)
      {
        drawer.IsVisible = false;
        drawer.TranslationX = 0;
        drawer.Opacity = 1;
      }
    });
  }

  internal static void AnimateToastToggle(this VisualElement toast, bool show)
  {
    toast.AbortAnimation(ToastAnimationName);

    if (show)
    {
      toast.Opacity = 0;
      toast.TranslationY = -10;
      toast.Scale = 1.0;
      toast.IsVisible = true;

      new Animation(t =>
      {
        toast.Opacity = t;
        toast.TranslationY = -10.0 * (1.0 - t);
      }).Commit(toast, ToastAnimationName, length: 170, easing: Easing.CubicOut);
      return;
    }

    if (!toast.IsVisible)
    {
      return;
    }

    double startOpacity = toast.Opacity;
    new Animation(t =>
    {
      toast.Opacity = startOpacity * (1.0 - t);
      toast.TranslationY = -8.0 * t;
    }).Commit(toast, ToastAnimationName, length: 140, easing: Easing.CubicIn, finished: (_, cancelled) =>
    {
      if (!cancelled)
      {
        toast.IsVisible = false;
        toast.TranslationY = 0;
        toast.Opacity = 1;
      }
    });
  }

  internal static void AnimateCardRemove(this VisualElement card, Action onCompleted)
  {
    card.AbortAnimation(RemoveAnimationName);
    double startScale = card.Scale;
    double startOpacity = card.Opacity;

    new Animation(t =>
    {
      card.Scale = startScale * (1.0 - 0.04 * t);
      card.Opacity = startOpacity * (1.0 - t);
    }).Commit(card, RemoveAnimationName, length: 140, easing: Easing.CubicIn, finished: (_, cancelled) =>
    {
      if (!cancelled)
      {
        onCompleted();
      }
    });
  }

  internal static Task<bool> ColorTo(this VisualElement element, Color color, uint length = 140, Easing? easing = null)
  {
    element.AbortAnimation(ColorAnimationName);

    Color fromColor = element.BackgroundColor ?? Colors.Transparent;
    TaskCompletionSource<bool> tcs = new();

    float r0 = fromColor.Red;
    float g0 = fromColor.Green;
    float b0 = fromColor.Blue;
    float a0 = fromColor.Alpha;

    float dr = color.Red - r0;
    float dg = color.Green - g0;
    float db = color.Blue - b0;
    float da = color.Alpha - a0;

    new Animation(t =>
    {
      float f = (float)t;
      element.BackgroundColor = Color.FromRgba(
        r0 + dr * f,
        g0 + dg * f,
        b0 + db * f,
        a0 + da * f);
    }).Commit(element, ColorAnimationName, length: length, easing: easing ?? Easing.CubicOut, finished: (v, cancelled) => { tcs.SetResult(!cancelled); });

    return tcs.Task;
  }
}
