namespace BetterLyrics.Core.Interfaces.Providers;

public interface INdiOutputProvider
{
    bool IsRuntimeAvailable { get; }
    bool IsActive { get; }
    string SourceName { get; }
    bool TryInitialize(string sourceName, int frameRate);
    void SendTexture(object renderTarget);
    void Close();
}
