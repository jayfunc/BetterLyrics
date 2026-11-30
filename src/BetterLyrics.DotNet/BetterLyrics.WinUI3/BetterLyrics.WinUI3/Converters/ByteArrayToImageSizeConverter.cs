using BetterLyrics.Core.Helpers;
using Microsoft.UI.Xaml.Data;
using System;

namespace BetterLyrics.WinUI3.Converters;

public partial class ByteArrayToImageSizeConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is byte[] byteArray &&
            AlbumArtImageHelper.TryGetPixelSize(byteArray, out var width, out var height))
        {
            string param = parameter?.ToString() ?? "";

            if (param.Equals("Width", StringComparison.OrdinalIgnoreCase))
                return width.ToString();

            if (param.Equals("Height", StringComparison.OrdinalIgnoreCase))
                return height.ToString();
        }

        return "";
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}
