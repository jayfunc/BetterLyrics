using BetterLyrics.Core.Enums;
using Microsoft.UI.Xaml.Data;
using System;

using FluentIcons.Common;
namespace BetterLyrics.WinUI3.Converters;

public partial class FileSourceTypeToIconConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is FileSourceType type)
            return type switch
            {
                FileSourceType.Local => Icon.Folder, // Folder
                FileSourceType.SMB => Icon.PlugConnected, // Network
                FileSourceType.FTP => Icon.FolderOpen, // Globe
                FileSourceType.WebDAV => Icon.Cloud, // Cloud
                _ => Icon.Folder
            };
        return Icon.Folder;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}