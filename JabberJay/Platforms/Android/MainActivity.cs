using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using JabberJay.Helpers;

namespace JabberJay;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop,
  ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode |
                         ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[IntentFilter(
  new[] { Intent.ActionView },
  Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable },
  DataScheme = "jabberjay")]
public class MainActivity : MauiAppCompatActivity
{
  protected override void OnCreate(Bundle? savedInstanceState)
  {
    base.OnCreate(savedInstanceState);
    ForwardPairingIntent(Intent);
  }

  protected override void OnNewIntent(Intent? intent)
  {
    base.OnNewIntent(intent);
    ForwardPairingIntent(intent);
  }

  private static void ForwardPairingIntent(Intent? intent)
  {
    string? uri = intent?.DataString;
    if (!string.IsNullOrWhiteSpace(uri))
    {
      RemotePairingHelper.NotifyPairingUri(uri);
    }
  }
}
