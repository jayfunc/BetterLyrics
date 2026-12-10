namespace BetterLyrics.Sdk.Interfaces.Plugins;

/// <summary>
/// AI capability provided by a plugin so other plugins can share one model/session.
/// The host exposes it through <see cref="IPluginContext.AIService"/>.
/// </summary>
public interface IAIService
{
    /// <summary>
    /// Sends a system/user prompt pair and returns the generated text.
    /// </summary>
    Task<string> ChatAsync(string systemPrompt, string userPrompt);

    /// <summary>
    /// Cancellable overload. The default implementation ignores <paramref name="token"/>;
    /// implement it when the underlying inference engine supports cancellation.
    /// </summary>
    Task<string> ChatAsync(string systemPrompt, string userPrompt, CancellationToken token)
        => ChatAsync(systemPrompt, userPrompt);
}
