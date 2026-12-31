using BetterLyrics.Core.Enums;
using FluentIcons.Common;
using Microsoft.UI.Xaml.Data;
using System;
namespace BetterLyrics.WinUI3.Converters;

public partial class ComponentTypeToIconConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is ComponentType type)
        {
            return type switch
            {
                ComponentType.AlbumArt => Symbol.Album,
                ComponentType.SongTitle => Symbol.TextFont,
                ComponentType.SongArtist => Symbol.TextFont,
                ComponentType.SongAlbum => Symbol.TextFont,
                ComponentType.Lyrics => Symbol.TextAlignCenter,
                ComponentType.LyricsCard => Symbol.Tablet,
                ComponentType.PlaybackControl => Symbol.Play,
                _ => Symbol.Globe
            };
        }

        return Symbol.Globe;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}