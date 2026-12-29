using BetterLyrics.Core.Enums;
using Microsoft.UI.Xaml.Data;
using System;

using FluentIcons.Common;
namespace BetterLyrics.WinUI3.Converters;

public partial class ComponentTypeToIconConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is ComponentType type)
            return type switch
            {
                ComponentType.AlbumArt => Icon.Album,
                ComponentType.SongTitle => Icon.TextFont,
                ComponentType.SongArtist => Icon.TextFont,
                ComponentType.SongAlbum => Icon.TextFont,
                ComponentType.Lyrics => Icon.TextAlignCenter,
                ComponentType.LyricsCard => Icon.Tablet,
                ComponentType.PlaybackControl => Icon.Play,
                _ => Icon.Globe
            };
        return Icon.Globe;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}