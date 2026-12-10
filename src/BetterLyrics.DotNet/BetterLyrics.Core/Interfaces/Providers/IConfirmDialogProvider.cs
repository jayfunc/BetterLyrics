namespace BetterLyrics.Core.Interfaces.Providers;

public interface IConfirmDialogProvider
{
    Task<bool> ShowConfirmAsync(string title, string content);
}
