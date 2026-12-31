using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace BetterLyrics.Core.Helpers;

/// <summary>
/// 辅助类：使用 MetadataReader 读取 DLL 信息而不锁定文件
/// </summary>
public static class PluginMetadataHelper
{
    public static string? IdentifyPluginId(string folderPath)
    {
        var dllFiles = Directory.GetFiles(folderPath, "*.dll", SearchOption.AllDirectories);

        foreach (var dllPath in dllFiles)
        {
            try
            {
                using var stream = File.OpenRead(dllPath);
                if (ReadAssemblyNameIfPlugin(stream) is { } assemblyName)
                {
                    return assemblyName;
                }
            }
            catch
            {
            }
        }

        return null;
    }

    public static string? IdentifyPluginIdFromPackage(string packagePath)
    {
        using var archive = ZipFile.OpenRead(packagePath);

        foreach (var entry in archive.Entries)
        {
            if (!entry.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                using var entryStream = entry.Open();
                using var stream = new MemoryStream();
                entryStream.CopyTo(stream);
                stream.Position = 0;

                if (ReadAssemblyNameIfPlugin(stream) is { } assemblyName)
                {
                    return assemblyName;
                }
            }
            catch
            {
            }
        }

        return null;
    }

    private static string? ReadAssemblyNameIfPlugin(Stream stream)
    {
        using var peReader = new PEReader(stream, PEStreamOptions.LeaveOpen);

        if (!peReader.HasMetadata)
        {
            return null;
        }

        var reader = peReader.GetMetadataReader();
        if (!reader.IsAssembly)
        {
            return null;
        }

        var assemblyDefinition = reader.GetAssemblyDefinition();
        var assemblyName = reader.GetString(assemblyDefinition.Name);

        if (assemblyName.Contains("BetterLyrics.Plugins") || IsReferencingHost(reader))
        {
            return assemblyName;
        }

        return null;
    }

    private static bool IsReferencingHost(MetadataReader reader)
    {
        foreach (var handle in reader.AssemblyReferences)
        {
            var reference = reader.GetAssemblyReference(handle);
            var refName = reader.GetString(reference.Name);
            if (refName is "BetterLyrics.Core" or "BetterLyrics.Sdk")
            {
                return true;
            }
        }

        return false;
    }
}
