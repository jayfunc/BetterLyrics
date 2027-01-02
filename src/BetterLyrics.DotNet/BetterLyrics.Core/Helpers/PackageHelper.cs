namespace BetterLyrics.Core.Helpers;

public static class PackageHelper
{
    public static bool IsDevPackage
    {
        get
        {
#if WINDOWS
            try
            {
                return Windows.ApplicationModel.Package.Current.Id.Name.EndsWith(".Dev",
                    StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
#else
            return false;
#endif
        }
    }

    public static string? AppAumid
    {
        get
        {
#if WINDOWS
            try
            {
                return $"{Windows.ApplicationModel.Package.Current.Id.FamilyName}!App";
            }
            catch
            {
                return null;
            }
#else
            return null;
#endif
        }
    }
}
