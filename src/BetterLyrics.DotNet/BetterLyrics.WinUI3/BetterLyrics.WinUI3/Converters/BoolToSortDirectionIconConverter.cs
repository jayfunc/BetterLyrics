using Microsoft.UI.Xaml.Data;
using System;

using FluentIcons.Common;
namespace BetterLyrics.WinUI3.Converters;

public partial class BoolToSortDirectionIconConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is bool isDescending)
        {
            return isDescending ? Symbol.ArrowDown : Symbol.ArrowUp;
        }
        return Symbol.ArrowUp;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}
