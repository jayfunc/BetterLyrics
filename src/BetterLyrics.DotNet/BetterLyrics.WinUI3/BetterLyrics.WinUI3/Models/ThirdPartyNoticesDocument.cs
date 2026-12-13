using System.Collections.Generic;

namespace BetterLyrics.WinUI3.Models;

public sealed class ThirdPartyNoticesDocument
{
    public List<ThirdPartyPackageItem> Packages { get; set; } = [];
    public List<ThirdPartyLicenseSection> Sections { get; set; } = [];
}

public sealed class ThirdPartyPackageItem
{
    public string Id { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string License { get; set; } = string.Empty;
    public string Copyright { get; set; } = string.Empty;
    public string Project { get; set; } = string.Empty;

    public string DisplayName => string.IsNullOrEmpty(Version) ? Id : $"{Id}  {Version}";
    public bool HasProject => !string.IsNullOrEmpty(Project);
}

public sealed class ThirdPartyLicenseSection
{
    public string Title { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
}
