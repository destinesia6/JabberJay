using NetSparkleUpdater.Enums;
using NetSparkleUpdater.SignatureVerifiers;
using NetSparkleUpdater;
using NetSparkleUpdater.AppCastHandlers;
using NetSparkleUpdater.Events;

namespace JabberJay.Services;

public class Updater : IDisposable
{
  private const string AppCastUrl = "https://destinesia6.github.io/JabberJay/appcast.xml";

  private readonly object _lock = new();
  private SparkleUpdater? _sparkleUpdater;
  private bool _disposed;

  public event EventHandler<UpdateDetectedEventArgs>? UpdateDetected;
  public event EventHandler<DownloadFinishedEventArgs>? DownloadFinished;
  public event EventHandler<InstallUpdateFailureReason>? UpdateFailed;
  public event EventHandler<ItemDownloadProgressEventArgs>? DownloadMadeProgress;
  public event EventHandler? DownloadStarted;

  private SparkleUpdater? EnsureUpdater()
  {
    lock (_lock)
    {
      if (_disposed)
      {
        return null;
      }

      if (_sparkleUpdater != null)
      {
        return _sparkleUpdater;
      }

      Ed25519Checker signatureVerifier = new(SecurityMode.Strict, publicKeyFile: "NetSparkle_Ed25519.pub");

      SparkleUpdater updater = new(AppCastUrl, signatureVerifier);
      updater.UpdateDetected += (sender, eventArgs) => UpdateDetected?.Invoke(sender, eventArgs);
      updater.DownloadStarted += (sender, path) => DownloadStarted?.Invoke(this, EventArgs.Empty);
      updater.DownloadMadeProgress += TriggerUpdateMadeProgress;
      updater.DownloadFinished += (appCastItem, filePath) => DownloadFinished?.Invoke(this, new DownloadFinishedEventArgs(appCastItem, filePath));
      updater.InstallUpdateFailed += TriggerUpdateFailed;

      _sparkleUpdater = updater;
      return updater;
    }
  }

  public void CheckForUpdates()
  {
    EnsureUpdater()?.CheckForUpdatesQuietly();
  }

  private bool TriggerUpdateFailed(InstallUpdateFailureReason e, string? s)
  {
    UpdateFailed?.Invoke(this, e);
    return true;
  }

  private void TriggerUpdateMadeProgress(object s, AppCastItem i, ItemDownloadProgressEventArgs e)
  {
    DownloadMadeProgress?.Invoke(this, e);
  }

  public void StopUpdater()
  {
    SparkleUpdater? updater;
    lock (_lock)
    {
      updater = _sparkleUpdater;
      _sparkleUpdater = null;
      _disposed = true;
    }

    if (updater != null)
    {
      updater.StopLoop();
      updater.Dispose();
    }
  }

  public void Dispose()
  {
    StopUpdater();
    GC.SuppressFinalize(this);
  }

  public void DownloadLatest(AppCastItem updateDetails)
  {
    EnsureUpdater()?.InitAndBeginDownload(updateDetails);
  }
}

public class DownloadFinishedEventArgs(AppCastItem appCastItem, string filePath)
{
  public AppCastItem AppCastItem { get; set; } = appCastItem;
  public string FilePath { get; set; } = filePath;
}
