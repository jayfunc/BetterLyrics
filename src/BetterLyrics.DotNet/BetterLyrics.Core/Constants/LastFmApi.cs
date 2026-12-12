namespace BetterLyrics.Core.Constants;

public static class LastFmApi
{
    // According to https://support.last.fm/t/api-keys-will-require-pro-from-1st-december/121030
    // Read APIs require a Pro subscription for the key owner from 1st December 2026.
    // The built-in key is upload-only (scrobbling); users can switch to their own Pro key and shared secret for read features.
    public const string ApiKeyCredentialKey = "LastFMApiKey";
    public const string SharedSecretCredentialKey = "LastFMSharedSecret";
    public const string SessionKeyCredentialKey = "LastFMSessionKey";

    public const string UnAuthUrl = "https://www.last.fm/settings/applications";
}
