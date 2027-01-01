using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace BetterLyrics.WinUI3.Helpers;

public readonly record struct InjectedModuleInfo(string Name, string Path);

/// <summary>
/// 枚举进程内从系统目录、应用目录、框架包和 .NET 运行时目录之外加载的模块，
/// 用于识别 RTSS、Steam/Discord 覆盖层等注入式 hook DLL。
/// </summary>
public static class InjectedModuleDetector
{
    /// <summary>
    /// 返回第三方注入模块列表（按模块名排序）；无法枚举时返回 null。
    /// </summary>
    public static IReadOnlyList<InjectedModuleInfo>? Detect()
    {
        List<string> expectedRoots;
        try
        {
            expectedRoots = GetExpectedRoots();
        }
        catch (Exception)
        {
            return null;
        }

        var modules = new List<InjectedModuleInfo>();
        try
        {
            using var process = Process.GetCurrentProcess();
            foreach (ProcessModule module in process.Modules)
            {
                var path = module.FileName;
                if (string.IsNullOrWhiteSpace(path))
                {
                    continue;
                }

                string fullPath;
                try
                {
                    fullPath = Path.GetFullPath(path);
                }
                catch (Exception)
                {
                    continue;
                }

                if (expectedRoots.Any(root => fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                var name = string.IsNullOrWhiteSpace(module.ModuleName)
                    ? Path.GetFileName(fullPath)
                    : module.ModuleName;
                modules.Add(new InjectedModuleInfo(name, fullPath));
            }
        }
        catch (Exception)
        {
            return null;
        }

        modules.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return modules;
    }

    private static List<string> GetExpectedRoots()
    {
        var roots = new List<string>();
        AddRoot(roots, Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        AddRoot(roots, Environment.ProcessPath != null ? Path.GetDirectoryName(Environment.ProcessPath) : null);
        AddRoot(roots, AppContext.BaseDirectory);
        AddRoot(roots, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps"));
        AddRoot(roots, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Microsoft", "Windows Defender"));

        // ...\dotnet\shared\Microsoft.NETCore.App\<version> -> ...\dotnet
        var runtimeDir = RuntimeEnvironment.GetRuntimeDirectory();
        if (!string.IsNullOrEmpty(runtimeDir))
        {
            var dir = new DirectoryInfo(runtimeDir);
            for (var i = 0; i < 3 && dir != null; i++)
            {
                dir = dir.Parent;
            }

            AddRoot(roots, dir?.FullName);
        }

        return roots;
    }

    private static void AddRoot(List<string> roots, string? root)
    {
        if (string.IsNullOrWhiteSpace(root))
        {
            return;
        }

        try
        {
            var full = Path.GetFullPath(root);
            if (!full.EndsWith(Path.DirectorySeparatorChar))
            {
                full += Path.DirectorySeparatorChar;
            }

            if (!roots.Contains(full, StringComparer.OrdinalIgnoreCase))
            {
                roots.Add(full);
            }
        }
        catch (Exception)
        {
        }
    }
}
