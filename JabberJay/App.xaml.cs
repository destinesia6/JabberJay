using JabberJay.Services;

namespace JabberJay;

public partial class App : Application
{
  public App(ISettingsStore settingsStore)
  {
    InitializeComponent();

    string theme = settingsStore.LoadNetSettings().Theme;
    UserAppTheme = theme switch
    {
      "Light" => AppTheme.Light,
      "Dark" => AppTheme.Dark,
      _ => AppTheme.Unspecified
    };
  }

  protected override Window CreateWindow(IActivationState? activationState)
  {
    return new Window(new AppShell());
  }
}