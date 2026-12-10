using System.Globalization;
using JabberJay.Models;

namespace JabberJay.Helpers;

public static class TimestampParser
{
  public static bool TryParseRange(string? startText, string? endText, out AudioTrimRange? range, out string? error)
  {
    range = null;
    error = null;

    if (!TryParseTimestamp(startText, out TimeSpan? start))
    {
      error = "Invalid start time. Use seconds or mm:ss (e.g. 12 or 0:12).";
      return false;
    }

    if (!TryParseTimestamp(endText, out TimeSpan? end))
    {
      error = "Invalid end time. Use seconds or mm:ss (e.g. 18 or 0:18).";
      return false;
    }

    if (!start.HasValue && !end.HasValue)
    {
      return true;
    }

    if (start.HasValue && end.HasValue && end.Value <= start.Value)
    {
      error = "End time must be after start time.";
      return false;
    }

    range = new AudioTrimRange(start, end);
    return true;
  }

  public static bool TryParseTimestamp(string? text, out TimeSpan? result)
  {
    result = null;
    if (string.IsNullOrWhiteSpace(text))
    {
      return true;
    }

    string trimmed = text.Trim();
    string[] parts = trimmed.Split(':');
    if (parts.Length > 3)
    {
      return false;
    }

    double totalSeconds;
    if (parts.Length == 1)
    {
      if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out totalSeconds))
      {
        return false;
      }
    }
    else if (parts.Length == 2)
    {
      if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int minutes) || minutes < 0 ||
          !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) || seconds < 0)
      {
        return false;
      }

      totalSeconds = minutes * 60.0 + seconds;
    }
    else
    {
      if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int hours) || hours < 0 ||
          !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int minutes) || minutes < 0 ||
          !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) || seconds < 0)
      {
        return false;
      }

      totalSeconds = hours * 3600.0 + minutes * 60.0 + seconds;
    }

    if (!double.IsFinite(totalSeconds) || totalSeconds < 0 || totalSeconds > TimeSpan.MaxValue.TotalSeconds - 1)
    {
      return false;
    }

    result = TimeSpan.FromSeconds(totalSeconds);
    return true;
  }

  public static string FormatTime(TimeSpan duration)
  {
    if (duration <= TimeSpan.Zero)
    {
      return "0:00";
    }

    int totalSeconds = Math.Max(0, (int)Math.Round(duration.TotalSeconds));
    int hours = totalSeconds / 3600;
    int minutes = (totalSeconds % 3600) / 60;
    int seconds = totalSeconds % 60;
    return hours > 0 ? $"{hours}:{minutes:D2}:{seconds:D2}" : $"{minutes}:{seconds:D2}";
  }
}
