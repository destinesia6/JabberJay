namespace JabberJay.Services;

public class SoundLibraryService : ISoundLibraryService
{
  public string SoundsDirectory { get; }

  public SoundLibraryService(ISettingsStore settingsStore)
  {
    SoundsDirectory = settingsStore.SoundsDirectory;
  }

  public List<string> GetPlayableSoundFiles()
  {
    if (!Directory.Exists(SoundsDirectory))
    {
      Directory.CreateDirectory(SoundsDirectory);
      return [];
    }

    List<string> files = GetShareableSoundFiles();
    files.AddRange(Directory.GetFiles(SoundsDirectory, "*.mpeg"));
    return files;
  }

  public List<string> GetShareableSoundFiles()
  {
    if (!Directory.Exists(SoundsDirectory))
    {
      Directory.CreateDirectory(SoundsDirectory);
      return [];
    }

    return Directory.EnumerateFiles(SoundsDirectory, "*.*")
      .Where(file => file.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) ||
                     file.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
      .ToList();
  }

  public string AddSoundFile(string sourceFilePath)
  {
    if (!Directory.Exists(SoundsDirectory))
    {
      Directory.CreateDirectory(SoundsDirectory);
    }

    string fileName = Path.GetFileName(sourceFilePath);
    string sanitizedFileName = string.Join("_", fileName.Split(Path.GetInvalidFileNameChars()));
    string destinationFilePath = Path.Combine(SoundsDirectory, sanitizedFileName);
    File.Copy(sourceFilePath, destinationFilePath, overwrite: true);
    return destinationFilePath;
  }

  public string RenameSoundFile(string currentFilePath, string newNameWithoutExtension)
  {
    string extension = Path.GetExtension(currentFilePath);
    if (string.IsNullOrEmpty(extension))
    {
      extension = currentFilePath.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) ? ".mp3" : ".wav";
    }

    string sanitizedName = string.Join("_", newNameWithoutExtension.Split(Path.GetInvalidFileNameChars()));
    string newPath = Path.Combine(SoundsDirectory, sanitizedName + extension);
    if (!string.Equals(currentFilePath, newPath, StringComparison.OrdinalIgnoreCase))
    {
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
}
