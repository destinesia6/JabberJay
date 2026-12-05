namespace JabberJay.Helpers;

public static class AnimationExtensions
{
  public static void SetupPointerEffects(View element, Color originalColor, Color? hoverColor = null, Color? pressColor = null, uint animationSpeed = 125)
  {
    element.BackgroundColor = originalColor;

    PointerGestureRecognizer? gestureRecognizer = element.GestureRecognizers.OfType<PointerGestureRecognizer>().FirstOrDefault();
    if (gestureRecognizer == null && (hoverColor != null || pressColor != null))
    {
      gestureRecognizer = new PointerGestureRecognizer();
      if (hoverColor != null)
      {
        gestureRecognizer.PointerEntered += async (s, e) => { await element.ColorTo(hoverColor, animationSpeed); };
        gestureRecognizer.PointerExited += async (s, e) => { await element.ColorTo(originalColor, animationSpeed); };
      }

      if (pressColor != null)
      {
        gestureRecognizer.PointerPressed += (s, e) => { element.BackgroundColor = pressColor; };

        gestureRecognizer.PointerReleased += async (s, e) => { await element.ColorTo(hoverColor ?? originalColor, animationSpeed); };
      }

      element.GestureRecognizers.Add(gestureRecognizer);
    }
  }

  internal static Task<bool> ColorTo(this VisualElement element, Color color, uint length = 250, Easing? easing = null)
  {
    Color fromColor = element.BackgroundColor ?? Colors.Transparent;
    TaskCompletionSource<bool> tcs = new();

    new Animation(t =>
    {
      element.BackgroundColor = Color.FromRgba(
        fromColor.Red + (color.Red - fromColor.Red) * t,
        fromColor.Green + (color.Green - fromColor.Green) * t,
        fromColor.Blue + (color.Blue - fromColor.Blue) * t,
        fromColor.Alpha + (color.Alpha - fromColor.Alpha) * t);
    }).Commit(element, "ColorTo", length: length, easing: easing, finished: (v, cancelled) => { tcs.SetResult(!cancelled); });

    return tcs.Task;
  }
}
