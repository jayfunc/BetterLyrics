using Microsoft.Windows.ApplicationModel.Resources;

namespace BetterLyrics.WinUI3.Widget;

internal static class WidgetProviderLocalization
{
    private static ResourceMap? _resourceMap;
    private static bool _resourceMapInitialized;

    public static string NothingPlaying => Get("WidgetNothingPlaying", "Nothing is playing");

    private static string Get(string key, string fallback)
    {
        try
        {
            if (!_resourceMapInitialized)
            {
                _resourceMapInitialized = true;
                _resourceMap = new ResourceManager().MainResourceMap.GetSubtree("Resources");
            }

            var value = _resourceMap?.TryGetValue(key)?.ValueAsString;
            return string.IsNullOrEmpty(value) ? fallback : value;
        }
        catch
        {
            return fallback;
        }
    }
}
