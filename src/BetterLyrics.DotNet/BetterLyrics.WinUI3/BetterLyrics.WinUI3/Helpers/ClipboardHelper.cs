using System;
using System.Threading.Tasks;
using Vanara.PInvoke;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Streams;

namespace BetterLyrics.WinUI3.Helpers;

public static class ClipboardHelper
{
    private const int MaxAttempts = 5;

    public static Task SetTextAsync(string text)
    {
        return SetContentAsync(package => package.SetText(text));
    }

    public static Task SetBitmapAsync(IRandomAccessStream stream)
    {
        return SetContentAsync(package =>
        {
            stream.Seek(0);
            package.SetBitmap(RandomAccessStreamReference.CreateFromStream(stream));
        });
    }

    public static async Task SetContentAsync(Action<DataPackage> populate)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var dataPackage = new DataPackage
                {
                    RequestedOperation = DataPackageOperation.Copy
                };
                populate(dataPackage);
                Clipboard.SetContent(dataPackage);
                Clipboard.Flush();
                return;
            }
            catch (Exception ex) when (attempt < MaxAttempts && ex.HResult == (int)HRESULT.CLIPBRD_E_CANT_OPEN)
            {
                // 其他进程可能短暂占用剪贴板，稍候重试
                await Task.Delay(50 * attempt);
            }
        }
    }
}
