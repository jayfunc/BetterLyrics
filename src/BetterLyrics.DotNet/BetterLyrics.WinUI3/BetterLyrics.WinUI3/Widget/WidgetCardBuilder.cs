using BetterLyrics.Core.Models.Widget;
using Microsoft.Windows.Widgets;
using System.Collections.Generic;
using System.Text.Json;

namespace BetterLyrics.WinUI3.Widget;

/// <summary>
/// Builds the Adaptive Card template and data payload shown on the widget board.
/// </summary>
internal static class WidgetCardBuilder
{
    public static (string Template, string Data) Build(WidgetSnapshot snapshot, WidgetSize size)
    {
        var template = size switch
        {
            WidgetSize.Small => BuildSmall(snapshot),
            WidgetSize.Large => BuildLarge(snapshot),
            _ => BuildMedium(snapshot),
        };

        return (template, BuildData(snapshot));
    }

    private static string BuildSmall(WidgetSnapshot snapshot)
    {
        return """
{
  "$schema": "http://adaptivecards.io/schemas/adaptive-card.json",
  "type": "AdaptiveCard",
  "version": "1.5",
  "body": [
    {
      "type": "TextBlock",
      "text": "${title}",
      "weight": "Bolder",
      "wrap": true,
      "maxLines": 1,
      "$when": "${hasSong}"
    },
    {
      "type": "TextBlock",
      "text": "${line}",
      "size": "large",
      "weight": "Bolder",
      "spacing": "Small",
      "wrap": true,
      "maxLines": 3,
      "$when": "${showLine}"
    },
    {
      "type": "TextBlock",
      "text": "${status}",
      "isSubtle": true,
      "spacing": "Small",
      "wrap": true,
      "$when": "${showStatus}"
    }
  ]
}
""";
    }

    private static string BuildMedium(WidgetSnapshot snapshot)
    {
        return $$"""
{
  "$schema": "http://adaptivecards.io/schemas/adaptive-card.json",
  "type": "AdaptiveCard",
  "version": "1.5",
  "body": [
    {
      "type": "TextBlock",
      "text": "${title}",
      "weight": "Bolder",
      "wrap": true,
      "maxLines": 1,
      "$when": "${hasSong}"
    },
    {
      "type": "TextBlock",
      "text": "${artist}",
      "isSubtle": true,
      "spacing": "None",
      "wrap": true,
      "maxLines": 1,
      "$when": "${hasSong}"
    },
    {
      "type": "TextBlock",
      "text": "${line}",
      "size": "large",
      "weight": "Bolder",
      "spacing": "Medium",
      "wrap": true,
      "maxLines": 2,
      "$when": "${showLine}"
    },
    {
      "type": "TextBlock",
      "text": "${nextLine}",
      "isSubtle": true,
      "spacing": "Small",
      "wrap": true,
      "maxLines": 1,
      "$when": "${showNextLine}"
    },
    {
      "type": "TextBlock",
      "text": "${status}",
      "isSubtle": true,
      "spacing": "Medium",
      "wrap": true,
      "$when": "${showStatus}"
    }
  ]{{BuildActions(snapshot)}}
}
""";
    }

    private static string BuildLarge(WidgetSnapshot snapshot)
    {
        return $$"""
{
  "$schema": "http://adaptivecards.io/schemas/adaptive-card.json",
  "type": "AdaptiveCard",
  "version": "1.5",
  "body": [
    {
      "type": "TextBlock",
      "text": "${title}",
      "weight": "Bolder",
      "size": "medium",
      "wrap": true,
      "maxLines": 1,
      "$when": "${hasSong}"
    },
    {
      "type": "TextBlock",
      "text": "${artist}",
      "isSubtle": true,
      "spacing": "None",
      "wrap": true,
      "maxLines": 1,
      "$when": "${hasSong}"
    },
    {
      "type": "TextBlock",
      "text": "${line}",
      "size": "large",
      "weight": "Bolder",
      "spacing": "Medium",
      "wrap": true,
      "maxLines": 2,
      "$when": "${showLine}"
    },
    {
      "type": "TextBlock",
      "text": "${translation}",
      "isSubtle": true,
      "spacing": "Small",
      "wrap": true,
      "maxLines": 2,
      "$when": "${showTranslation}"
    },
    {
      "type": "TextBlock",
      "text": "${nextLine}",
      "isSubtle": true,
      "spacing": "Medium",
      "wrap": true,
      "maxLines": 2,
      "$when": "${showNextLine}"
    },
    {
      "type": "TextBlock",
      "text": "${status}",
      "isSubtle": true,
      "spacing": "Medium",
      "wrap": true,
      "$when": "${showStatus}"
    }
  ]{{BuildActions(snapshot)}}
}
""";
    }

    private static string BuildActions(WidgetSnapshot snapshot)
    {
        if (!snapshot.ShowControls || !snapshot.HasSong) return string.Empty;

        return """
,
  "actions": [
    {
      "type": "Action.Execute",
      "title": "⏮",
      "verb": "prev"
    },
    {
      "type": "Action.Execute",
      "title": "${playPauseGlyph}",
      "verb": "toggle"
    },
    {
      "type": "Action.Execute",
      "title": "⏭",
      "verb": "next"
    }
  ]
""";
    }

    private static string BuildData(WidgetSnapshot snapshot)
    {
        var showLine = snapshot.HasSong && snapshot.ShowLyrics && !string.IsNullOrWhiteSpace(snapshot.LyricLine);
        var showNextLine = snapshot.HasSong && snapshot.ShowLyrics && !string.IsNullOrWhiteSpace(snapshot.NextLyricLine);
        var showTranslation = snapshot.HasSong && snapshot.ShowLyrics && !string.IsNullOrWhiteSpace(snapshot.TranslationLine);
        var showStatus = !string.IsNullOrWhiteSpace(snapshot.StatusText);

        var data = new Dictionary<string, object?>
        {
            ["title"] = snapshot.Title,
            ["artist"] = snapshot.Artist,
            ["hasSong"] = snapshot.HasSong,
            ["line"] = snapshot.LyricLine,
            ["showLine"] = showLine,
            ["nextLine"] = snapshot.NextLyricLine,
            ["showNextLine"] = showNextLine,
            ["translation"] = snapshot.TranslationLine,
            ["showTranslation"] = showTranslation,
            ["status"] = snapshot.StatusText,
            ["showStatus"] = showStatus,
            ["showControls"] = snapshot.ShowControls && snapshot.HasSong,
            ["playPauseGlyph"] = snapshot.IsPlaying ? "⏸" : "▶",
        };

        return JsonSerializer.Serialize(data);
    }
}
