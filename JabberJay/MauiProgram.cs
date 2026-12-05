using CommunityToolkit.Maui;
using CommunityToolkit.Maui.Core;
#if WINDOWS
using H.NotifyIcon;
using JabberJay.Platforms.Windows;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using WinRT.Interop;
#elif ANDROID
using JabberJay.Platforms.Android;
#endif
using JabberJay.Services;
using JabberJay.ViewModels;
using JabberJay.Views;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.LifecycleEvents;

namespace JabberJay;

public static class MauiProgram
{
#if WINDOWS
  private static bool _hasBeenHidden = false;
#endif

  public static MauiApp CreateMauiApp()
  {
    MauiAppBuilder builder = MauiApp.CreateBuilder();
    builder
      .UseMauiApp<App>()
#if WINDOWS
      .UseNotifyIcon()
#endif
      .UseMauiCommunityToolkit()
      .UseMauiCommunityToolkitCore()
      .ConfigureFonts(fonts =>
      {
        fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
        fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
        fonts.AddFont("fontawesome.ttf", "FontAwesome");
      })
      .ConfigureLifecycleEvents(events =>
      {
#if WINDOWS
        events.AddWindows(windowLifecycleBuilder =>
        {
          windowLifecycleBuilder.OnWindowCreated(window =>
          {
            window.Activated += (sender, args) =>
            {
              if (_hasBeenHidden) return;
              AppWindow? appWindow = AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(WindowNative.GetWindowHandle(window)));
              appWindow?.Hide();
              _hasBeenHidden = true;
            };
          });
        });
#endif
      });

    builder.Services.AddSingleton<ISettingsStore, BsonSettingsStore>();
    builder.Services.AddSingleton<ISoundLibraryService, SoundLibraryService>();
    builder.Services.AddSingleton<IBackupService, BackupService>();
    builder.Services.AddSingleton<IDialogService, DialogService>();
    builder.Services.AddSingleton<ApiService>();
    builder.Services.AddSingleton<Updater>();

#if WINDOWS
    builder.Services.AddSingleton<IKeyboardListener, KeyboardListenerWinUI>();
    builder.Services.AddSingleton<IAudioPlaybackService, WindowsAudioPlaybackService>();
    builder.Services.AddSingleton<IBackupFilePicker, WindowsBackupFilePicker>();
    builder.Services.AddSingleton<ISoundImportService, WindowsSoundImportService>();
    builder.Services.AddSingleton<IRemoteControlService, WindowsRemoteControlService>();
    builder.Services.AddSingleton<IHotkeyService, WindowsHotkeyService>();
    builder.Services.AddSingleton<IAutoStartService, WindowsAutoStartService>();
    AppClosingHandler.HandleAppClosing(builder);
#elif ANDROID
    builder.Services.AddSingleton<IAudioPlaybackService, AndroidAudioPlaybackService>();
    builder.Services.AddSingleton<IBackupFilePicker, AndroidBackupFilePicker>();
    builder.Services.AddSingleton<ISoundImportService, AndroidSoundImportService>();
    builder.Services.AddSingleton<IRemoteControlService, AndroidRemoteControlService>();
    builder.Services.AddSingleton<IHotkeyService, NullHotkeyService>();
    builder.Services.AddSingleton<IAutoStartService, NullAutoStartService>();
#endif

    builder.Services.AddTransient<MainViewModel>();
    builder.Services.AddTransient<MainPage>();

#if DEBUG
    builder.Logging.AddDebug();
#endif

    return builder.Build();
  }
}
