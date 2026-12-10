using System.Buffers;

namespace JabberJay.Services;

public class SoundLibraryService : ISoundLibraryService
{
  private static readonly SearchValues<char> InvalidFileNameChars = SearchValues.Create(Path.GetInvalidFileNameChars());

  public string SoundsDirectory { get; }

  public SoundLibraryService(ISettingsStore settingsStore)
  {
    SoundsDirectory = settingsStore.SoundsDirectory;
  }

  public static bool IsSupportedAudioFile(string? path) =>
    !string.IsNullOrWhiteSpace(path) &&
    (path.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) ||
     path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ||
     path.EndsWith(".mpeg", StringComparison.OrdinalIgnoreCase) ||
     path.EndsWith(".m4a", StringComparison.OrdinalIgnoreCase) ||
     path.EndsWith(".aac", StringComparison.OrdinalIgnoreCase) ||
     path.EndsWith(".flac", StringComparison.OrdinalIgnoreCase));

  public List<string> GetPlayableSoundFiles()
  {
    if (!Directory.Exists(SoundsDirectory))
    {
      Directory.CreateDirectory(SoundsDirectory);
      return [];
    }

    List<string> files = [];
    foreach (string file in Directory.EnumerateFiles(SoundsDirectory))
    {
      if (IsSupportedAudioFile(file))
      {
        files.Add(file);
      }
    }

    return files;
  }

  public List<string> GetShareableSoundFiles()
  {
    return GetPlayableSoundFiles();
  }

  public string GetUniqueSoundPath(string baseNameWithoutExtension, string extension)
  {
    if (!Directory.Exists(SoundsDirectory))
    {
      Directory.CreateDirectory(SoundsDirectory);
    }

    string normalizedExt = string.IsNullOrWhiteSpace(extension)
      ? ".mp3"
      : (extension.StartsWith('.') ? extension : "." + extension);

    string cleanBase = SanitizeFileName(baseNameWithoutExtension).Trim().TrimEnd('.');
    if (string.IsNullOrWhiteSpace(cleanBase))
    {
      cleanBase = "sound";
    }

    string candidate = Path.Combine(SoundsDirectory, cleanBase + normalizedExt);
    if (!File.Exists(candidate))
    {
      return candidate;
    }

    int suffix = 2;
    do
    {
      candidate = Path.Combine(SoundsDirectory, $"{cleanBase} ({suffix++}){normalizedExt}");
    }
    while (File.Exists(candidate));

    return candidate;
  }

  public string AddSoundFile(string sourceFilePath)
  {
    if (!Directory.Exists(SoundsDirectory))
    {
      Directory.CreateDirectory(SoundsDirectory);
    }

    string fileName = Path.GetFileName(sourceFilePath);
    string sanitizedFileName = SanitizeFileName(fileName);
    string destinationFilePath = Path.Combine(SoundsDirectory, sanitizedFileName);

    if (string.Equals(Path.GetFullPath(sourceFilePath), Path.GetFullPath(destinationFilePath), StringComparison.OrdinalIgnoreCase))
    {
      return destinationFilePath;
    }

    if (File.Exists(destinationFilePath))
    {
      string baseName = Path.GetFileNameWithoutExtension(sanitizedFileName);
      string extension = Path.GetExtension(sanitizedFileName);
      int suffix = 2;
      do
      {
        destinationFilePath = Path.Combine(SoundsDirectory, $"{baseName} ({suffix++}){extension}");
      }
      while (File.Exists(destinationFilePath));
    }

    File.Copy(sourceFilePath, destinationFilePath, overwrite: false);
    return destinationFilePath;
  }

  public string RenameSoundFile(string currentFilePath, string newNameWithoutExtension)
  {
    string extension = Path.GetExtension(currentFilePath);
    if (string.IsNullOrEmpty(extension))
    {
      extension = currentFilePath.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) ? ".mp3" : ".wav";
    }

    string sanitizedName = SanitizeFileName(newNameWithoutExtension).Trim().TrimEnd('.');
    if (string.IsNullOrWhiteSpace(sanitizedName))
    {
      throw new ArgumentException("Sound name cannot be empty.");
    }

    string newPath = Path.Combine(SoundsDirectory, sanitizedName + extension);
    if (!string.Equals(currentFilePath, newPath, StringComparison.OrdinalIgnoreCase))
    {
      if (File.Exists(newPath))
      {
        throw new IOException($"A sound named '{sanitizedName}' already exists.");
      }

      File.Move(currentFilePath, newPath);
    }
    return newPath;
  }

  public void DeleteSoundFile(string filePath)
  {
    if (File.Exists(filePath))
    {
      File.Delete(filePath);
    }
  }

  private static string SanitizeFileName(string name)
  {
    if (name.AsSpan().IndexOfAny(InvalidFileNameChars) < 0)
    {
      return name;
    }

    return string.Create(name.Length, name, static (dest, src) =>
    {
      for (int i = 0; i < src.Length; i++)
      {
        char c = src[i];
        dest[i] = InvalidFileNameChars.Contains(c) ? '_' : c;
      }
    });
  }
}
