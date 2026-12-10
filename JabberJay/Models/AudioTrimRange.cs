using System.Globalization;

namespace JabberJay.Models;

public sealed record AudioTrimRange(TimeSpan? Start, TimeSpan? End)
{
  public bool HasTrim => Start.HasValue || End.HasValue;

  public string ToYtDlpSection()
  {
    string startStr = Start.HasValue ? FormatSeconds(Start.Value) : "0";
    string endStr = End.HasValue ? FormatSeconds(End.Value) : "inf";
    return $"*{startStr}-{endStr}";
  }

  public static string FormatSeconds(TimeSpan time)
  {
    double totalSeconds = Math.Max(0.0, time.TotalSeconds);
    return totalSeconds.ToString("0.###", CultureInfo.InvariantCulture);
  }
}
