using BetterLyrics.Core.Enums;
using Microsoft.UI.Xaml.Data;
using System;

namespace BetterLyrics.WinUI3.Converters;

public partial class ArtistImageProviderToDisplayNameConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is ArtistImageProvider provider)
        {
            return provider switch
            {
                ArtistImageProvider.Netease => "网易云音乐",
                ArtistImageProvider.LastFm => "Last.fm",
                _ => throw new Exception($"Unknown ArtistImageProvider: {provider}")
            };
        }
        throw new ArgumentException("Value must be of type ArtistImageProvider", nameof(value));
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}
