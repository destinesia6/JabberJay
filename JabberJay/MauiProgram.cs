using CommunityToolkit.Maui;
#if WINDOWS
using H.NotifyIcon;
using JabberJay.Platforms.Windows;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Foundation;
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
      .ConfigureFonts(fonts =>
      {
        fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
        fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
      })
      .ConfigureLifecycleEvents(events =>
      {
#if WINDOWS
        events.AddWindows(windowLifecycleBuilder =>
        {
          windowLifecycleBuilder.OnWindowCreated(window =>
          {
            TypedEventHandler<object, WindowActivatedEventArgs>? onActivated = null;
            onActivated = (sender, args) =>
            {
              window.Activated -= onActivated;
              if (_hasBeenHidden) return;
              AppWindow? appWindow = AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(WindowNative.GetWindowHandle(window)));
              appWindow?.Hide();
              _hasBeenHidden = true;
            };
            window.Activated += onActivated;
          });
        });
#endif
      });

#if WINDOWS
    Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("GlassEntry", (handler, view) =>
    {
      if (view is Entry { StyleId: "GlassEntry" })
      {
        handler.PlatformView.BorderThickness = new Microsoft.UI.Xaml.Thickness(0);
        handler.PlatformView.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
      }
    });
#elif ANDROID
    Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("GlassEntry", (handler, view) =>
    {
      if (view is Entry { StyleId: "GlassEntry" })
      {
        handler.PlatformView.Background = null;
        handler.PlatformView.SetPadding(handler.PlatformView.PaddingLeft, 0, handler.PlatformView.PaddingRight, 0);
      }
    });
#endif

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

    builder.Services.AddSingleton<MainViewModel>();
    builder.Services.AddSingleton<MainPage>();

#if DEBUG
    builder.Logging.AddDebug();
#endif

    return builder.Build();
  }
}
