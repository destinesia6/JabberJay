namespace JabberJay.Services;

public class DialogService : IDialogService
{
  private static Page? GetActivePage() =>
    Shell.Current?.CurrentPage
    ?? Shell.Current
    ?? Application.Current?.Windows.FirstOrDefault()?.Page;

  public Task ShowAlertAsync(string title, string message, string cancel = "OK")
  {
    return MainThread.InvokeOnMainThreadAsync(() =>
    {
      Page? page = GetActivePage();
      return page != null ? page.DisplayAlert(title, message, cancel) : Task.CompletedTask;
    });
  }

  public Task<bool> ShowConfirmAsync(string title, string message, string accept = "Yes", string cancel = "No")
  {
    return MainThread.InvokeOnMainThreadAsync(() =>
    {
      Page? page = GetActivePage();
      return page != null ? page.DisplayAlert(title, message, accept, cancel) : Task.FromResult(false);
    });
  }

  public Task<string?> ShowPromptAsync(string title, string message, string accept = "OK", string cancel = "Cancel")
  {
    return MainThread.InvokeOnMainThreadAsync(() =>
    {
      Page? page = GetActivePage();
      return page != null
        ? page.DisplayPromptAsync(title, message, accept, cancel)
        : Task.FromResult<string?>(null);
    });
  }
}
