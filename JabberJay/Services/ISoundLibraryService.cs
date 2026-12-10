namespace JabberJay.Services;

public interface ISoundLibraryService
{
  string SoundsDirectory { get; }
  List<string> GetPlayableSoundFiles();
  List<string> GetShareableSoundFiles();
  string GetUniqueSoundPath(string baseNameWithoutExtension, string extension);
  string AddSoundFile(string sourceFilePath);
  string RenameSoundFile(string currentFilePath, string newNameWithoutExtension);
  void DeleteSoundFile(string filePath);
}
