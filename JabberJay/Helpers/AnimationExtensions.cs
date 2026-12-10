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
  private const string PlaybackProgressAnimationName = "PlaybackProgress";

  private static bool CanAnimate(VisualElement? element) =>
    element is { Handler: not null, Window: not null };

  private static void SafeAbortAnimation(VisualElement? element, string name)
  {
    if (element == null)
    {
      return;
    }

    try
    {
      element.AbortAnimation(name);
    }
    catch
    {
    }
  }

  private static Color LerpColor(Color from, Color to, double t)
  {
    float f = (float)Math.Clamp(t, 0.0, 1.0);
    float r = Math.Clamp(from.Red + (to.Red - from.Red) * f, 0f, 1f);
    float g = Math.Clamp(from.Green + (to.Green - from.Green) * f, 0f, 1f);
    float b = Math.Clamp(from.Blue + (to.Blue - from.Blue) * f, 0f, 1f);
    float a = Math.Clamp(from.Alpha + (to.Alpha - from.Alpha) * f, 0f, 1f);
    return Color.FromRgba(r, g, b, a);
  }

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
          SafeAbortAnimation(element, ColorAnimationName);
          element.BackgroundColor = pressColor;
        };

        gestureRecognizer.PointerReleased += (_, _) => element.AnimateBackgroundColorTo(hoverColor ?? originalColor, animationSpeed);
      }

      element.GestureRecognizers.Add(gestureRecognizer);
    }
  }

  internal static void AnimateBackgroundColorTo(this VisualElement element, Color color, uint length = 140, Easing? easing = null)
  {
    SafeAbortAnimation(element, ColorAnimationName);

    Color fromColor = element.BackgroundColor ?? Colors.Transparent;
    if (fromColor.Equals(color))
    {
      return;
    }

    if (length == 0 || !CanAnimate(element))
    {
      element.BackgroundColor = color;
      return;
    }

    new Animation(t => element.BackgroundColor = LerpColor(fromColor, color, t))
      .Commit(element, ColorAnimationName, length: length, easing: easing ?? Easing.CubicOut);
  }

  internal static void AnimateBackgroundColorPulse(this VisualElement element, Color pulseColor, Color restColor, uint downLength = 90, uint upLength = 210)
  {
    SafeAbortAnimation(element, ColorAnimationName);

    if (!CanAnimate(element))
    {
      element.BackgroundColor = restColor;
      return;
    }

    Color fromColor = element.BackgroundColor ?? Colors.Transparent;

    new Animation(t => element.BackgroundColor = LerpColor(fromColor, pulseColor, t))
      .Commit(element, ColorAnimationName, length: downLength, easing: Easing.CubicOut, finished: (_, cancelled) =>
      {
        if (cancelled || !CanAnimate(element))
        {
          return;
        }

        new Animation(t => element.BackgroundColor = LerpColor(pulseColor, restColor, t))
          .Commit(element, ColorAnimationName, length: upLength, easing: Easing.CubicOut);
      });
  }

  internal static void AnimateScaleTo(this VisualElement element, double targetScale, uint length = 120, Easing? easing = null)
  {
    SafeAbortAnimation(element, ScaleAnimationName);

    double fromScale = element.Scale;
    if (Math.Abs(fromScale - targetScale) < 0.001)
    {
      return;
    }

    if (length == 0 || !CanAnimate(element))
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
    SafeAbortAnimation(element, ScaleAnimationName);

    if (!CanAnimate(element))
    {
      element.Scale = 1.0;
      return;
    }

    element.Scale = 0.975;
    new Animation(t => element.Scale = 0.975 + 0.025 * t)
      .Commit(element, ScaleAnimationName, length: 200, easing: Easing.CubicOut);
  }

  internal static void AnimateResponsiveTap(this VisualElement element, double dipScale = 0.972, double restScale = 1.0)
  {
    SafeAbortAnimation(element, ScaleAnimationName);

    if (!CanAnimate(element))
    {
      element.Scale = restScale;
      return;
    }

    double fromScale = element.Scale;
    double downDelta = dipScale - fromScale;
    new Animation(t => element.Scale = fromScale + downDelta * t)
      .Commit(element, ScaleAnimationName, length: 95, easing: Easing.CubicOut, finished: (_, cancelled) =>
      {
        if (cancelled || !CanAnimate(element))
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
    SafeAbortAnimation(element, PopupEntranceAnimationName);

    if (!CanAnimate(element))
    {
      element.Opacity = 1;
      element.Scale = 1.0;
      element.TranslationY = 0;
      return;
    }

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

  internal static void StopPlayingPulseImmediate(this VisualElement element)
  {
    SafeAbortAnimation(element, PulseAnimationName);
    element.Opacity = 0;
    element.IsVisible = false;
  }

  internal static void AnimatePlayingPulse(this VisualElement element, bool isPlaying)
  {
    SafeAbortAnimation(element, PulseAnimationName);

    if (isPlaying)
    {
      if (!CanAnimate(element))
      {
        element.Opacity = 1.0;
        element.IsVisible = true;
        return;
      }

      element.Opacity = 0.55;
      element.IsVisible = true;
      new Animation(t =>
      {
        double wave = 0.5 - 0.5 * Math.Cos(t * Math.PI * 2.0);
        element.Opacity = 0.55 + 0.45 * wave;
      }).Commit(element, PulseAnimationName, length: 1300, repeat: () => CanAnimate(element));
      return;
    }

    if (!element.IsVisible || !CanAnimate(element))
    {
      element.Opacity = 0;
      element.IsVisible = false;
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
        if (!cancelled && CanAnimate(element))
        {
          element.Opacity = 0;
          element.IsVisible = false;
        }
      });
  }

  internal static void AnimateLiquidMorphIn(this VisualElement element)
  {
    SafeAbortAnimation(element, MorphAnimationName);

    if (!CanAnimate(element))
    {
      element.Opacity = 1;
      element.Scale = 1.0;
      element.TranslationY = 0;
      element.IsVisible = true;
      return;
    }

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
    SafeAbortAnimation(element, SheetAnimationName);

    if (show)
    {
      if (!CanAnimate(element))
      {
        element.Opacity = 1;
        element.TranslationY = 0;
        element.Scale = 1.0;
        element.IsVisible = true;
        return;
      }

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

    if (!CanAnimate(element))
    {
      element.IsVisible = false;
      element.Opacity = 1;
      element.TranslationY = 0;
      return;
    }

    double startOpacity = element.Opacity;
    new Animation(t =>
    {
      element.Opacity = startOpacity * (1.0 - t);
      element.TranslationY = 8.0 * t;
    }).Commit(element, SheetAnimationName, length: 140, easing: Easing.CubicIn, finished: (_, cancelled) =>
    {
      if (!cancelled && CanAnimate(element))
      {
        element.IsVisible = false;
        element.Opacity = 1;
        element.TranslationY = 0;
      }
    });
  }

  internal static void AnimateDrawerToggle(this VisualElement drawer, VisualElement scrim, bool show)
  {
    SafeAbortAnimation(drawer, DrawerAnimationName);
    SafeAbortAnimation(scrim, ScrimAnimationName);

    if (show)
    {
      if (!CanAnimate(drawer) || !CanAnimate(scrim))
      {
        scrim.Opacity = 1;
        scrim.IsVisible = true;
        drawer.Opacity = 1;
        drawer.TranslationX = 0;
        drawer.Scale = 1.0;
        drawer.IsVisible = true;
        return;
      }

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

    if (!CanAnimate(drawer) || !CanAnimate(scrim))
    {
      scrim.IsVisible = false;
      scrim.Opacity = 0;
      drawer.IsVisible = false;
      drawer.TranslationX = 0;
      drawer.Opacity = 1;
      return;
    }

    double startScrim = scrim.Opacity;
    double startDrawer = drawer.Opacity;

    new Animation(t => scrim.Opacity = startScrim * (1.0 - t))
      .Commit(scrim, ScrimAnimationName, length: 160, easing: Easing.CubicIn, finished: (_, cancelled) =>
      {
        if (!cancelled && CanAnimate(scrim))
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
      if (!cancelled && CanAnimate(drawer))
      {
        drawer.IsVisible = false;
        drawer.TranslationX = 0;
        drawer.Opacity = 1;
      }
    });
  }

  internal static void AnimateToastToggle(this VisualElement toast, bool show)
  {
    SafeAbortAnimation(toast, ToastAnimationName);

    if (show)
    {
      if (!CanAnimate(toast))
      {
        toast.Opacity = 1;
        toast.TranslationY = 0;
        toast.Scale = 1.0;
        toast.IsVisible = true;
        return;
      }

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

    if (!CanAnimate(toast))
    {
      toast.IsVisible = false;
      toast.TranslationY = 0;
      toast.Opacity = 1;
      return;
    }

    double startOpacity = toast.Opacity;
    new Animation(t =>
    {
      toast.Opacity = startOpacity * (1.0 - t);
      toast.TranslationY = -8.0 * t;
    }).Commit(toast, ToastAnimationName, length: 140, easing: Easing.CubicIn, finished: (_, cancelled) =>
    {
      if (!cancelled && CanAnimate(toast))
      {
        toast.IsVisible = false;
        toast.TranslationY = 0;
        toast.Opacity = 1;
      }
    });
  }

  internal static void AnimateCardRemove(this VisualElement card, Action onCompleted)
  {
    SafeAbortAnimation(card, RemoveAnimationName);

    if (!CanAnimate(card))
    {
      onCompleted();
      return;
    }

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
    SafeAbortAnimation(element, ColorAnimationName);

    if (length == 0 || !CanAnimate(element))
    {
      element.BackgroundColor = color;
      return Task.FromResult(CanAnimate(element));
    }

    Color fromColor = element.BackgroundColor ?? Colors.Transparent;
    TaskCompletionSource<bool> tcs = new();

    new Animation(t => element.BackgroundColor = LerpColor(fromColor, color, t))
      .Commit(element, ColorAnimationName, length: length, easing: easing ?? Easing.CubicOut, finished: (_, cancelled) =>
      {
        tcs.TrySetResult(!cancelled);
      });

    return tcs.Task;
  }

  internal static void StartPlaybackProgress(this BoxView progressBar, Label durationLabel, TimeSpan duration, long startTicks)
  {
    SafeAbortAnimation(progressBar, PlaybackProgressAnimationName);

    if (duration <= TimeSpan.Zero || startTicks <= 0)
    {
      StopPlaybackProgress(progressBar, durationLabel);
      return;
    }

    double totalMs = duration.TotalMilliseconds;
    double elapsedMs = Math.Max(0.0, Environment.TickCount64 - startTicks);
    double remainingMs = totalMs - elapsedMs;

    if (remainingMs <= 30.0)
    {
      progressBar.AnchorX = 0;
      progressBar.ScaleX = 1.0;
      progressBar.IsVisible = true;
      durationLabel.Text = "0:00";
      durationLabel.IsVisible = true;
      return;
    }

    double startFraction = Math.Clamp(elapsedMs / totalMs, 0.0, 1.0);
    progressBar.AnchorX = 0;
    progressBar.ScaleX = startFraction;
    progressBar.IsVisible = true;

    int lastShownSeconds = Math.Max(0, (int)Math.Ceiling(remainingMs / 1000.0));
    durationLabel.Text = FormatDuration(lastShownSeconds);
    durationLabel.IsVisible = true;

    if (!CanAnimate(progressBar))
    {
      return;
    }

    uint durationLength = (uint)Math.Clamp(Math.Ceiling(remainingMs), 16.0, uint.MaxValue);
    new Animation(t =>
    {
      double fraction = startFraction + (1.0 - startFraction) * t;
      progressBar.ScaleX = Math.Clamp(fraction, 0.0, 1.0);

      int remainingSeconds = Math.Max(0, (int)Math.Ceiling((remainingMs * (1.0 - t)) / 1000.0));
      if (remainingSeconds != lastShownSeconds)
      {
        lastShownSeconds = remainingSeconds;
        durationLabel.Text = FormatDuration(remainingSeconds);
      }
    }).Commit(progressBar, PlaybackProgressAnimationName, rate: 50, length: durationLength, easing: Easing.Linear);
  }

  internal static void StopPlaybackProgress(this BoxView progressBar, Label durationLabel)
  {
    if (!progressBar.IsVisible &&
        !durationLabel.IsVisible &&
        progressBar.ScaleX == 0 &&
        !progressBar.AnimationIsRunning(PlaybackProgressAnimationName))
    {
      return;
    }

    SafeAbortAnimation(progressBar, PlaybackProgressAnimationName);
    progressBar.IsVisible = false;
    progressBar.ScaleX = 0;
    durationLabel.IsVisible = false;
    durationLabel.Text = string.Empty;
  }

  private static string FormatDuration(int totalSeconds)
  {
    if (totalSeconds < 0)
    {
      totalSeconds = 0;
    }

    int hours = totalSeconds / 3600;
    int minutes = (totalSeconds % 3600) / 60;
    int seconds = totalSeconds % 60;
    return hours > 0 ? $"{hours}:{minutes:D2}:{seconds:D2}" : $"{minutes}:{seconds:D2}";
  }
}
