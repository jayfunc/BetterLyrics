using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using System.Security.Cryptography;

namespace BetterLyrics.Core.Helpers;

/// <summary>
/// 封面图统一降采样：显示、调色板、SMTC 缩略图只需要屏幕级别的分辨率，
/// 原始大图（常见 3000×3000）直接交给 Win2D 会按 4 份原尺寸位图占用大量 GPU/原生内存。
/// </summary>
public static class AlbumArtImageHelper
{
    /// <summary>
    /// 显示用封面的最大边长（像素）。原始尺寸不超过该值的封面保持原样，不做重编码。
    /// </summary>
    public const int MaxEdge = 1024;

    private const int JpegQuality = 88;

    private static readonly SemaphoreSlim SidecarGate = new(1, 1);

    /// <summary>
    /// 读取本地封面文件，超过 <paramref name="maxEdge"/> 时在缓存目录生成并复用降采样副本。
    /// </summary>
    public static async Task<byte[]?> GetDisplayBytesFromFileAsync(string path, int maxEdge = MaxEdge,
        CancellationToken token = default)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            return null;
        }

        var sidecarPath = GetSidecarPath(path);
        if (TryReadSidecar(path, sidecarPath, out var cached))
        {
            return cached;
        }

        await SidecarGate.WaitAsync(token);
        try
        {
            if (TryReadSidecar(path, sidecarPath, out cached))
            {
                return cached;
            }

            var original = await File.ReadAllBytesAsync(path, token);
            var display = await DownscaleAsync(original, maxEdge, token);
            if (display == null || ReferenceEquals(display, original))
            {
                return original;
            }

            try
            {
                var tempPath = sidecarPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                await File.WriteAllBytesAsync(tempPath, display, token);
                File.Move(tempPath, sidecarPath, overwrite: true);
            }
            catch
            {
                // 缓存写入失败不影响本次显示
            }

            return display;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return null;
        }
        finally
        {
            SidecarGate.Release();
        }
    }

    /// <summary>
    /// 把原图按内容哈希写入查看缓存目录，返回交给系统图片查看器打开的文件路径。
    /// 同一张封面重复打开复用同一文件，清理由 <see cref="CacheMaintenanceHelper"/> 统一负责。
    /// </summary>
    public static async Task<string> GetOrCreateViewFilePathAsync(byte[] data, CancellationToken token = default)
    {
        var hash = Convert.ToHexString(MD5.HashData(data)).ToLowerInvariant();
        var directory = PathHelper.AlbumArtViewCacheDirectory;
        var path = Path.Combine(directory, hash + FileHelper.GetImageFileExtension(data));

        if (File.Exists(path))
        {
            return path;
        }

        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllBytesAsync(path, data, token);
        }
        catch (IOException) when (File.Exists(path))
        {
            // 同一张封面的并发请求已先写入
        }

        return path;
    }

    /// <summary>
    /// 只解析图片头读取像素尺寸，不解码整张图（用于右键尺寸信息）。
    /// </summary>
    public static bool TryGetPixelSize(byte[]? data, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (data == null || data.Length == 0)
        {
            return false;
        }

        try
        {
            var info = Image.Identify(data);
            if (info == null)
            {
                return false;
            }

            width = info.Width;
            height = info.Height;
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 将封面字节降采样到 <paramref name="maxEdge"/> 以内；已足够小时原样返回。
    /// </summary>
    public static async Task<byte[]?> DownscaleAsync(byte[]? data, int maxEdge = MaxEdge,
        CancellationToken token = default)
    {
        if (data == null || data.Length == 0)
        {
            return data;
        }

        try
        {
            var info = Image.Identify(data);
            if (info == null || (info.Width <= maxEdge && info.Height <= maxEdge))
            {
                return data;
            }
        }
        catch
        {
            return data;
        }

        return await Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var options = new DecoderOptions { TargetSize = new Size(maxEdge, maxEdge) };
                using var image = Image.Load<Rgba32>(options, data);

                if (image.Width > maxEdge || image.Height > maxEdge)
                {
                    image.Mutate(x => x.Resize(new ResizeOptions
                    {
                        Size = new Size(maxEdge, maxEdge),
                        Mode = ResizeMode.Max,
                        Sampler = KnownResamplers.Lanczos3
                    }));
                }

                using var stream = new MemoryStream();
                image.SaveAsJpeg(stream, new JpegEncoder { Quality = JpegQuality });
                return (byte[]?)stream.ToArray();
            }
            catch
            {
                return data;
            }
        }, token);
    }

    private static string GetSidecarPath(string path)
    {
        var directory = Path.GetDirectoryName(path) ?? "";
        var name = Path.GetFileNameWithoutExtension(path) + ".small.jpg";
        return Path.Combine(directory, name);
    }

    private static bool TryReadSidecar(string originalPath, string sidecarPath, out byte[]? bytes)
    {
        bytes = null;
        try
        {
            if (!File.Exists(sidecarPath))
            {
                return false;
            }

            // 原文件内容按哈希命名，正常情况下不会变化；时间戳判断仅作为兜底
            if (File.GetLastWriteTimeUtc(sidecarPath) < File.GetLastWriteTimeUtc(originalPath))
            {
                return false;
            }

            bytes = File.ReadAllBytes(sidecarPath);
            return bytes.Length > 0;
        }
        catch
        {
            bytes = null;
            return false;
        }
    }
}