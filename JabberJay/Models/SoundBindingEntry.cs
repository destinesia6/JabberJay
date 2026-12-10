namespace JabberJay.Models;

public class SoundBindingEntry
{
  public string? Binding { get; set; }
  public int Volume { get; set; } = 100;
  public bool IsFavorite { get; set; }
}
