using BetterLyrics.Core.Helpers;
using Microsoft.UI.Xaml.Media.Imaging;
using System;
using System.IO;
using System.Threading.Tasks;

namespace BetterLyrics.WinUI3.Extensions
{
    public static class BitmapImageExtensions
    {
        public static BitmapImage FromByteArray(byte[] bytes)
        {
            if (bytes != null)
            {
                try
                {
                    using (var ms = new MemoryStream(bytes))
                    {
                        var stream = ms.AsRandomAccessStream();

                        var bitmapImage = new BitmapImage();
                        bitmapImage.SetSource(stream);
                        return bitmapImage;
                    }
                }
                catch
                {
                }
            }

            return CreatePlaceholder();
        }

        public static async Task<BitmapImage?> TryCreateFromByteArrayAsync(byte[]? bytes)
        {
            if (bytes == null || bytes.Length == 0)
            {
                return null;
            }

            try
            {
                var bitmapImage = new BitmapImage();
                using var ms = new MemoryStream(bytes);
                await bitmapImage.SetSourceAsync(ms.AsRandomAccessStream());
                return bitmapImage;
            }
            catch
            {
                return null;
            }
        }

        public static BitmapImage CreatePlaceholder()
        {
            return new BitmapImage(new Uri(PathHelper.AlbumArtPlaceholderPath));
        }
    }
}
