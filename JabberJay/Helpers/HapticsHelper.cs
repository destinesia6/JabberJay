namespace JabberJay.Helpers;

public enum HapticStyle
{
  None,
  Click,
  Confirm
}

public static class HapticsHelper
{
  public static void Trigger(HapticStyle style, View? source = null)
  {
    if (style == HapticStyle.None)
    {
      return;
    }

#if ANDROID
    try
    {
      if (source?.Handler?.PlatformView is Android.Views.View nativeView)
      {
        Android.Views.FeedbackConstants constant = style == HapticStyle.Confirm &&
          OperatingSystem.IsAndroidVersionAtLeast(30)
          ? Android.Views.FeedbackConstants.Confirm
          : Android.Views.FeedbackConstants.VirtualKey;

        if (nativeView.PerformHapticFeedback(constant))
        {
          return;
        }
      }

      if (HapticFeedback.Default.IsSupported)
      {
        HapticFeedback.Default.Perform(
          style == HapticStyle.Confirm ? HapticFeedbackType.LongPress : HapticFeedbackType.Click);
      }
    }
    catch
    {
    }
#endif
  }
}
