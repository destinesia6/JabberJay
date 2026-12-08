namespace JabberJay.Services;

public class DialogService : IDialogService
{
  private static readonly SemaphoreSlim DialogLock = new(1, 1);

  private static Page? GetActivePage() =>
    Shell.Current?.CurrentPage
    ?? Shell.Current
    ?? Application.Current?.Windows.FirstOrDefault()?.Page;

  public async Task ShowAlertAsync(string title, string message, string cancel = "OK")
  {
    await RunDialogAsync(async page =>
    {
      await page.DisplayAlert(title, message, cancel);
      return true;
    }, false);
  }

  public Task<bool> ShowConfirmAsync(string title, string message, string accept = "Yes", string cancel = "No") =>
    RunDialogAsync(page => page.DisplayAlert(title, message, accept, cancel), false);

  public Task<string?> ShowPromptAsync(string title, string message, string accept = "OK", string cancel = "Cancel") =>
    RunDialogAsync(page => page.DisplayPromptAsync(title, message, accept, cancel), null);

  private static async Task<T> RunDialogAsync<T>(Func<Page, Task<T>> showDialog, T fallback)
  {
    await DialogLock.WaitAsync();
    try
    {
      return await MainThread.InvokeOnMainThreadAsync(async () =>
      {
#if WINDOWS
        if (!JabberJay.Platforms.Windows.AppClosingHandler.IsWindowVisible)
        {
          return fallback;
        }
#endif
        Page? page = GetActivePage();
        if (page is not { IsLoaded: true, Handler: not null })
        {
          return fallback;
        }

        return await showDialog(page);
      });
    }
    finally
    {
      DialogLock.Release();
    }
  }
}
