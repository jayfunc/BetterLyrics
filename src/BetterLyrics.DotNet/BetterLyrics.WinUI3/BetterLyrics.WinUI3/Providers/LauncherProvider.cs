using BetterLyrics.Core.Interfaces.Providers;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Windows.Storage;
using Windows.System;

namespace BetterLyrics.WinUI3.Providers;

/// <summary>
/// Singleton Provider
/// </summary>
public class LauncherProvider : ILauncherProvider
{
    public async Task LaunchUriAsync(Uri uri)
    {
        await Launcher.LaunchUriAsync(uri);
    }

    public async Task LaunchFolderPathAsync(string folderPath)
    {
        await Launcher.LaunchFolderPathAsync(folderPath);
    }

    public async Task<bool> LaunchFilePathAsync(string filePath)
    {
        if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
        {
            return false;
        }

        try
        {
            var file = await StorageFile.GetFileFromPathAsync(filePath);
            if (await Launcher.LaunchFileAsync(file))
            {
                return true;
            }
        }
        catch
        {
            // 交由下方的 ShellExecute 回退处理（如未打包运行、系统未完成文件关联场景）
        }

        try
        {
            Process.Start(new ProcessStartInfo(filePath) { UseShellExecute = true });
            return true;
        }
        catch
        {
            return false;
        }
    }

    public async Task SelectAndShowFileAsync(string? filePath)
    {
        if (string.IsNullOrEmpty(filePath))
        {
            return;
        }

        var file = await StorageFile.GetFileFromPathAsync(filePath);
        var folder = await file.GetParentAsync();

        var folderOptions = new FolderLauncherOptions();
        folderOptions.ItemsToSelect.Add(file);

        await Launcher.LaunchFolderAsync(folder, folderOptions);
    }
}
