namespace BetterLyrics.Core.Interfaces.Services;

public interface IDeferredPersistenceService
{
    Task WaitForPendingWritesAsync();

    void Flush();
}
