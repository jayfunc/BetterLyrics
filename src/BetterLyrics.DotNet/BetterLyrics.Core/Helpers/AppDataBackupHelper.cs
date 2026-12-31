using System.IO.Compression;

namespace BetterLyrics.Core.Helpers;

/// <summary>
/// 应用数据备份包（LocalState 整目录 zip）的校验、备份与回滚。
/// </summary>
public static class AppDataBackupHelper
{
    public const string SettingsEntryPath = "settings/settings.json";

    public static bool IsValidBackupArchive(string archivePath)
    {
        if (!File.Exists(archivePath))
        {
            return false;
        }

        try
        {
            using var archive = ZipFile.OpenRead(archivePath);
            if (archive.Entries.Count == 0)
            {
                return false;
            }

            var hasSettings = false;
            foreach (var entry in archive.Entries)
            {
                var name = entry.FullName.Replace('\\', '/').TrimStart('/');
                if (name.Length == 0)
                {
                    continue;
                }

                if (IsUnsafeEntry(name))
                {
                    return false;
                }

                if (string.Equals(name, SettingsEntryPath, StringComparison.OrdinalIgnoreCase))
                {
                    hasSettings = true;
                }
            }

            return hasSettings;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool IsUnsafeEntry(string name)
    {
        if (Path.IsPathRooted(name))
        {
            return true;
        }

        return name.Split('/').Any(segment => segment == "..");
    }

    /// <summary>
    /// 用当前目录完整替换备份目录，供导入失败时回滚。
    /// </summary>
    public static void BackupDirectory(string sourceDirectory, string backupDirectory)
    {
        if (Directory.Exists(backupDirectory))
        {
            Directory.Delete(backupDirectory, true);
        }

        DirectoryHelper.CopyDirectory(sourceDirectory, backupDirectory, true);
    }

    /// <summary>
    /// 把备份目录恢复回去：先移除导入过程中新增、备份中不存在的文件，再覆盖写回备份内容。
    /// </summary>
    public static void RestoreDirectory(string backupDirectory, string targetDirectory)
    {
        Directory.CreateDirectory(targetDirectory);

        foreach (var file in Directory.GetFiles(targetDirectory, "*", SearchOption.AllDirectories))
        {
            var relativePath = Path.GetRelativePath(targetDirectory, file);
            if (File.Exists(Path.Combine(backupDirectory, relativePath)))
            {
                continue;
            }

            File.Delete(file);
        }

        DirectoryHelper.CopyDirectory(backupDirectory, targetDirectory, true);
    }
}
