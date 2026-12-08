using System.Text;
using JabberJay;
using Microsoft.UI.Xaml;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace JabberJay.WinUI;

/// <summary>
/// Provides application-specific behavior to supplement the default Application class.
/// </summary>
public partial class App : MauiWinUIApplication
{
  private static readonly object CrashLogLock = new();

  /// <summary>
  /// Initializes the singleton application object.  This is the first line of authored code
  /// executed, and as such is the logical equivalent of main() or WinMain().
  /// </summary>
  public App()
  {
    this.InitializeComponent();

    UnhandledException += OnWinUiUnhandledException;
    AppDomain.CurrentDomain.UnhandledException += OnAppDomainUnhandledException;
    TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
  }

  protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

  private static void OnWinUiUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
  {
    LogUnhandledException("WinUI.UnhandledException", e.Exception, e.Message);
  }

  private static void OnAppDomainUnhandledException(object sender, System.UnhandledExceptionEventArgs e)
  {
    LogUnhandledException("AppDomain.UnhandledException", e.ExceptionObject as Exception, e.ExceptionObject?.ToString());
  }

  private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
  {
    LogUnhandledException("TaskScheduler.UnobservedTaskException", e.Exception, null);
    e.SetObserved();
  }

  private static void LogUnhandledException(string source, Exception? ex, string? fallbackMessage)
  {
    try
    {
      string appDataDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "JabberJay");
      Directory.CreateDirectory(appDataDir);
      string logPath = Path.Combine(appDataDir, "crash.log");

      StringBuilder sb = new();
      sb.AppendLine($"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}] [{source}]");
      if (!string.IsNullOrWhiteSpace(fallbackMessage))
      {
        sb.AppendLine($"Message: {fallbackMessage}");
      }

      if (ex != null)
      {
        AppendExceptionDetails(sb, ex, 0);
      }

      sb.AppendLine(new string('-', 60));

      lock (CrashLogLock)
      {
        File.AppendAllText(logPath, sb.ToString());
      }
    }
    catch
    {
    }
  }

  private static void AppendExceptionDetails(StringBuilder sb, Exception ex, int depth)
  {
    string indent = depth > 0 ? new string(' ', depth * 2) : string.Empty;
    sb.AppendLine($"{indent}Type: {ex.GetType().FullName}");
    sb.AppendLine($"{indent}HResult: 0x{ex.HResult:X8}");
    sb.AppendLine($"{indent}Message: {ex.Message}");
    if (!string.IsNullOrEmpty(ex.StackTrace))
    {
      sb.AppendLine($"{indent}StackTrace:");
      sb.AppendLine(ex.StackTrace);
    }

    if (ex is AggregateException agg)
    {
      foreach (Exception inner in agg.InnerExceptions)
      {
        sb.AppendLine($"{indent}InnerException:");
        AppendExceptionDetails(sb, inner, depth + 1);
      }
    }
    else if (ex.InnerException != null)
    {
      sb.AppendLine($"{indent}InnerException:");
      AppendExceptionDetails(sb, ex.InnerException, depth + 1);
    }
  }
}
