namespace JabberJay.Controls;

public sealed class WaveformDrawable : IDrawable
{
  public const float HorizontalTrackPadding = 16f;
  public const float HandleVisualWidth = 14f;

  private static readonly Color AccentPrimary = Color.FromArgb("#5E5CE6");
  private static readonly Color AccentBright = Color.FromArgb("#818CF8");
  private static readonly Color SelectionOverlay = Color.FromArgb("#305E5CE6");
  private static readonly Color PlayheadColor = Color.FromArgb("#10B981");

  public float[] Peaks { get; set; } = [];
  public double StartFraction { get; set; } = 0.0;
  public double EndFraction { get; set; } = 1.0;
  public double? PlayheadFraction { get; set; }
  public bool IsLightTheme { get; set; }

  public void Draw(ICanvas canvas, RectF dirtyRect)
  {
    float width = dirtyRect.Width;
    float height = dirtyRect.Height;
    if (width <= HorizontalTrackPadding * 2 + 8 || height <= 8)
    {
      return;
    }

    canvas.SaveState();

    Color trackBg = IsLightTheme ? Color.FromArgb("#EEF0F4") : Color.FromArgb("#11151D");
    Color mutedBar = IsLightTheme ? Color.FromArgb("#6694A3B8") : Color.FromArgb("#80475569");
    Color activeBar = IsLightTheme ? AccentPrimary : AccentBright;

    float trackLeft = HorizontalTrackPadding;
    float trackWidth = width - HorizontalTrackPadding * 2;
    float trackTop = 4f;
    float trackHeight = height - 8f;

    // Background track
    canvas.FillColor = trackBg;
    canvas.FillRoundedRectangle(trackLeft, trackTop, trackWidth, trackHeight, 8f);

    float startX = trackLeft + (float)(Math.Clamp(StartFraction, 0.0, 1.0) * trackWidth);
    float endX = trackLeft + (float)(Math.Clamp(EndFraction, 0.0, 1.0) * trackWidth);
    if (endX < startX + 2f)
    {
      endX = Math.Min(trackLeft + trackWidth, startX + 2f);
    }

    // Active selection tint fill
    canvas.FillColor = SelectionOverlay;
    canvas.FillRectangle(startX, trackTop, endX - startX, trackHeight);

    // Waveform amplitude bars
    if (Peaks.Length > 0)
    {
      float centerY = trackTop + trackHeight / 2f;
      float maxHalfBar = Math.Max(4f, (trackHeight - 14f) / 2f);
      const float step = 4.5f;
      const float barWidth = 2.6f;

      for (float x = trackLeft + 3f; x < trackLeft + trackWidth - 3f; x += step)
      {
        float norm = (x - trackLeft) / trackWidth;
        int peakIdx = Math.Clamp((int)(norm * Peaks.Length), 0, Peaks.Length - 1);
        float amp = Math.Clamp(Peaks[peakIdx], 0.05f, 1.0f);
        float halfH = Math.Max(2f, amp * maxHalfBar);

        bool inSelection = x >= startX && x <= endX;
        canvas.FillColor = inSelection ? activeBar : mutedBar;
        canvas.FillRoundedRectangle(x, centerY - halfH, barWidth, halfH * 2f, 1.3f);
      }
    }

    // Selection top & bottom hairline rails
    canvas.FillColor = AccentPrimary;
    canvas.FillRectangle(startX, trackTop, endX - startX, 2f);
    canvas.FillRectangle(startX, trackTop + trackHeight - 2f, endX - startX, 2f);

    // Playhead indicator during live preview
    if (PlayheadFraction is double playFrac)
    {
      float playX = trackLeft + (float)(Math.Clamp(playFrac, 0.0, 1.0) * trackWidth);
      canvas.FillColor = PlayheadColor;
      canvas.FillRectangle(playX - 1f, trackTop + 2f, 2f, trackHeight - 4f);
      canvas.FillCircle(playX, trackTop + 4f, 3.5f);
    }

    // Left trim handle (hugs outer left edge of startX)
    float leftHandleX = Math.Max(0f, startX - HandleVisualWidth);
    DrawHandle(canvas, leftHandleX, trackTop - 1f, HandleVisualWidth, trackHeight + 2f);

    // Right trim handle (hugs outer right edge of endX)
    float rightHandleX = Math.Min(width - HandleVisualWidth, endX);
    DrawHandle(canvas, rightHandleX, trackTop - 1f, HandleVisualWidth, trackHeight + 2f);

    canvas.RestoreState();
  }

  private static void DrawHandle(ICanvas canvas, float x, float y, float w, float h)
  {
    canvas.FillColor = AccentPrimary;
    canvas.FillRoundedRectangle(x, y, w, h, 4f);

    canvas.FillColor = Colors.White;
    float gripHeight = Math.Max(12f, h * 0.36f);
    float gripY = y + (h - gripHeight) / 2f;
    canvas.FillRoundedRectangle(x + (w - 2f) / 2f, gripY, 2f, gripHeight, 1f);
  }
}
