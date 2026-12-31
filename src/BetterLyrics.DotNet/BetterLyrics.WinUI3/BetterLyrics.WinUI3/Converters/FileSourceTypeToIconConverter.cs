using BetterLyrics.Core.Enums;
using FluentIcons.Common;
using Microsoft.UI.Xaml.Data;
using System;
namespace BetterLyrics.WinUI3.Converters;

public partial class FileSourceTypeToIconConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is FileSourceType type)
        {
            return type switch
            {
                FileSourceType.Local => Symbol.Folder, // Folder
                FileSourceType.SMB => Symbol.PlugConnected, // Network
                FileSourceType.FTP => Symbol.Globe, // Globe
                FileSourceType.WebDAV => Symbol.Cloud, // Cloud
                _ => Symbol.Folder
            };
        }

        return Symbol.Folder;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}