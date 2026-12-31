using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models.Settings;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class RemoteServerConfigControl : UserControl
{
    private readonly FileSourceType _fileSourceType;
    private readonly ILocalizationService _localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
    private readonly IFilePickerProvider _filePickerProvider = Ioc.Default.GetRequiredService<IFilePickerProvider>();

    public RemoteServerConfigControl(FileSourceType fileSourceType)
    {
        InitializeComponent();
        _fileSourceType = fileSourceType;

        SetupDefaults();
        ConfigureDropTargets();
        CheckPathForWarning();
    }

    private void SetupDefaults()
    {
        var dropHintKey = _fileSourceType switch
        {
            FileSourceType.Local => "RemoteServerConfigControlDropHintLocal",
            FileSourceType.FTP => "RemoteServerConfigControlDropHintFtp",
            _ => "RemoteServerConfigControlDropHintRemote",
        };
        DropHintText.Text = _localizationService.GetLocalizedString(dropHintKey);

        if (_fileSourceType == FileSourceType.Local)
        {
            RemoteFieldsPanel.Visibility = Visibility.Collapsed;
            AuthFieldsPanel.Visibility = Visibility.Collapsed;

            BrowseButton.Visibility = Visibility.Visible;

            PathBox.PlaceholderText = @"D:\Music";
        }
        else
        {
            BrowseButton.Visibility = Visibility.Collapsed;
            RemoteFieldsPanel.Visibility = Visibility.Visible;
            AuthFieldsPanel.Visibility = Visibility.Visible;

            switch (_fileSourceType)
            {
                case FileSourceType.SMB:
                    PortBox.Value = 445;
                    PathBox.PlaceholderText = "SharedMusic";
                    break;
                case FileSourceType.FTP:
                    PortBox.Value = 21;
                    PathBox.PlaceholderText = "/pub/music";
                    break;
                case FileSourceType.WebDAV:
                    PortBox.Value = 80;
                    PathBox.PlaceholderText = "/dav/music";
                    break;
            }
        }
    }

    private string GetScheme()
    {
        var scheme = string.Empty;
        switch (_fileSourceType)
        {
            case FileSourceType.SMB:
                scheme = "smb";
                break;
            case FileSourceType.FTP:
                scheme = "ftp";
                break;
            case FileSourceType.WebDAV:
                scheme = "https";
                break;
        }

        return scheme;
    }

    public MediaFolder GetConfig()
    {
        var finalName = HostBox.Text.Trim();

        if (_fileSourceType == FileSourceType.Local)
        {
            if (string.IsNullOrWhiteSpace(PathBox.Text))
            {
                throw new ArgumentException(
                    _localizationService.GetLocalizedString("RemoteServerConfigControlPathRequired"));
            }

            if (!string.IsNullOrWhiteSpace(NameBox.Text))
            {
                finalName = NameBox.Text.Trim();
            }
            else
            {
                finalName = PathBox.Text.TrimEnd(Path.DirectorySeparatorChar);
            }

            return new MediaFolder
            {
                Name = finalName,
                SourceType = FileSourceType.Local,
                UriScheme = "file",
                UriPath = PathBox.Text.Trim()
            };
        }

        if (string.IsNullOrWhiteSpace(HostBox.Text))
        {
            throw new ArgumentException(
                _localizationService.GetLocalizedString("RemoteServerConfigControlServerAddressRequired"));
        }

        if (!string.IsNullOrWhiteSpace(NameBox.Text))
        {
            finalName = NameBox.Text.Trim();
        }
        else
        {
            finalName = $"{_fileSourceType} - {HostBox.Text}";
        }

        var scheme = GetScheme();

        var folder = new MediaFolder
        {
            Name = finalName,
            SourceType = _fileSourceType,

            UriScheme = scheme,
            UriHost = HostBox.Text.Trim(), // ȥ����β�ո�
            UriPort = (int)PortBox.Value,

            UriPath = PathBox.Text.Trim(),

            UserName = UserBox.Text.Trim(),
            Password = PwdBox.Password
        };

        return folder;
    }

    public void ShowError(string? message)
    {
        ErrorInfoBar.Message = message;
        ErrorInfoBar.IsOpen = !string.IsNullOrWhiteSpace(message);
    }

    public void SetProgressBarVisibility(Visibility visibility)
    {
        ProgressBar.Visibility = visibility;
    }

    private void CheckPathForWarning()
    {
        var path = PathBox.Text?.Trim();

        var isSymbolRoot = string.IsNullOrEmpty(path) ||
                           path == "/" ||
                           path == "\\";

        var isDriveRoot = false;
        if (!string.IsNullOrEmpty(path))
        {
            var normalized = path.TrimEnd('\\', '/');
            isDriveRoot = normalized.EndsWith(":") && normalized.Length == 2;
        }

        var isRoot = isSymbolRoot || isDriveRoot;

        if (isRoot)
        {
            PathWarningBar.Message = _localizationService.GetLocalizedString("FileSystemServiceRootDirectoryWarning");
            PathWarningBar.IsOpen = true;
        }
        else
        {
            PathWarningBar.IsOpen = false;
        }
    }

    private void PathBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        CheckPathForWarning();
    }

    private void ConfigureDropTargets()
    {
        UIElement[] targets = [RootGrid, NameBox, HostBox, PortBox, PathBox, UserBox, PwdBox, BrowseButton];
        foreach (var target in targets)
        {
            target.AllowDrop = true;
            target.DragEnter += DropTarget_DragOver;
            target.DragOver += DropTarget_DragOver;
            target.DragLeave += DropTarget_DragLeave;
            target.Drop += DropTarget_Drop;
        }
    }

    private bool CanAcceptDrop(DragEventArgs e)
    {
        var hasStorageItems = e.DataView.Contains(StandardDataFormats.StorageItems);
        var hasText = e.DataView.Contains(StandardDataFormats.Text) ||
                      e.DataView.Contains(StandardDataFormats.WebLink);

        return _fileSourceType switch
        {
            FileSourceType.Local => hasStorageItems,
            FileSourceType.SMB or FileSourceType.WebDAV => hasStorageItems || hasText,
            FileSourceType.FTP => hasText,
            _ => false,
        };
    }

    private void DropTarget_DragOver(object sender, DragEventArgs e)
    {
        if (!CanAcceptDrop(e))
        {
            e.AcceptedOperation = DataPackageOperation.None;
            return;
        }

        e.AcceptedOperation = DataPackageOperation.Copy;
        e.Handled = true;
        e.DragUIOverride.IsCaptionVisible = false;
        SetPathDropHighlight(true);
    }

    private void DropTarget_DragLeave(object sender, DragEventArgs e)
    {
        SetPathDropHighlight(false);
    }

    private async void DropTarget_Drop(object sender, DragEventArgs e)
    {
        if (!CanAcceptDrop(e))
        {
            return;
        }

        e.Handled = true;
        SetPathDropHighlight(false);

        if (_fileSourceType == FileSourceType.Local)
        {
            var path = await GetDroppedFolderPathAsync(e);
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            PathBox.Text = path;
            ShowError(null);
            return;
        }

        var hasStorageItems = e.DataView.Contains(StandardDataFormats.StorageItems);
        if (hasStorageItems && _fileSourceType == FileSourceType.SMB)
        {
            var path = await GetDroppedFolderPathAsync(e);
            if (!string.IsNullOrEmpty(path) && TryApplySmbTarget(path))
            {
                ShowError(null);
                return;
            }
        }
        else if (hasStorageItems && _fileSourceType == FileSourceType.WebDAV)
        {
            var path = await GetDroppedFolderPathAsync(e);
            if (!string.IsNullOrEmpty(path) && TryApplyWebDavFolderPath(path))
            {
                ShowError(null);
                return;
            }
        }

        var droppedText = await GetDroppedTextAsync(e);
        if (string.IsNullOrWhiteSpace(droppedText))
        {
            return;
        }

        if (TryApplyDroppedText(droppedText))
        {
            ShowError(null);
        }
    }

    private static async Task<string?> GetDroppedFolderPathAsync(DragEventArgs e)
    {
        IReadOnlyList<IStorageItem> items;
        try
        {
            items = await e.DataView.GetStorageItemsAsync();
        }
        catch (Exception)
        {
            return null;
        }

        var path = items.OfType<StorageFolder>().FirstOrDefault()?.Path;
        if (string.IsNullOrEmpty(path))
        {
            var filePath = items.OfType<StorageFile>().FirstOrDefault()?.Path;
            if (!string.IsNullOrEmpty(filePath))
            {
                path = Path.GetDirectoryName(filePath);
            }
        }

        return string.IsNullOrEmpty(path) ? null : path;
    }

    private static async Task<string?> GetDroppedTextAsync(DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.WebLink))
        {
            try
            {
                var uri = await e.DataView.GetWebLinkAsync();
                if (uri != null && !string.IsNullOrWhiteSpace(uri.OriginalString))
                {
                    return uri.OriginalString;
                }
            }
            catch (Exception)
            {
            }
        }

        if (e.DataView.Contains(StandardDataFormats.Text))
        {
            try
            {
                return await e.DataView.GetTextAsync();
            }
            catch (Exception)
            {
            }
        }

        return null;
    }

    private bool TryApplyDroppedText(string rawText)
    {
        var line = rawText
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault();

        if (string.IsNullOrWhiteSpace(line))
        {
            return false;
        }

        if (line.Length > 1 && line[0] == '"' && line[^1] == '"')
        {
            line = line[1..^1].Trim();
        }

        return _fileSourceType switch
        {
            FileSourceType.SMB => TryApplySmbTarget(line),
            FileSourceType.FTP => TryApplyUrlTarget(line, ["ftp", "ftps"], 21),
            FileSourceType.WebDAV => TryApplyWebDavTarget(line) || TryApplyWebDavFolderPath(line),
            _ => false,
        };
    }

    private bool TryApplySmbTarget(string value)
    {
        var candidate = value.Trim();

        if (candidate.StartsWith("smb://", StringComparison.OrdinalIgnoreCase) ||
            candidate.StartsWith("cifs://", StringComparison.OrdinalIgnoreCase))
        {
            if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) ||
                string.IsNullOrEmpty(uri.Host))
            {
                return false;
            }

            var sharePath = GetUnescapedPath(uri).Trim('/').Replace('/', '\\');
            if (string.IsNullOrEmpty(sharePath))
            {
                return false;
            }

            ParseUserInfo(uri, out var user, out var password);
            return ApplyRemoteFields(uri.Host, uri.Port > 0 ? uri.Port : 445, sharePath, user, password);
        }

        if (!TryParseUncPath(candidate, out var host, out var path))
        {
            var resolved = TryResolveMappedDrive(candidate);
            if (resolved == null || !TryParseUncPath(resolved, out host, out path))
            {
                return false;
            }
        }

        if (host.Contains('@') ||
            path.Equals("DavWWWRoot", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(@"DavWWWRoot\", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return ApplyRemoteFields(host, 445, path, null, null);
    }

    private static bool TryParseUncPath(string value, out string host, out string path)
    {
        host = string.Empty;
        path = string.Empty;

        var trimmed = value.Trim();
        if (!trimmed.StartsWith(@"\\") && !trimmed.StartsWith("//"))
        {
            return false;
        }

        var parts = trimmed[2..].Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return false;
        }

        host = parts[0];
        path = string.Join("\\", parts.Skip(1));
        return true;
    }

    private static string? TryResolveMappedDrive(string path)
    {
        try
        {
            var root = Path.GetPathRoot(path);
            if (string.IsNullOrEmpty(root) || root.Length < 2 || root[1] != ':')
            {
                return null;
            }

            var buffer = new StringBuilder(260);
            var length = buffer.Capacity;
            if (WNetGetConnection(root[..2], buffer, ref length) != 0)
            {
                return null;
            }

            var remoteRoot = buffer.ToString().TrimEnd('\\');
            var relative = path[root.Length..].TrimStart('\\');
            return string.IsNullOrEmpty(relative) ? remoteRoot : Path.Combine(remoteRoot, relative);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private bool TryApplyUrlTarget(string value, string[] schemes, int defaultPort)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            string.IsNullOrEmpty(uri.Host))
        {
            return false;
        }

        if (!schemes.Contains(uri.Scheme, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        var path = GetUnescapedPath(uri);
        if (string.IsNullOrEmpty(path))
        {
            path = "/";
        }

        ParseUserInfo(uri, out var user, out var password);
        return ApplyRemoteFields(uri.Host, uri.Port > 0 ? uri.Port : defaultPort, path, user, password);
    }

    private bool TryApplyWebDavTarget(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            string.IsNullOrEmpty(uri.Host))
        {
            return false;
        }

        var scheme = uri.Scheme;
        if (scheme is not ("http" or "https" or "webdav" or "webdavs"))
        {
            return false;
        }

        var path = GetUnescapedPath(uri);
        if (string.IsNullOrEmpty(path))
        {
            path = "/";
        }

        ParseUserInfo(uri, out var user, out var password);
        var defaultPort = scheme is "https" or "webdavs" ? 443 : 80;
        return ApplyRemoteFields(uri.Host, uri.Port > 0 ? uri.Port : defaultPort, path, user, password);
    }

    private bool TryApplyWebDavFolderPath(string value)
    {
        if (!TryParseWebDavUncPath(value, out var host, out var port, out var path))
        {
            var resolved = TryResolveMappedDrive(value);
            if (resolved == null || !TryParseWebDavUncPath(resolved, out host, out port, out path))
            {
                return false;
            }
        }

        return ApplyRemoteFields(host, port, path, null, null);
    }

    // Windows WebDAV 重定向器路径示例：\\nas.local@SSL@8443\DavWWWRoot\dav\music
    private static bool TryParseWebDavUncPath(string value, out string host, out int port, out string path)
    {
        host = string.Empty;
        port = -1;
        path = "/";

        var trimmed = value.Trim();
        if (!trimmed.StartsWith(@"\\") && !trimmed.StartsWith("//"))
        {
            return false;
        }

        var parts = trimmed[2..].Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return false;
        }

        var hostParts = parts[0].Split('@', StringSplitOptions.RemoveEmptyEntries);
        if (hostParts.Length == 0)
        {
            return false;
        }

        var isHttps = false;
        int? explicitPort = null;
        for (var i = 1; i < hostParts.Length; i++)
        {
            if (hostParts[i].Equals("SSL", StringComparison.OrdinalIgnoreCase))
            {
                isHttps = true;
            }
            else if (int.TryParse(hostParts[i], out var parsedPort) && parsedPort is > 0 and <= 65535)
            {
                explicitPort = parsedPort;
            }
        }

        var segments = parts.Skip(1).ToList();
        var hasDavRoot = segments.Count > 0 &&
                         segments[0].Equals("DavWWWRoot", StringComparison.OrdinalIgnoreCase);
        if (hasDavRoot)
        {
            segments.RemoveAt(0);
        }
        else if (hostParts.Length == 1)
        {
            return false;
        }

        host = hostParts[0];
        port = explicitPort ?? (isHttps ? 443 : 80);
        path = segments.Count == 0 ? "/" : "/" + string.Join("/", segments);
        return true;
    }

    private bool ApplyRemoteFields(string host, int? port, string path, string? userName, string? password)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        HostBox.Text = host;
        if (port is > 0)
        {
            PortBox.Value = port.Value;
        }

        PathBox.Text = path;
        if (userName != null)
        {
            UserBox.Text = userName;
        }

        if (password != null)
        {
            PwdBox.Password = password;
        }

        return true;
    }

    private static string GetUnescapedPath(Uri uri)
    {
        try
        {
            return Uri.UnescapeDataString(uri.AbsolutePath);
        }
        catch (Exception)
        {
            return uri.AbsolutePath;
        }
    }

    private static void ParseUserInfo(Uri uri, out string? userName, out string? password)
    {
        userName = null;
        password = null;

        if (string.IsNullOrEmpty(uri.UserInfo))
        {
            return;
        }

        var parts = uri.UserInfo.Split(':', 2);
        userName = Uri.UnescapeDataString(parts[0]);
        if (parts.Length > 1)
        {
            password = Uri.UnescapeDataString(parts[1]);
        }

        if (string.IsNullOrEmpty(userName))
        {
            userName = null;
        }
    }

    private void SetPathDropHighlight(bool active)
    {
        if (active)
        {
            var accentBrush = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"];
            PathBox.BorderBrush = accentBrush;
            DropHintPanel.BorderBrush = accentBrush;
        }
        else
        {
            PathBox.ClearValue(Control.BorderBrushProperty);
            DropHintPanel.ClearValue(Grid.BorderBrushProperty);
        }
    }

    [DllImport("mpr.dll", EntryPoint = "WNetGetConnectionW", CharSet = CharSet.Unicode)]
    private static extern int WNetGetConnection(string localName, StringBuilder remoteName, ref int length);

    private async void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var (_, folderPath) = await _filePickerProvider.PickSingleFolderAsync(WindowType.SettingsWindow);
            if (folderPath != null)
            {
                PathBox.Text = folderPath;
            }
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
    }
}