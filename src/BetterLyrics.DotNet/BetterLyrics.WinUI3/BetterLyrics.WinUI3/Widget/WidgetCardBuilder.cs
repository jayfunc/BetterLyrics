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
    // Action buttons cannot hide their host-drawn chrome, so the controls are ghost columns
    // with their own tap action. Emoji presentation is used for the media symbols.
    private const string PreviousGlyph = "\u23EE";
    private const string NextGlyph = "\u23ED";
    private const string PlayGlyph = "\u25B6\uFE0F";
    private const string PauseGlyph = "\u23F8";

    public static (string Template, string Data) Build(WidgetSnapshot snapshot, WidgetSize size)
    {
        var template = size switch
        {
            WidgetSize.Small => BuildSmall(),
            WidgetSize.Large => BuildLarge(snapshot),
            _ => BuildMedium(snapshot),
        };

        return (template, BuildData(snapshot));
    }

    private static string BuildSmall()
    {
        return """
{
  "$schema": "http://adaptivecards.io/schemas/adaptive-card.json",
  "type": "AdaptiveCard",
  "version": "1.6",
  "body": [
    {
      "type": "Container",
      "height": "stretch",
      "verticalContentAlignment": "Center",
      "items": [
        {
          "type": "ColumnSet",
          "columns": [
            {
              "type": "Column",
              "width": "auto",
              "verticalContentAlignment": "Center",
              "$when": "${showAlbumArt}",
              "items": [
                {
                  "type": "Image",
                  "url": "${albumArt}",
                  "altText": "${title}",
                  "width": "72px",
                  "height": "72px"
                }
              ]
            },
            {
              "type": "Column",
              "width": "stretch",
              "spacing": "Medium",
              "verticalContentAlignment": "Center",
              "items": [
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
                  "maxLines": 2,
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
          ]
        }
      ]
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
  "version": "1.6",
  "body": [
    {
      "type": "ColumnSet",
      "spacing": "None",
      "columns": [
        {
          "type": "Column",
          "width": "auto",
          "verticalContentAlignment": "Center",
          "$when": "${showAlbumArt}",
          "items": [
            {
              "type": "Image",
              "url": "${albumArt}",
              "altText": "${title}",
              "width": "112px",
              "height": "112px"
            }
          ]
        },
        {
          "type": "Column",
          "width": "stretch",
          "spacing": "Medium",
          "verticalContentAlignment": "Center",
          "items": [
            {
              "type": "TextBlock",
              "text": "${title}",
              "weight": "Bolder",
              "wrap": true,
              "maxLines": 1,
              "spacing": "None",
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
            }
          ]
        }
      ]
    },
    {
      "type": "Container",
      "height": "stretch",
      "verticalContentAlignment": "Center",
      "items": [
        {
          "type": "TextBlock",
          "text": "${line}",
          "size": "large",
          "weight": "Bolder",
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
          "spacing": "Small",
          "wrap": true,
          "$when": "${showStatus}"
        }
      ]
    }
{{BuildControls(snapshot)}}
  ]
}
""";
    }

    private static string BuildLarge(WidgetSnapshot snapshot)
    {
        return $$"""
{
  "$schema": "http://adaptivecards.io/schemas/adaptive-card.json",
  "type": "AdaptiveCard",
  "version": "1.6",
  "body": [
    {
      "type": "Image",
      "url": "${albumArt}",
      "altText": "${title}",
      "width": "168px",
      "height": "168px",
      "horizontalAlignment": "Center",
      "spacing": "None",
      "$when": "${showAlbumArt}"
    },
    {
      "type": "TextBlock",
      "text": "${title}",
      "weight": "Bolder",
      "size": "medium",
      "horizontalAlignment": "Center",
      "wrap": true,
      "maxLines": 1,
      "spacing": "Small",
      "$when": "${hasSong}"
    },
    {
      "type": "TextBlock",
      "text": "${artist}",
      "isSubtle": true,
      "horizontalAlignment": "Center",
      "spacing": "None",
      "wrap": true,
      "maxLines": 1,
      "$when": "${hasSong}"
    },
    {
      "type": "Container",
      "height": "stretch",
      "verticalContentAlignment": "Center",
      "items": [
        {
          "type": "TextBlock",
          "text": "${previousLine}",
          "isSubtle": true,
          "size": "small",
          "wrap": true,
          "maxLines": 1,
          "$when": "${showPreviousLine}"
        },
        {
          "type": "TextBlock",
          "text": "${line}",
          "size": "large",
          "weight": "Bolder",
          "spacing": "Small",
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
      ]
    }
{{BuildControls(snapshot)}}
  ]
}
""";
    }

    private static string BuildControls(WidgetSnapshot snapshot)
    {
        if (!snapshot.ShowControls || !snapshot.HasSong) return string.Empty;

        return $$"""
,
    {
      "type": "ColumnSet",
      "spacing": "Medium",
      "horizontalAlignment": "Center",
      "columns": [
{{BuildControl("prev", PreviousGlyph)}},
{{BuildControl("toggle", "${playPauseGlyph}", "Small")}},
{{BuildControl("next", NextGlyph, "Small")}}
      ]
    }
""";
    }

    private static string BuildControl(string verb, string glyph, string spacing = "None")
    {
        return $$"""
        {
          "type": "Column",
          "width": "48px",
          "minHeight": "40px",
          "verticalContentAlignment": "Center",
          "spacing": "{{spacing}}",
          "selectAction": {
            "type": "Action.Execute",
            "verb": "{{verb}}"
          },
          "items": [
            {
              "type": "TextBlock",
              "text": "{{glyph}}",
              "size": "Large",
              "horizontalAlignment": "Center"
            }
          ]
        }
""";
    }

    private static string BuildData(WidgetSnapshot snapshot)
    {
        var showLine = snapshot.HasSong && snapshot.ShowLyrics && !string.IsNullOrWhiteSpace(snapshot.LyricLine);
        var showPreviousLine = showLine && !string.IsNullOrWhiteSpace(snapshot.PreviousLyricLine);
        var showNextLine = snapshot.HasSong && snapshot.ShowLyrics && !string.IsNullOrWhiteSpace(snapshot.NextLyricLine);
        var showTranslation = snapshot.HasSong && snapshot.ShowLyrics && !string.IsNullOrWhiteSpace(snapshot.TranslationLine);
        var showStatus = !string.IsNullOrWhiteSpace(snapshot.StatusText);
        var albumArt = WidgetAlbumArt.GetDataUri(snapshot);

        var data = new Dictionary<string, object?>
        {
            ["title"] = snapshot.Title,
            ["artist"] = snapshot.Artist,
            ["hasSong"] = snapshot.HasSong,
            ["albumArt"] = albumArt,
            ["showAlbumArt"] = albumArt.Length > 0,
            ["previousLine"] = snapshot.PreviousLyricLine,
            ["showPreviousLine"] = showPreviousLine,
            ["line"] = snapshot.LyricLine,
            ["showLine"] = showLine,
            ["nextLine"] = snapshot.NextLyricLine,
            ["showNextLine"] = showNextLine,
            ["translation"] = snapshot.TranslationLine,
            ["showTranslation"] = showTranslation,
            ["status"] = snapshot.StatusText,
            ["showStatus"] = showStatus,
            ["playPauseGlyph"] = snapshot.IsPlaying ? PauseGlyph : PlayGlyph,
        };

        return JsonSerializer.Serialize(data);
    }
}
