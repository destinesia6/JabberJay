using JabberJay.Models;
using JabberJay.Services;

namespace JabberJay.Controls;

public partial class AudioTrimmerView : ContentView
{
  private enum DragTarget
  {
    None,
    StartHandle,
    EndHandle,
    Window
  }

  private readonly WaveformDrawable _drawable = new();
  private IAudioTrimService? _trimService;
  private string _sourcePath = string.Empty;
  private bool _deleteSourceWhenDone;
  private TimeSpan _totalDuration = TimeSpan.Zero;
  private double _startFraction;
  private double _endFraction = 1.0;
  private bool _isPreviewPlaying;
  private bool _resumePreviewAfterDrag;
  private DragTarget _dragTarget = DragTarget.None;
  private double _dragOriginFraction;
  private double _dragOriginStart;
  private double _dragOriginEnd;
  private CancellationTokenSource? _loadCts;
  private CancellationTokenSource? _previewCts;

  public event EventHandler<(string SourcePath, string PreferredName, AudioTrimRange? Trim, bool DeleteSourceWhenDone)>? TrimConfirmed;
  public event EventHandler<(string SourcePath, bool DeleteSourceWhenDone)>? TrimCancelled;

  public AudioTrimmerView()
  {
    InitializeComponent();
    WaveformView.Drawable = _drawable;

    Loaded += (_, _) =>
    {
      if (Application.Current != null)
      {
        Application.Current.RequestedThemeChanged -= OnAppThemeChanged;
        Application.Current.RequestedThemeChanged += OnAppThemeChanged;
      }
      SyncTheme();
    };

    Unloaded += (_, _) =>
    {
      if (Application.Current != null)
      {
        Application.Current.RequestedThemeChanged -= OnAppThemeChanged;
      }
      StopAndCleanup();
    };
  }

  private void OnAppThemeChanged(object? sender, AppThemeChangedEventArgs e)
  {
    SyncTheme();
  }

  private void SyncTheme()
  {
    _drawable.IsLightTheme = Application.Current?.RequestedTheme == AppTheme.Light;
    WaveformView.Invalidate();
  }

  public async Task LoadAsync(
    IAudioTrimService trimService,
    string sourcePath,
    bool deleteSourceWhenDone,
    string? initialDisplayName = null)
  {
    StopAndCleanup();

    _trimService = trimService;
    _sourcePath = sourcePath;
    _deleteSourceWhenDone = deleteSourceWhenDone;
    _startFraction = 0.0;
    _endFraction = 1.0;
    _totalDuration = TimeSpan.Zero;

    _drawable.Peaks = [];
    _drawable.StartFraction = 0.0;
    _drawable.EndFraction = 1.0;
    _drawable.PlayheadFraction = null;
    _drawable.IsLightTheme = Application.Current?.RequestedTheme == AppTheme.Light;

    SoundNameEntry.Text = string.IsNullOrWhiteSpace(initialDisplayName)
      ? Path.GetFileNameWithoutExtension(sourcePath)
      : initialDisplayName;

    LoadingLabel.IsVisible = true;
    UpdateTimeLabels();
    WaveformView.Invalidate();

    CancellationTokenSource cts = new();
    _loadCts = cts;

    try
    {
      Task<TimeSpan?> durationTask = trimService.GetDurationAsync(sourcePath, cts.Token);
      Task<float[]> peaksTask = trimService.GetWaveformPeaksAsync(sourcePath, 180, cts.Token);
      await Task.WhenAll(durationTask, peaksTask);

      if (cts.IsCancellationRequested || !string.Equals(_sourcePath, sourcePath, StringComparison.Ordinal))
      {
        return;
      }

      _totalDuration = durationTask.Result ?? TimeSpan.Zero;
      _drawable.Peaks = peaksTask.Result;
      LoadingLabel.IsVisible = false;
      UpdateTimeLabels();
      WaveformView.Invalidate();
    }
    catch (OperationCanceledException)
    {
    }
    catch
    {
      if (!cts.IsCancellationRequested)
      {
        LoadingLabel.IsVisible = false;
        _drawable.Peaks = CreateUniformFallback(180);
        WaveformView.Invalidate();
      }
    }
  }

  public void StopAndCleanup()
  {
    _loadCts?.Cancel();
    _loadCts?.Dispose();
    _loadCts = null;

    StopPreviewInternal();
  }

  private static float[] CreateUniformFallback(int count)
  {
    float[] arr = new float[count];
    Array.Fill(arr, 0.35f);
    return arr;
  }

  private double MinimumSelectionFraction =>
    _totalDuration.TotalSeconds > 0
      ? Math.Min(0.5, 0.15 / _totalDuration.TotalSeconds)
      : 0.05;

  private TimeSpan StartTime => TimeSpan.FromSeconds(_totalDuration.TotalSeconds * _startFraction);
  private TimeSpan EndTime => TimeSpan.FromSeconds(_totalDuration.TotalSeconds * _endFraction);

  private void UpdateTimeLabels()
  {
    TotalDurationLabel.Text = FormatFineTime(_totalDuration);
    StartTimeLabel.Text = FormatFineTime(StartTime);
    EndTimeLabel.Text = FormatFineTime(EndTime);

    TimeSpan clip = EndTime - StartTime;
    if (clip < TimeSpan.Zero) clip = TimeSpan.Zero;
    ClipDurationLabel.Text = $"Clip: {FormatFineTime(clip)}";
  }

  private static string FormatFineTime(TimeSpan ts)
  {
    if (ts < TimeSpan.Zero) ts = TimeSpan.Zero;
    int tenths = ts.Milliseconds / 100;
    return $"{(int)ts.TotalMinutes}:{ts.Seconds:D2}.{tenths}";
  }

  private void OnWaveformStart(object? sender, TouchEventArgs e)
  {
    if (e.Touches.Length == 0 || WaveformView.Width <= WaveformDrawable.HorizontalTrackPadding * 2)
    {
      return;
    }

    float width = (float)WaveformView.Width;
    float pad = WaveformDrawable.HorizontalTrackPadding;
    float trackWidth = width - pad * 2;
    float x = e.Touches[0].X;

    float startHandleCenter = pad + (float)(_startFraction * trackWidth) - WaveformDrawable.HandleVisualWidth / 2f;
    float endHandleCenter = pad + (float)(_endFraction * trackWidth) + WaveformDrawable.HandleVisualWidth / 2f;

    float distStart = Math.Abs(x - startHandleCenter);
    float distEnd = Math.Abs(x - endHandleCenter);

    double touchFrac = Math.Clamp((x - pad) / trackWidth, 0.0, 1.0);
    _dragOriginFraction = touchFrac;
    _dragOriginStart = _startFraction;
    _dragOriginEnd = _endFraction;

    if (distStart <= 32f && distStart <= distEnd)
    {
      _dragTarget = DragTarget.StartHandle;
    }
    else if (distEnd <= 32f)
    {
      _dragTarget = DragTarget.EndHandle;
    }
    else if (touchFrac > _startFraction && touchFrac < _endFraction)
    {
      _dragTarget = DragTarget.Window;
    }
    else if (distStart <= distEnd)
    {
      _dragTarget = DragTarget.StartHandle;
      ApplyHandleFraction(DragTarget.StartHandle, touchFrac);
    }
    else
    {
      _dragTarget = DragTarget.EndHandle;
      ApplyHandleFraction(DragTarget.EndHandle, touchFrac);
    }

    if (_isPreviewPlaying)
    {
      _resumePreviewAfterDrag = true;
      StopPreviewInternal();
    }
  }

  private void OnWaveformDrag(object? sender, TouchEventArgs e)
  {
    if (_dragTarget == DragTarget.None || e.Touches.Length == 0 || WaveformView.Width <= WaveformDrawable.HorizontalTrackPadding * 2)
    {
      return;
    }

    float width = (float)WaveformView.Width;
    float pad = WaveformDrawable.HorizontalTrackPadding;
    float trackWidth = width - pad * 2;
    double touchFrac = Math.Clamp((e.Touches[0].X - pad) / trackWidth, 0.0, 1.0);

    if (_dragTarget == DragTarget.Window)
    {
      double delta = touchFrac - _dragOriginFraction;
      double span = _dragOriginEnd - _dragOriginStart;
      double newStart = Math.Clamp(_dragOriginStart + delta, 0.0, 1.0 - span);
      _startFraction = newStart;
      _endFraction = newStart + span;
      SyncDrawableSelection();
    }
    else
    {
      ApplyHandleFraction(_dragTarget, touchFrac);
    }
  }

  private void OnWaveformEnd(object? sender, TouchEventArgs e)
  {
    FinishWaveformDrag();
  }

  private void OnWaveformCancel(object? sender, EventArgs e)
  {
    FinishWaveformDrag();
  }

  private void FinishWaveformDrag()
  {
    _dragTarget = DragTarget.None;
    if (_resumePreviewAfterDrag)
    {
      _resumePreviewAfterDrag = false;
      StartPreviewInternal();
    }
  }

  private void ApplyHandleFraction(DragTarget target, double fraction)
  {
    double minSpan = MinimumSelectionFraction;
    if (target == DragTarget.StartHandle)
    {
      _startFraction = Math.Clamp(fraction, 0.0, Math.Max(0.0, _endFraction - minSpan));
    }
    else if (target == DragTarget.EndHandle)
    {
      _endFraction = Math.Clamp(fraction, Math.Min(1.0, _startFraction + minSpan), 1.0);
    }

    SyncDrawableSelection();
  }

  private void SyncDrawableSelection()
  {
    _drawable.StartFraction = _startFraction;
    _drawable.EndFraction = _endFraction;
    UpdateTimeLabels();
    WaveformView.Invalidate();
  }

  private void NudgeStart(double deltaSeconds)
  {
    if (_totalDuration.TotalSeconds <= 0) return;
    double deltaFrac = deltaSeconds / _totalDuration.TotalSeconds;
    bool wasPlaying = _isPreviewPlaying;
    if (wasPlaying) StopPreviewInternal();
    ApplyHandleFraction(DragTarget.StartHandle, _startFraction + deltaFrac);
    if (wasPlaying) StartPreviewInternal();
  }

  private void NudgeEnd(double deltaSeconds)
  {
    if (_totalDuration.TotalSeconds <= 0) return;
    double deltaFrac = deltaSeconds / _totalDuration.TotalSeconds;
    bool wasPlaying = _isPreviewPlaying;
    if (wasPlaying) StopPreviewInternal();
    ApplyHandleFraction(DragTarget.EndHandle, _endFraction + deltaFrac);
    if (wasPlaying) StartPreviewInternal();
  }

  private void OnNudgeStartMinus(object? sender, TappedEventArgs e) => NudgeStart(-0.1);
  private void OnNudgeStartPlus(object? sender, TappedEventArgs e) => NudgeStart(0.1);
  private void OnNudgeEndMinus(object? sender, TappedEventArgs e) => NudgeEnd(-0.1);
  private void OnNudgeEndPlus(object? sender, TappedEventArgs e) => NudgeEnd(0.1);

  private void OnResetClicked(object? sender, TappedEventArgs e)
  {
    bool wasPlaying = _isPreviewPlaying;
    if (wasPlaying) StopPreviewInternal();
    _startFraction = 0.0;
    _endFraction = 1.0;
    SyncDrawableSelection();
    if (wasPlaying) StartPreviewInternal();
  }

  private void OnPreviewClicked(object? sender, TappedEventArgs e)
  {
    if (_isPreviewPlaying)
    {
      StopPreviewInternal();
    }
    else
    {
      StartPreviewInternal();
    }
  }

  private void StartPreviewInternal()
  {
    if (_trimService == null || string.IsNullOrEmpty(_sourcePath))
    {
      return;
    }

    StopPreviewInternal();

    CancellationTokenSource cts = new();
    _previewCts = cts;
    _isPreviewPlaying = true;
    UpdatePreviewButtonAppearance();

    TimeSpan start = StartTime;
    TimeSpan end = EndTime;
    double totalSec = _totalDuration.TotalSeconds;

    _ = _trimService.StartPreviewAsync(
      _sourcePath,
      start,
      end,
      onPositionChanged: pos =>
      {
        if (cts.IsCancellationRequested || totalSec <= 0) return;
        double frac = Math.Clamp(pos.TotalSeconds / totalSec, 0.0, 1.0);
        MainThread.BeginInvokeOnMainThread(() =>
        {
          if (!cts.IsCancellationRequested && _isPreviewPlaying)
          {
            _drawable.PlayheadFraction = frac;
            WaveformView.Invalidate();
          }
        });
      },
      onEnded: () =>
      {
        MainThread.BeginInvokeOnMainThread(() =>
        {
          if (!cts.IsCancellationRequested && ReferenceEquals(_previewCts, cts))
          {
            _isPreviewPlaying = false;
            UpdatePreviewButtonAppearance();
            _drawable.PlayheadFraction = null;
            WaveformView.Invalidate();
          }
        });
      },
      cts.Token);
  }

  private void StopPreviewInternal()
  {
    _previewCts?.Cancel();
    _previewCts?.Dispose();
    _previewCts = null;

    _trimService?.StopPreview();
    _isPreviewPlaying = false;
    UpdatePreviewButtonAppearance();
    _drawable.PlayheadFraction = null;
    WaveformView.Invalidate();
  }

  private void UpdatePreviewButtonAppearance()
  {
    if (_isPreviewPlaying)
    {
      PreviewButtonLabel.Text = "\u25A0  Stop";
      PreviewHoverBehavior.HoverColorLight = ResolveColor("PreviewStopHoverColorLight", "#A63B3F");
      PreviewHoverBehavior.HoverColorDark = ResolveColor("PreviewStopHoverColorDark", "#BA484D");
      PreviewHoverBehavior.PressColorLight = ResolveColor("PreviewStopPressColorLight", "#923236");
      PreviewHoverBehavior.PressColorDark = ResolveColor("PreviewStopPressColorDark", "#8F3338");
      PreviewHoverBehavior.NormalColorLight = ResolveColor("PreviewStopColorLight", "#B84448");
      PreviewHoverBehavior.NormalColorDark = ResolveColor("PreviewStopColorDark", "#A63D42");
    }
    else
    {
      PreviewButtonLabel.Text = "\u25B6  Preview";
      PreviewHoverBehavior.HoverColorLight = ResolveColor("PreviewPlayHoverColorLight", "#266B4E");
      PreviewHoverBehavior.HoverColorDark = ResolveColor("PreviewPlayHoverColorDark", "#317E5F");
      PreviewHoverBehavior.PressColorLight = ResolveColor("PreviewPlayPressColorLight", "#1F5940");
      PreviewHoverBehavior.PressColorDark = ResolveColor("PreviewPlayPressColorDark", "#205740");
      PreviewHoverBehavior.NormalColorLight = ResolveColor("PreviewPlayColorLight", "#2D7D5C");
      PreviewHoverBehavior.NormalColorDark = ResolveColor("PreviewPlayColorDark", "#286B50");
    }
  }

  private static Color ResolveColor(string resourceKey, string fallbackHex) =>
    Application.Current?.Resources.TryGetValue(resourceKey, out object? val) == true && val is Color c
      ? c
      : Color.FromArgb(fallbackHex);

  public void Cancel() => OnCancelClicked(null, EventArgs.Empty as TappedEventArgs ?? new TappedEventArgs(null));

  private void OnCancelClicked(object? sender, TappedEventArgs e)
  {
    string sourcePath = _sourcePath;
    bool deleteSource = _deleteSourceWhenDone;
    StopAndCleanup();
    _sourcePath = string.Empty;
    TrimCancelled?.Invoke(this, (sourcePath, deleteSource));
  }

  private void OnAddSoundClicked(object? sender, TappedEventArgs e)
  {
    string sourcePath = _sourcePath;
    if (string.IsNullOrEmpty(sourcePath))
    {
      return;
    }

    bool deleteSource = _deleteSourceWhenDone;
    string preferredName = SoundNameEntry.Text?.Trim() ?? Path.GetFileNameWithoutExtension(sourcePath);
    if (string.IsNullOrWhiteSpace(preferredName))
    {
      preferredName = Path.GetFileNameWithoutExtension(sourcePath);
    }

    AudioTrimRange? trim = null;
    if (_totalDuration > TimeSpan.Zero && (_startFraction > 0.001 || _endFraction < 0.999))
    {
      trim = new AudioTrimRange(
        _startFraction > 0.001 ? StartTime : null,
        _endFraction < 0.999 ? EndTime : null);
    }

    StopAndCleanup();
    _sourcePath = string.Empty;
    TrimConfirmed?.Invoke(this, (sourcePath, preferredName, trim, deleteSource));
  }
}
