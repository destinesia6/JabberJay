using NetSparkleUpdater.Enums;
using NetSparkleUpdater.SignatureVerifiers;
using NetSparkleUpdater;
using NetSparkleUpdater.AppCastHandlers;
using NetSparkleUpdater.Events;

namespace JabberJay.Services;

public class Updater : IDisposable
{
  private readonly SparkleUpdater _sparkleUpdater;

  public event EventHandler<UpdateDetectedEventArgs>? UpdateDetected;
  public event EventHandler<DownloadFinishedEventArgs>? DownloadFinished;
  public event EventHandler<InstallUpdateFailureReason>? UpdateFailed;
  public event EventHandler<ItemDownloadProgressEventArgs>? DownloadMadeProgress;
  public event EventHandler? DownloadStarted;

  public Updater()
  {
    const string appCastUrl = "https://destinesia6.github.io/JabberJay/appcast.xml";

    Ed25519Checker signatureVerifier = new(SecurityMode.Strict, publicKeyFile: "NetSparkle_Ed25519.pub");

    _sparkleUpdater = new SparkleUpdater(appCastUrl, signatureVerifier);
    _sparkleUpdater.UpdateDetected += (sender, eventArgs) => UpdateDetected?.Invoke(sender, eventArgs);
    _sparkleUpdater.DownloadStarted += (sender, path) => DownloadStarted?.Invoke(this, EventArgs.Empty);
    _sparkleUpdater.DownloadMadeProgress += TriggerUpdateMadeProgress;
    _sparkleUpdater.DownloadFinished += (appCastItem, filePath) => DownloadFinished?.Invoke(this, new DownloadFinishedEventArgs(appCastItem, filePath));
    _sparkleUpdater.InstallUpdateFailed += TriggerUpdateFailed;
  }

  public void CheckForUpdates()
  {
    _sparkleUpdater.CheckForUpdatesQuietly();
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
    _sparkleUpdater.StopLoop();
    _sparkleUpdater.Dispose();
  }

  public void Dispose()
  {
    StopUpdater();
    GC.SuppressFinalize(this);
  }

  public void DownloadLatest(AppCastItem updateDetails)
  {
    _sparkleUpdater.InitAndBeginDownload(updateDetails);
  }
}

public class DownloadFinishedEventArgs(AppCastItem appCastItem, string filePath)
{
  public AppCastItem AppCastItem { get; set; } = appCastItem;
  public string FilePath { get; set; } = filePath;
}
