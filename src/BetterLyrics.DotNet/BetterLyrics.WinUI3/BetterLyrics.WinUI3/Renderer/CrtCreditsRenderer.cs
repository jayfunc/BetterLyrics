using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Models;
using BetterLyrics.WinUI3.Shaders;
using ComputeSharp.D2D1.WinUI;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Graphics.DirectX;
using Windows.Storage;
using Windows.UI;
using Windows.UI.Text;

namespace BetterLyrics.WinUI3.Renderer;

internal enum CrtScreenMode
{
    Intro,
    Rolling,
    NoSignal,
    Dvd
}

internal enum CrtControlHover
{
    None,
    ChannelKnob,
    VolumeKnob,
    PowerButton,
    CloseButton
}

internal sealed class CrtDrawState
{
    public CrtScreenMode Mode;
    public bool MotionEnabled;
    public double TimeSeconds;
    public float PowerOnProgress = 1f;
    public float PowerOffProgress = 0f;
    public float IntroElapsed = 99f;
    public float GlitchIntensity;
    public float GlitchSeed;
    public float TearY = 0.5f;

    public float CreditsOffset;
    public float StartOffset;
    public float EndOffset;
    public int HoveredCreditIndex = -1;
    public bool IsPaused;
    public string PlayStateText = "PLAY";
    public string SpeedText = "SP";
    public string ChannelOsdText = "";
    public string NowPlayingText = "";
    public float OsdOpacity = 1f;
    public float ScrubProgress;
    public string TimeText = "00:00 / 00:00";
    public string ControlsHint = "";
    public bool ScrubberHovered;
    public bool InfoCardVisible;
    public string InfoCardTitle = "";
    public string InfoCardBody = "";

    public bool NoSignalBlinkOn = true;
    public string NoSignalTitle = "NO SIGNAL";
    public string NoSignalUnlockText = "";
    public bool NoSignalUnlockVisible;
    public string ExitHint = "";

    public bool DvdMode;
    public float DvdLogoX;
    public float DvdLogoY;
    public Color DvdLogoColor = Color.FromArgb(255, 233, 223, 255);
    public bool DvdPerfectVisible;
    public string DvdPerfectText = "PERFECT!";

    public float ChannelKnobAngle;
    public float VolumeKnobAngle;
    public CrtControlHover HoverControl;
    public bool PowerDepressed;
    public float LedGlow = 1f;
}

internal readonly record struct CrtCreditHit(int NameIndex, bool IsContributor, int SourceIndex, string DisplayName);

internal readonly struct CrtLayout
{
    public Rect Cabinet { get; init; }
    public Rect Bezel { get; init; }
    public Rect Glass { get; init; }
    public Rect Panel { get; init; }
    public Rect PanelPlate { get; init; }
    public Rect Speaker { get; init; }
    public Vector2 ChannelKnobCenter { get; init; }
    public float ChannelKnobRadius { get; init; }
    public Vector2 VolumeKnobCenter { get; init; }
    public float VolumeKnobRadius { get; init; }
    public Vector2 PowerCenter { get; init; }
    public float PowerRadius { get; init; }
    public Vector2 LedCenter { get; init; }
    public float LedRadius { get; init; }
    public float GlassRadius { get; init; }
    public float Scale { get; init; }
}

internal sealed partial class CrtCreditsRenderer : IDisposable
{
    public const float VirtualWidth = 512f;
    public const float VirtualHeight = 384f;
    public const float IntroDurationSeconds = 2.0f;
    public const float DvdLogoWidth = 124f;
    public const float DvdLogoHeight = 62f;

    private const float IntroPowerOnSeconds = 0.42f;
    private const float IntroBarsEnd = 1.52f;
    private const float PowerOffSeconds = 0.55f;

    public static readonly Rect CloseButtonRect = new(12, 12, 78, 24);
    public static readonly Rect ScrubberBarRect = new(16, VirtualHeight - 28, VirtualWidth - 32, 6);
    public static readonly Rect ScrubberHitRect = new(12, VirtualHeight - 42, VirtualWidth - 24, 30);

    private static readonly Color Amber = Color.FromArgb(255, 255, 204, 102);
    private static readonly Color Cream = Color.FromArgb(255, 236, 230, 214);
    private static readonly Color DimText = Color.FromArgb(255, 156, 149, 134);
    private static readonly Color ScreenBlack = Color.FromArgb(255, 5, 5, 6);

    private static readonly Color[] IntroBarColors =
    [
        Color.FromArgb(255, 209, 203, 184),
        Color.FromArgb(255, 201, 190, 122),
        Color.FromArgb(255, 127, 184, 184),
        Color.FromArgb(255, 127, 186, 127),
        Color.FromArgb(255, 185, 138, 185),
        Color.FromArgb(255, 190, 132, 132),
        Color.FromArgb(255, 123, 128, 190)
    ];

    // -------------------- Content data --------------------

    private IReadOnlyList<Contributor> _contributors = [];
    private IReadOnlyList<Donor> _donors = [];
    private string _purchasedText = "";
    private string _contributorsHeader = "";
    private string _patronsHeader = "";
    private bool _directorVisible;
    private string _directorHeader = "";
    private string _directorBody = "";
    private string _appName = "";
    private string _sloganCn = "";
    private string _cityTitle = "";
    private string _seasonalGreeting = "";
    private string _copyright = "";
    private string _license = "";
    private string _thanksLine = "";
    private string _secretLine = "";
    private string _psLine = "";
    private bool _contentDirty = true;

    private sealed class CreditTextItem
    {
        public CanvasTextLayout Layout = null!;
        public float X;
        public float Top;
        public float Height;
        public Color Color;
    }

    private sealed class CreditNameItem
    {
        public CanvasTextLayout Layout = null!;
        public float X;
        public float Top;
        public float Width;
        public float Height;
        public int Index;
        public bool IsContributor;
        public int SourceIndex;
        public string DisplayName = "";
    }

    private readonly List<CreditTextItem> _creditTexts = [];
    private readonly List<CreditNameItem> _creditNames = [];
    private float _contentHeight;
    private float _logoTop;
    private float _contributorsHeaderTop;
    private float _patronsHeaderTop;
    private float _epilogueTop;

    public float ContentHeight => _contentHeight;
    public float ContributorsHeaderTop => _contributorsHeaderTop;
    public float PatronsHeaderTop => _patronsHeaderTop;
    public float EpilogueTop => _epilogueTop;

    public void SetContent(
        IReadOnlyList<Contributor> contributors,
        IReadOnlyList<Donor> donors,
        string purchasedText,
        string contributorsHeader,
        string patronsHeader,
        bool directorVisible,
        string directorHeader,
        string directorBody,
        string appName,
        string sloganCn,
        string cityTitle,
        string seasonalGreeting,
        string copyright,
        string license,
        string thanksLine,
        string secretLine,
        string psLine)
    {
        _contributors = contributors.ToArray();
        _donors = donors.ToArray();
        _purchasedText = purchasedText ?? "";
        _contributorsHeader = contributorsHeader ?? "";
        _patronsHeader = patronsHeader ?? "";
        _directorVisible = directorVisible;
        _directorHeader = directorHeader ?? "";
        _directorBody = directorBody ?? "";
        _appName = appName ?? "";
        _sloganCn = sloganCn ?? "";
        _cityTitle = cityTitle ?? "";
        _seasonalGreeting = seasonalGreeting ?? "";
        _copyright = copyright ?? "";
        _license = license ?? "";
        _thanksLine = thanksLine ?? "";
        _secretLine = secretLine ?? "";
        _psLine = psLine ?? "";
        _contentDirty = true;
    }

    // -------------------- Layout math --------------------

    public static CrtLayout ComputeLayout(float width, float height)
    {
        var margin = MathF.Min(width, height) * 0.04f;
        var tableReserve = height * 0.09f;
        var availW = MathF.Max(40f, width - margin * 2f);
        var availH = MathF.Max(40f, height - margin * 2f - tableReserve);
        var screenW = MathF.Max(96f, MathF.Min(availW / 1.335f, availH / 0.925f));
        var screenH = screenW * 0.75f;
        var sideBezel = screenW * 0.055f;
        var topBezel = screenW * 0.06f;
        var bottomBezel = screenW * 0.115f;
        var panelW = screenW * 0.225f;
        var totalW = screenW + sideBezel * 2f + panelW;
        var totalH = screenH + topBezel + bottomBezel;
        var left = (width - totalW) * 0.5f;
        var top = margin + MathF.Max(0f, availH - totalH) * 0.5f;

        var cabinet = new Rect(left, top, totalW, totalH);
        var bezel = new Rect(left, top, screenW + sideBezel * 2f, totalH);
        var glass = new Rect(left + sideBezel, top + topBezel, screenW, screenH);
        var panel = new Rect(left + screenW + sideBezel * 2f, top, panelW, totalH);

        var plateInsetX = panelW * 0.075f;
        var plateInsetY = totalH * 0.035f;
        var plate = new Rect(panel.X + plateInsetX, panel.Y + plateInsetY,
            panelW - plateInsetX * 2f, totalH - plateInsetY * 2f);

        var speaker = new Rect(plate.X + plate.Width * 0.12f, plate.Y + plate.Height * 0.04f,
            plate.Width * 0.76f, plate.Height * 0.255f);

        var channelR = panelW * 0.315f;
        var channelC = new Vector2((float)(plate.X + plate.Width * 0.5f), (float)(plate.Y + plate.Height * 0.455f));
        var volumeR = panelW * 0.215f;
        var volumeC = new Vector2((float)(plate.X + plate.Width * 0.5f), (float)(plate.Y + plate.Height * 0.705f));
        var powerR = panelW * 0.125f;
        var powerC = new Vector2((float)(plate.X + plate.Width * 0.36f), (float)(plate.Y + plate.Height * 0.895f));
        var ledC = new Vector2((float)(plate.X + plate.Width * 0.64f), (float)(plate.Y + plate.Height * 0.892f));
        var ledR = panelW * 0.036f;

        return new CrtLayout
        {
            Cabinet = cabinet,
            Bezel = bezel,
            Glass = glass,
            Panel = panel,
            PanelPlate = plate,
            Speaker = speaker,
            ChannelKnobCenter = channelC,
            ChannelKnobRadius = channelR,
            VolumeKnobCenter = volumeC,
            VolumeKnobRadius = volumeR,
            PowerCenter = powerC,
            PowerRadius = powerR,
            LedCenter = ledC,
            LedRadius = ledR,
            GlassRadius = screenW * 0.05f,
            Scale = screenW / 560f
        };
    }

    public static bool HitTestCloseButton(float vx, float vy) =>
        CloseButtonRect.Contains(new Point(vx, vy));

    public static bool HitTestScrubber(float vx, float vy) =>
        ScrubberHitRect.Contains(new Point(vx, vy));

    public CrtCreditHit? HitTestCredits(float virtualX, float virtualY, float creditsOffset)
    {
        var contentY = virtualY - creditsOffset;
        foreach (var item in _creditNames)
        {
            if (contentY >= item.Top && contentY <= item.Top + item.Height &&
                virtualX >= item.X && virtualX <= item.X + item.Width)
            {
                return new CrtCreditHit(item.Index, item.IsContributor, item.SourceIndex, item.DisplayName);
            }
        }
        return null;
    }

    // -------------------- Device resources --------------------

    private PixelShaderEffect<CrtScreenEffect>? _postEffect;
    private DisplacementMapEffect? _warpDisplacement;
    private GaussianBlurEffect? _bloomBlur;
    private CanvasRenderTarget? _contentTarget;
    private CanvasRenderTarget? _signalTarget;
    private CanvasRenderTarget? _warpTarget;
    private CanvasRenderTarget? _postTarget;
    private CanvasBitmap? _warpMap;
    private byte[]? _warpPixels;
    private int _targetW;
    private int _targetH;
    private int _mapW;
    private int _mapH;
    private float _mapDpi;
    private CanvasBitmap? _logoBitmap;

    private bool _fontResolved;
    private string _pixelFamily = "Consolas";

    private CanvasTextFormat? _fmtLeft12;
    private CanvasTextFormat? _fmtCenter12;
    private CanvasTextFormat? _fmtCenterWrap12;
    private CanvasTextFormat? _fmtCenter24;
    private CanvasTextFormat? _fmtCenter36;
    private CanvasTextFormat? _fmtLeft24;
    private CanvasTextFormat? _fmtRight12;
    private CanvasTextFormat? _fmtLeft12Space;
    private CanvasTextFormat? _fmtDvdTitle;
    private CanvasTextFormat? _fmtDvdBadge;
    private bool _formatsReady;

    private CanvasLinearGradientBrush? _glassEdgeTop;
    private CanvasLinearGradientBrush? _glassEdgeBottom;
    private CanvasLinearGradientBrush? _glassEdgeLeft;
    private CanvasLinearGradientBrush? _glassEdgeRight;
    private CanvasGeometry? _glassGeometry;
    private Rect _glassDipRect;
    private float _glassRadiusDip;
    private bool _layoutResourcesReady;
    private CrtLayout _layout;
    private float _layoutDpi;

    public void ResetDeviceResources()
    {
        _postEffect?.Dispose();
        _postEffect = null;
        _warpDisplacement?.Dispose();
        _warpDisplacement = null;
        _bloomBlur?.Dispose();
        _bloomBlur = null;
        _contentTarget?.Dispose();
        _contentTarget = null;
        _signalTarget?.Dispose();
        _signalTarget = null;
        _warpTarget?.Dispose();
        _warpTarget = null;
        _postTarget?.Dispose();
        _postTarget = null;
        _warpMap?.Dispose();
        _warpMap = null;
        _warpPixels = null;
        _targetW = 0;
        _targetH = 0;
        _mapW = 0;
        _mapH = 0;
        _mapDpi = 0f;
        _glassGeometry?.Dispose();
        _glassGeometry = null;
        DisposeLayoutResources();
        DisposeTextFormats();
        ClearContentLayouts();
    }

    public async Task LoadResourcesAsync(ICanvasResourceCreator creator)
    {
        ResetDeviceResources();

        ResolveFont();

        // The logo lives next to the app; loading by path keeps working packaged and unpackaged.
        try
        {
            var logoFile = PackageHelper.IsDevPackage ? "Logo.Dev.png" : "Logo.png";
            var logoPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Logos", logoFile);
            if (File.Exists(logoPath))
                _logoBitmap = await CanvasBitmap.LoadAsync(creator, logoPath);
        }
        catch
        {
            _logoBitmap = null;
        }
    }

    private void ResolveFont()
    {
        if (_fontResolved) return;
        _fontResolved = true;

        const string family = "Fusion Pixel 12px Prop zh-Hans";
        const string fileName = "FusionPixel12.ttf";
        var source = Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts", fileName);

        // Copy the font into LocalFolder: ms-appdata resolves to a real path for Win2D both
        // packaged and unpackaged, unlike GetFileFromApplicationUriAsync over ms-appx.
        try
        {
            if (File.Exists(source))
            {
                var dir = Path.Combine(ApplicationData.Current.LocalFolder.Path, "Fonts");
                Directory.CreateDirectory(dir);
                var dest = Path.Combine(dir, fileName);
                var sourceInfo = new FileInfo(source);
                if (!File.Exists(dest) || new FileInfo(dest).Length != sourceInfo.Length)
                    File.Copy(source, dest, true);

                using var set = new CanvasFontSet(new Uri("ms-appdata:///local/Fonts/" + fileName));
                if (set.Fonts.Count > 0)
                {
                    _pixelFamily = $"ms-appdata:///local/Fonts/{fileName}#{family}";
                    return;
                }
            }
        }
        catch
        {
        }

        try
        {
            using var set = new CanvasFontSet(new Uri("ms-appx:///Assets/Fonts/" + fileName));
            if (set.Fonts.Count > 0)
            {
                _pixelFamily = $"Assets/Fonts/{fileName}#{family}";
                return;
            }
        }
        catch
        {
        }

        _pixelFamily = "Consolas";
    }

    private void DisposeTextFormats()
    {
        _fmtLeft12?.Dispose();
        _fmtCenter12?.Dispose();
        _fmtCenterWrap12?.Dispose();
        _fmtCenter24?.Dispose();
        _fmtCenter36?.Dispose();
        _fmtLeft24?.Dispose();
        _fmtRight12?.Dispose();
        _fmtLeft12Space?.Dispose();
        _fmtDvdTitle?.Dispose();
        _fmtDvdBadge?.Dispose();
        _fmtLeft12 = _fmtCenter12 = _fmtCenterWrap12 = _fmtCenter24 = _fmtCenter36 = null;
        _fmtLeft24 = _fmtRight12 = _fmtLeft12Space = _fmtDvdTitle = _fmtDvdBadge = null;
        _formatsReady = false;
    }

    private void EnsureTextFormats()
    {
        if (_formatsReady) return;
        _formatsReady = true;

        CanvasTextFormat Make(float size, CanvasHorizontalAlignment align, CanvasWordWrapping wrap)
        {
            return new CanvasTextFormat
            {
                FontFamily = _pixelFamily,
                FontSize = size,
                HorizontalAlignment = align,
                WordWrapping = wrap,
                TrimmingGranularity = CanvasTextTrimmingGranularity.None
            };
        }

        _fmtLeft12 = Make(12f, CanvasHorizontalAlignment.Left, CanvasWordWrapping.NoWrap);
        _fmtLeft12Space = Make(12f, CanvasHorizontalAlignment.Left, CanvasWordWrapping.NoWrap);
        _fmtCenter12 = Make(12f, CanvasHorizontalAlignment.Center, CanvasWordWrapping.NoWrap);
        _fmtCenterWrap12 = Make(12f, CanvasHorizontalAlignment.Center, CanvasWordWrapping.Wrap);
        _fmtCenter24 = Make(24f, CanvasHorizontalAlignment.Center, CanvasWordWrapping.NoWrap);
        _fmtCenter36 = Make(36f, CanvasHorizontalAlignment.Center, CanvasWordWrapping.NoWrap);
        _fmtLeft24 = Make(24f, CanvasHorizontalAlignment.Left, CanvasWordWrapping.NoWrap);
        _fmtRight12 = Make(12f, CanvasHorizontalAlignment.Right, CanvasWordWrapping.NoWrap);

        _fmtDvdTitle = new CanvasTextFormat
        {
            FontFamily = "Segoe UI",
            FontSize = 34f,
            FontStyle = FontStyle.Italic,
            FontWeight = new FontWeight { Weight = 900 },
            HorizontalAlignment = CanvasHorizontalAlignment.Center,
            WordWrapping = CanvasWordWrapping.NoWrap
        };
        _fmtDvdBadge = new CanvasTextFormat
        {
            FontFamily = "Segoe UI",
            FontSize = 11f,
            FontWeight = new FontWeight { Weight = 700 },
            HorizontalAlignment = CanvasHorizontalAlignment.Center,
            WordWrapping = CanvasWordWrapping.NoWrap
        };
    }

    public void Dispose()
    {
        ResetDeviceResources();
        _bloomBlur?.Dispose();
        _logoBitmap?.Dispose();
        _logoBitmap = null;
    }

    // -------------------- Content layout --------------------

    private void ClearContentLayouts()
    {
        foreach (var item in _creditTexts) item.Layout?.Dispose();
        _creditTexts.Clear();
        foreach (var item in _creditNames) item.Layout?.Dispose();
        _creditNames.Clear();
        _contentHeight = 0;
        _logoTop = 0;
        _contributorsHeaderTop = 0;
        _patronsHeaderTop = 0;
        _epilogueTop = 0;
    }

    private (CanvasTextLayout Layout, float Height) CreateLayout(
        ICanvasResourceCreator rc, string text, float fontSize, float maxWidth, CanvasWordWrapping wrap)
    {
        var fmt = new CanvasTextFormat
        {
            FontFamily = _pixelFamily,
            FontSize = fontSize,
            HorizontalAlignment = CanvasHorizontalAlignment.Center,
            WordWrapping = wrap,
            TrimmingGranularity = CanvasTextTrimmingGranularity.None
        };
        var layout = new CanvasTextLayout(rc, text ?? "", fmt, maxWidth, 4000f);
        fmt.Dispose();
        var height = MathF.Ceiling((float)layout.LayoutBounds.Height) + 2f;
        return (layout, height);
    }

    private void EnsureContentLayout(ICanvasResourceCreator rc)
    {
        if (!_contentDirty) return;
        _contentDirty = false;

        ClearContentLayouts();

        const float marginX = 16f;
        const float contentW = VirtualWidth - marginX * 2f;
        var y = 0f;

        void AddCentered(string text, float fontSize, Color color, float maxWidth, CanvasWordWrapping wrap, ref float cursor, float gapAfter)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var (layout, height) = CreateLayout(rc, text, fontSize, maxWidth, wrap);
            _creditTexts.Add(new CreditTextItem
            {
                Layout = layout,
                X = (VirtualWidth - maxWidth) * 0.5f,
                Top = cursor,
                Height = height,
                Color = color
            });
            cursor += height + gapAfter;
        }

        // Contributors
        _contributorsHeaderTop = y;
        AddCentered(_contributorsHeader, 24f, Cream, contentW, CanvasWordWrapping.Wrap, ref y, 26f);
        y = AddNameGrid(rc, y, _contributors, true);

        y += 76f;
        _patronsHeaderTop = y;
        AddCentered(_patronsHeader, 24f, Cream, contentW, CanvasWordWrapping.Wrap, ref y, 26f);
        y = AddNameGrid(rc, y, _donors, false);

        if (!string.IsNullOrWhiteSpace(_purchasedText))
        {
            y += 26f;
            AddCentered(_purchasedText, 12f, DimText, contentW, CanvasWordWrapping.Wrap, ref y, 0f);
        }

        if (_directorVisible && !string.IsNullOrWhiteSpace(_directorHeader))
        {
            y += 84f;
            AddCentered(_directorHeader, 24f, Amber, contentW, CanvasWordWrapping.Wrap, ref y, 10f);
            if (!string.IsNullOrWhiteSpace(_directorBody))
                AddCentered(_directorBody, 12f, DimText, 380f, CanvasWordWrapping.Wrap, ref y, 0f);
        }

        y += 104f;
        _epilogueTop = y;
        _logoTop = y;
        y += 58f;

        AddCentered(_appName, 24f, Cream, contentW, CanvasWordWrapping.NoWrap, ref y, 4f);
        AddCentered(_sloganCn, 12f, DimText, contentW, CanvasWordWrapping.Wrap, ref y, 12f);
        AddCentered(_cityTitle, 12f, DimText, contentW, CanvasWordWrapping.NoWrap, ref y, 4f);
        if (!string.IsNullOrWhiteSpace(_seasonalGreeting))
            AddCentered(_seasonalGreeting, 12f, Amber, 400f, CanvasWordWrapping.Wrap, ref y, 10f);
        AddCentered(_copyright, 12f, DimText, contentW, CanvasWordWrapping.Wrap, ref y, 2f);
        AddCentered(_license, 12f, DimText, contentW, CanvasWordWrapping.NoWrap, ref y, 16f);
        AddCentered(_thanksLine, 12f, DimText, 400f, CanvasWordWrapping.Wrap, ref y, 12f);
        AddCentered(_secretLine, 12f, DimText, 400f, CanvasWordWrapping.Wrap, ref y, 10f);
        AddCentered(_psLine, 12f, DimText, 400f, CanvasWordWrapping.Wrap, ref y, 110f);

        _contentHeight = y;
    }

    private float AddNameGrid<T>(
        ICanvasResourceCreator rc,
        float top,
        IReadOnlyList<T> items,
        bool isContributor)
    {
        const int columns = 3;
        const float columnW = 142f;
        const float gapX = 14f;
        const float rowGap = 12f;
        var gridW = columns * columnW + (columns - 1) * gapX;
        var startX = (VirtualWidth - gridW) * 0.5f;
        var y = top;

        for (var rowStart = 0; rowStart < items.Count; rowStart += columns)
        {
            var rowHeight = 0f;
            for (var c = 0; c < columns && rowStart + c < items.Count; c++)
            {
                var index = rowStart + c;
                string text;
                if (isContributor && items[index] is Contributor contributor)
                    text = contributor.Header ?? "";
                else if (!isContributor && items[index] is Donor donor)
                    text = donor.PatronName ?? "";
                else
                    text = "";

                if (string.IsNullOrWhiteSpace(text)) continue;

                var (layout, height) = CreateLayout(rc, text, 12f, columnW - 6f, CanvasWordWrapping.Wrap);
                var item = new CreditNameItem
                {
                    Layout = layout,
                    X = startX + c * (columnW + gapX),
                    Top = y,
                    Width = columnW,
                    Height = MathF.Max(height, 18f),
                    Index = _creditNames.Count,
                    IsContributor = isContributor,
                    SourceIndex = index,
                    DisplayName = text
                };
                _creditNames.Add(item);
                if (item.Height > rowHeight) rowHeight = item.Height;
            }
            if (rowHeight <= 0f) rowHeight = 18f;
            y += rowHeight + rowGap;
        }

        return y;
    }

    // -------------------- Frame pipeline --------------------

    public void Draw(CanvasControl canvas, CanvasDrawingSession ds, CrtDrawState st)
    {
        var width = (float)canvas.ActualWidth;
        var height = (float)canvas.ActualHeight;
        if (width <= 1f || height <= 1f) return;

        var dpiScale = canvas.Dpi <= 0 ? 1f : (float)(canvas.Dpi / 96.0);
        var layout = ComputeLayout(width, height);
        _canvasW = width;
        _canvasH = height;

        var left = (int)MathF.Round((float)layout.Glass.X * dpiScale);
        var top = (int)MathF.Round((float)layout.Glass.Y * dpiScale);
        var w = Math.Max(16, (int)MathF.Round((float)layout.Glass.Width * dpiScale));
        var h = Math.Max(12, (int)MathF.Round((float)layout.Glass.Height * dpiScale));
        _glassDipRect = new Rect(left / dpiScale, top / dpiScale, w / dpiScale, h / dpiScale);
        _glassRadiusDip = layout.GlassRadius;

        EnsureLayoutResources(canvas, layout, dpiScale);
        EnsureTargets(canvas, w, h);
        if (_postEffect == null || _contentTarget == null || _signalTarget == null || _warpTarget == null || _postTarget == null)
            return;

        EnsureTextFormats();
        EnsureContentLayout(canvas);

        var effectTime = st.MotionEnabled ? (float)(st.TimeSeconds % 36000.0) : 0f;

        DrawRoom(ds, st, layout, dpiScale, effectTime);
        DrawCabinetBody(ds, st, layout, dpiScale, effectTime);

        if (st.PowerOffProgress < 1f && st.PowerOnProgress > 0f)
        {
            DrawSpill(ds, st, layout, dpiScale, effectTime);
            DrawFilmGrain(ds);
            BuildPostFrame(canvas, st, layout, dpiScale, effectTime);
            DrawScreen(ds, st, layout, dpiScale, effectTime);
        }

        DrawGlassOverlay(ds, st, layout, dpiScale, effectTime);
        DrawCabinetControls(ds, st, layout, dpiScale, effectTime);
        DrawRoomVignette(ds, layout);
    }

    private void EnsureTargets(ICanvasResourceCreator creator, int w, int h)
    {
        if (_contentTarget == null)
            _contentTarget = new CanvasRenderTarget(creator, VirtualWidth, VirtualHeight, 96f);

        if (_signalTarget == null || _targetW != w || _targetH != h)
        {
            _signalTarget?.Dispose();
            _warpTarget?.Dispose();
            _postTarget?.Dispose();
            _signalTarget = new CanvasRenderTarget(creator, w, h, 96f);
            _warpTarget = new CanvasRenderTarget(creator, w, h, 96f);
            _postTarget = new CanvasRenderTarget(creator, w, h, 96f);
            _targetW = w;
            _targetH = h;
        }

        _postEffect ??= new PixelShaderEffect<CrtScreenEffect>();
        _warpDisplacement ??= new DisplacementMapEffect
        {
            XChannelSelect = EffectChannelSelect.Red,
            YChannelSelect = EffectChannelSelect.Green
        };
        _bloomBlur ??= new GaussianBlurEffect
        {
            BorderMode = EffectBorderMode.Hard,
            Optimization = EffectOptimization.Balanced
        };
    }

    private void BuildPostFrame(ICanvasResourceCreator creator, CrtDrawState st, CrtLayout layout, float dpiScale, float t)
    {
        var pxW = _targetW;
        var pxH = _targetH;
        if (pxW <= 0 || pxH <= 0) return;

        var e = st.Mode == CrtScreenMode.Intro ? st.IntroElapsed : 99f;
        var introSnow = st.Mode == CrtScreenMode.Intro && e >= IntroBarsEnd;
        var introBars = st.Mode == CrtScreenMode.Intro && e < IntroBarsEnd;

        var opaque = st.Mode is CrtScreenMode.Rolling or CrtScreenMode.Dvd || introBars;

        // ---- virtual content ----
        using (var cs = _contentTarget!.CreateDrawingSession())
        {
            cs.Clear(opaque ? ScreenBlack : Colors.Transparent);
            RenderVirtualContent(cs, creator, st, t);
        }

        // ---- signal target: nearest-neighbor upscale with optional vertical roll ----
        float rollPx = 0f;
        if (st.MotionEnabled)
        {
            if (st.Mode == CrtScreenMode.Intro && e < 0.8f)
                rollPx = (1f - e / 0.8f) * pxH * 0.11f * MathF.Sin(e * 44f);
            else if (st.GlitchIntensity > 0f)
                rollPx = pxH * 0.20f * MathF.Sin(t * 27f + st.GlitchSeed) * st.GlitchIntensity;
        }

        using (var ss = _signalTarget!.CreateDrawingSession())
        {
            ss.Clear(opaque ? Colors.Black : Colors.Transparent);
            var src = new Rect(0, 0, VirtualWidth, VirtualHeight);
            ss.DrawImage(_contentTarget, new Rect(0, rollPx, pxW, pxH), src, 1f, CanvasImageInterpolation.NearestNeighbor);
            if (MathF.Abs(rollPx) > 0.5f)
            {
                var wrapOffset = rollPx > 0 ? rollPx - pxH : rollPx + pxH;
                ss.DrawImage(_contentTarget, new Rect(0, wrapOffset, pxW, pxH), src, 1f, CanvasImageInterpolation.NearestNeighbor);
            }
        }

        // ---- CRT warp: curvature + per-line wobble + tear band ----
        var curvature = 0.0105f;
        float jitterPx = 0f, weaveX = 0f, weaveY = 0f, tearAmp = 0f;
        if (st.MotionEnabled)
        {
            jitterPx = 0.75f + st.GlitchIntensity * 4.5f;
            weaveX = (MathF.Sin(t * 2.7f) * 0.30f + MathF.Sin(t * 6.1f + 1.3f) * 0.14f) * 0.6f;
            weaveY = MathF.Sin(t * 1.1f) * 0.4f + MathF.Sin(t * 3.3f + 0.7f) * 0.15f;
            tearAmp = 0.8f + st.GlitchIntensity * 16f;
            if (st.Mode == CrtScreenMode.Intro && e < 0.55f)
            {
                jitterPx += (1f - e / 0.55f) * 3.5f;
                weaveY += (1f - e / 0.55f) * 2.5f * MathF.Sin(e * 30f);
            }
        }

        var maxDisp = BuildWarpMap(creator, pxW, pxH, curvature, jitterPx, weaveX, weaveY, tearAmp, st.TearY, t, st.GlitchSeed);

        _warpDisplacement!.Source = _signalTarget;
        _warpDisplacement.Displacement = _warpMap;
        _warpDisplacement.Amount = 2f * maxDisp;
        using (var ws = _warpTarget!.CreateDrawingSession())
        {
            ws.Clear(Colors.Transparent);
            var rect = new Rect(0, 0, pxW, pxH);
            ws.DrawImage(_warpDisplacement, rect, rect, 1f, CanvasImageInterpolation.Linear);
        }

        // ---- post shader ----
        var snowUnder = 0f;
        var snowOver = 0f;
        if (st.Mode == CrtScreenMode.NoSignal || introSnow)
            snowUnder = 1f;

        var tearY = st.TearY;
        var tearStrength = 0f;
        if (st.MotionEnabled)
        {
            tearStrength = st.Mode == CrtScreenMode.NoSignal ? 0.30f : 0.16f;
            if (st.GlitchIntensity > 0f)
            {
                snowOver = MathF.Max(snowOver, st.GlitchIntensity * 0.42f);
                tearStrength = MathF.Max(tearStrength, st.GlitchIntensity);
                tearY = st.TearY;
            }
            if (st.Mode == CrtScreenMode.Dvd)
                snowOver *= 0.35f;
        }

        var flicker = 1f;
        if (st.MotionEnabled)
        {
            flicker = 1f + 0.011f * MathF.Sin(t * 41.3f) + 0.009f * (Hash01(t * 13.7f) - 0.5f) * 2f;
            if (st.GlitchIntensity > 0f)
                flicker += 0.06f * st.GlitchIntensity * MathF.Sin(t * 93f);
        }

        var brightness = 1.12f;
        var scanline = 0.27f;
        var mask = 0.17f;
        var vignette = 0.55f;
        var cornerRadius = 12f;

        _postEffect!.Sources[0] = _warpTarget;
        _postEffect.ConstantBuffer = new CrtScreenEffect(
            new float2(0f, 0f),
            new float2(pxW, pxH),
            new float2(VirtualWidth, VirtualHeight),
            t,
            flicker,
            snowUnder,
            snowOver,
            scanline,
            mask,
            vignette,
            cornerRadius,
            brightness,
            tearY,
            tearStrength);

        using (var ps = _postTarget!.CreateDrawingSession())
        {
            ps.Clear(Colors.Transparent);
            var rect = new Rect(0, 0, pxW, pxH);
            ps.DrawImage(_postEffect, rect, rect, 1f, CanvasImageInterpolation.Linear);
        }

        _bloomBlur!.Source = _postTarget;
        _bloomBlur.BlurAmount = MathF.Max(5f, pxH * 0.020f);
    }

    private float BuildWarpMap(ICanvasResourceCreator creator, float pxW, float pxH, float curvature, float jitterPx,
        float weaveX, float weaveY, float tearAmp, float tearY, float t, float glitchSeed)
    {
        const int mapLongSide = 144;
        var mapW = pxW >= pxH ? mapLongSide : Math.Max(4, (int)MathF.Round(mapLongSide * pxW / pxH));
        var mapH = pxH >= pxW ? mapLongSide : Math.Max(4, (int)MathF.Round(mapLongSide * pxH / pxW));

        var halfShort = MathF.Min(pxW, pxH) * 0.5f;
        const float radiusSqMax = 4.2f;
        var maxDisp = curvature * MathF.Max(pxW, pxH) * 0.5f * radiusSqMax + jitterPx + tearAmp +
                      MathF.Abs(weaveY) + MathF.Abs(weaveX) + 0.01f;
        var denom = 2f * maxDisp;

        var length = mapW * mapH * 4;
        if (_warpPixels == null || _warpPixels.Length != length)
            _warpPixels = new byte[length];

        // The curvature field only changes with the size; the animated parts are folded in each frame.
        for (var y = 0; y < mapH; y++)
        {
            var fy = (y + 0.5f) / mapH;
            var dy = (fy - 0.5f) * pxH;
            var rowNoise = Hash01(y * 0.731f + t * 11.3f + glitchSeed * 3.1f) * 2f - 1f;
            var bandDist = MathF.Abs(fy - tearY);
            bandDist = MathF.Min(bandDist, 1f - bandDist);
            var band = 1f - SmoothStep(0.008f, 0.04f, bandDist);
            var tearShift = band * tearAmp * (0.55f + 0.45f * MathF.Sin(dy * 0.07f + t * 17f));

            for (var x = 0; x < mapW; x++)
            {
                var dx = ((x + 0.5f) / mapW - 0.5f) * pxW;
                var r2 = MathF.Min((dx * dx + dy * dy) / (halfShort * halfShort), radiusSqMax);
                var curveX = curvature * dx * r2;
                var curveY = curvature * dy * r2;
                var totalX = curveX + rowNoise * jitterPx + weaveX + tearShift;
                var totalY = curveY + weaveY;

                var offset = (y * mapW + x) * 4;
                _warpPixels[offset] = 128;
                _warpPixels[offset + 1] = ToByte(0.5f + totalY / denom);
                _warpPixels[offset + 2] = ToByte(0.5f + totalX / denom);
                _warpPixels[offset + 3] = 255;
            }
        }

        // The displacement map is sampled in the effect's DIP space, so its DPI must stretch
        // the low-res grid across the whole target; otherwise only a corner is covered.
        var mapDpi = 96f * mapW / pxW;
        if (_warpMap == null || _mapW != mapW || _mapH != mapH || MathF.Abs(_mapDpi - mapDpi) > 0.01f)
        {
            _warpMap?.Dispose();
            _warpMap = CanvasBitmap.CreateFromBytes(creator, _warpPixels, mapW, mapH,
                DirectXPixelFormat.B8G8R8A8UIntNormalized, mapDpi);
            _mapW = mapW;
            _mapH = mapH;
            _mapDpi = mapDpi;
        }
        else
        {
            _warpMap.SetPixelBytes(_warpPixels);
        }

        return maxDisp;
    }

    // -------------------- Virtual content --------------------

    private void RenderVirtualContent(CanvasDrawingSession ds, ICanvasResourceCreator rc, CrtDrawState st, float t)
    {
        _currentRc = rc;
        ds.TextAntialiasing = CanvasTextAntialiasing.Aliased;
        ds.Antialiasing = CanvasAntialiasing.Aliased;

        switch (st.Mode)
        {
            case CrtScreenMode.Intro:
                RenderIntro(ds, st);
                break;
            case CrtScreenMode.Rolling:
                RenderRolling(ds, rc, st);
                break;
            case CrtScreenMode.NoSignal:
                RenderNoSignal(ds, rc, st);
                break;
            case CrtScreenMode.Dvd:
                RenderDvd(ds, rc, st);
                break;
        }
    }

    private void RenderIntro(CanvasDrawingSession ds, CrtDrawState st)
    {
        if (st.IntroElapsed >= IntroBarsEnd)
        {
            // Static burst between channels; snow comes from the shader behind this OSD tag.
            DrawOsdTag(ds, "AV-1", 14f, 12f);
            return;
        }

        var barW = VirtualWidth / IntroBarColors.Length;
        for (var i = 0; i < IntroBarColors.Length; i++)
            ds.FillRectangle(i * barW, 0, barW + 1f, VirtualHeight, IntroBarColors[i]);

        ds.FillRectangle(0, VirtualHeight - 52f, VirtualWidth, 52f, ScreenBlack);
        ds.DrawText("AV-1", 16f, 14f, Cream, _fmtLeft24!);
        ds.DrawText("COLOR", new Rect(0, VirtualHeight - 40f, VirtualWidth, 32f), Amber, _fmtCenter12!);
    }

    private void DrawOsdTag(CanvasDrawingSession ds, string text, float x, float y)
    {
        var w = MeasureWidth(_currentRc!, text, 12f) + 14f;
        ds.FillRectangle(new Rect(x - 6f, y - 4f, w, 22f), Color.FromArgb(210, 0, 0, 0));
        ds.DrawRectangle(new Rect(x - 6f, y - 4f, w, 22f), Color.FromArgb(150, 255, 204, 102), 1f);
        ds.DrawText(text, x, y, Cream, _fmtLeft12Space!);
    }

    private ICanvasResourceCreator? _currentRc;

    private void RenderRolling(CanvasDrawingSession ds, ICanvasResourceCreator rc, CrtDrawState st)
    {
        var offset = st.CreditsOffset;

        foreach (var item in _creditTexts)
        {
            var screenY = offset + item.Top;
            if (screenY + item.Height < -6f || screenY > VirtualHeight + 6f) continue;
            var alpha = EdgeFade(screenY, item.Height);
            ds.DrawTextLayout(item.Layout, item.X, MathF.Round(screenY), WithAlpha(item.Color, alpha));
        }

        foreach (var item in _creditNames)
        {
            var screenY = offset + item.Top;
            if (screenY + item.Height < -6f || screenY > VirtualHeight + 6f) continue;

            var focusY = VirtualHeight * 0.5f;
            var falloff = MathF.Max(VirtualHeight * 0.30f, 64f);
            var centerY = screenY + item.Height * 0.5f;
            var prox = Math.Clamp(1f - MathF.Abs(centerY - focusY) / falloff, 0f, 1f);
            var hovered = st.HoveredCreditIndex == item.Index;

            var alpha = hovered ? 1f : 0.28f + 0.72f * prox;
            var color = hovered ? Amber : Cream;
            alpha *= EdgeFade(screenY, item.Height);

            var y = MathF.Round(screenY);
            if (hovered)
            {
                ds.FillRectangle(new Rect(item.X + 2f, y - 2f, item.Width - 4f, item.Height + 2f),
                    Color.FromArgb((byte)(alpha * 42f), 255, 190, 90));
                ds.FillRectangle(new Rect(item.X + 10f, y + item.Height - 1f, item.Width - 20f, 1f),
                    WithAlpha(Amber, alpha));
            }
            ds.DrawTextLayout(item.Layout, item.X, y, WithAlpha(color, alpha));
        }

        // Epilogue logo
        var logoY = offset + _logoTop;
        if (_logoBitmap != null && logoY + 48f > -6f && logoY < VirtualHeight + 6f)
        {
            var logoRect = new Rect(VirtualWidth * 0.5f - 24f, MathF.Round(logoY), 48f, 48f);
            var logoAlpha = EdgeFade(logoY, 48f);
            ds.DrawImage(_logoBitmap, logoRect, new Rect(0, 0, _logoBitmap.SizeInPixels.Width, _logoBitmap.SizeInPixels.Height),
                logoAlpha, CanvasImageInterpolation.NearestNeighbor);
        }

        DrawOsd(ds, rc, st);
        DrawTransport(ds, rc, st);
        DrawCloseButton(ds, st);
        DrawInfoCard(ds, rc, st);
        DrawHint(ds, st);
    }

    private float EdgeFade(float top, float height)
    {
        var fade = 1f;
        const float margin = 24f;
        if (top < margin) fade *= Math.Clamp((top + height) / margin, 0f, 1f);
        if (top + height > VirtualHeight - margin)
            fade *= Math.Clamp((VirtualHeight - top) / margin, 0f, 1f);
        return Math.Clamp(fade, 0f, 1f);
    }

    private void DrawOsd(CanvasDrawingSession ds, ICanvasResourceCreator rc, CrtDrawState st)
    {
        var opacity = Math.Clamp(st.OsdOpacity, 0f, 1f);
        if (opacity <= 0.01f) return;

        var speed = string.IsNullOrEmpty(st.ChannelOsdText) ? st.SpeedText : st.ChannelOsdText;
        var line1 = $"AV-1  {st.PlayStateText}  {speed}";
        var nowPlaying = st.NowPlayingText;

        var w1 = MeasureWidth(rc, line1, 12f);
        var w2 = string.IsNullOrWhiteSpace(nowPlaying) ? 0f : MathF.Min(270f, MeasureWidth(rc, nowPlaying, 12f));
        var boxW = MathF.Max(w1, w2) + 20f;
        var hasNow = !string.IsNullOrWhiteSpace(nowPlaying);
        var boxH = hasNow ? 44f : 24f;
        var box = new Rect(VirtualWidth - 12f - boxW, 12f, boxW, boxH);

        ds.FillRectangle(box, Color.FromArgb((byte)(opacity * 205f), 0, 0, 0));
        ds.DrawRectangle(box, Color.FromArgb((byte)(opacity * 145f), 255, 176, 0), 1f);
        ds.DrawText(line1, (float)box.X + 10f, (float)box.Y + 5f, WithAlpha(Amber, opacity), _fmtLeft12Space!);

        if (hasNow)
        {
            ds.FillRectangle(new Rect(box.X + 8, box.Y + 23, box.Width - 16, 1), Color.FromArgb((byte)(opacity * 110f), 255, 176, 0));
            var fmt = _fmtLeft12!;
            var prevWrap = fmt.WordWrapping;
            var prevTrim = fmt.TrimmingGranularity;
            var prevSign = fmt.TrimmingSign;
            fmt.WordWrapping = CanvasWordWrapping.NoWrap;
            fmt.TrimmingGranularity = CanvasTextTrimmingGranularity.Character;
            fmt.TrimmingSign = CanvasTrimmingSign.Ellipsis;
            ds.DrawText(nowPlaying, new Rect(box.X + 10f, box.Y + 27f, box.Width - 20f, 16f),
                WithAlpha(Cream, opacity), fmt);
            fmt.WordWrapping = prevWrap;
            fmt.TrimmingGranularity = prevTrim;
            fmt.TrimmingSign = prevSign;
        }
    }

    private void DrawTransport(CanvasDrawingSession ds, ICanvasResourceCreator rc, CrtDrawState st)
    {
        var progress = Math.Clamp(st.ScrubProgress, 0f, 1f);
        var bar = ScrubberBarRect;

        ds.DrawText(st.TimeText, 16f, VirtualHeight - 46f, Color.FromArgb(190, 255, 204, 102), _fmtLeft12!);

        ds.FillRectangle(bar, Color.FromArgb(150, 0, 0, 0));
        ds.DrawRectangle(bar, Color.FromArgb(140, 255, 176, 0), 1f);
        var fillW = MathF.Round(progress * (float)bar.Width);
        if (fillW > 0f)
            ds.FillRectangle(new Rect(bar.X, bar.Y, fillW, bar.Height), Color.FromArgb(230, 255, 204, 102));

        var thumbW = 6f;
        var thumbX = MathF.Round((float)(bar.X + progress * bar.Width - thumbW * 0.5));
        var thumbAlpha = st.ScrubberHovered ? 255 : 130;
        ds.FillRectangle(new Rect(thumbX, bar.Y - 4f, thumbW, bar.Height + 8f), Color.FromArgb((byte)thumbAlpha, 255, 204, 102));
    }

    private void DrawCloseButton(CanvasDrawingSession ds, CrtDrawState st)
    {
        var hovered = st.HoverControl == CrtControlHover.CloseButton;
        var rect = CloseButtonRect;
        ds.FillRectangle(rect, hovered ? Color.FromArgb(230, 80, 55, 10) : Color.FromArgb(205, 0, 0, 0));
        ds.DrawRectangle(rect, hovered ? Amber : Color.FromArgb(150, 255, 176, 0), 1f);
        ds.DrawText("< ESC", new Rect(rect.X, rect.Y + 4f, rect.Width, 20f), hovered ? Cream : Amber, _fmtCenter12!);
    }

    private void DrawInfoCard(CanvasDrawingSession ds, ICanvasResourceCreator rc, CrtDrawState st)
    {
        if (!st.InfoCardVisible) return;

        const float maxW = 372f;
        float bodyH = 0f;
        CanvasTextLayout? bodyLayout = null;
        if (!string.IsNullOrWhiteSpace(st.InfoCardBody))
        {
            var (layout, height) = CreateLayout(rc, st.InfoCardBody, 12f, maxW - 28f, CanvasWordWrapping.Wrap);
            bodyLayout = layout;
            bodyH = height;
        }
        var titleH = 20f;
        var boxH = 12f + titleH + (bodyH > 0f ? 8f + bodyH : 0f) + 10f;
        var box = new Rect((VirtualWidth - maxW) * 0.5f, VirtualHeight - 62f - boxH, maxW, boxH);

        ds.FillRectangle(box, Color.FromArgb(232, 0, 0, 0));
        ds.DrawRectangle(box, Color.FromArgb(200, 255, 176, 0), 2f);
        ds.DrawRectangle(new Rect(box.X + 3f, box.Y + 3f, box.Width - 6f, box.Height - 6f), Color.FromArgb(90, 255, 176, 0), 1f);

        ds.DrawText(st.InfoCardTitle, new Rect(box.X + 10f, box.Y + 9f, box.Width - 20f, 24f), Amber, _fmtCenter12!);
        if (bodyLayout != null)
        {
            ds.FillRectangle(new Rect(box.X + 14, box.Y + 12 + titleH, box.Width - 28, 1), Color.FromArgb(110, 255, 176, 0));
            ds.DrawTextLayout(bodyLayout, (float)box.X + 14f, MathF.Round((float)(box.Y + 12 + titleH + 6)), Cream);
            bodyLayout.Dispose();
        }
    }

    private void DrawHint(CanvasDrawingSession ds, CrtDrawState st)
    {
        if (string.IsNullOrWhiteSpace(st.ControlsHint)) return;
        var prevWrap = _fmtRight12!.WordWrapping;
        var prevTrim = _fmtRight12.TrimmingGranularity;
        var prevSign = _fmtRight12.TrimmingSign;
        _fmtRight12.WordWrapping = CanvasWordWrapping.NoWrap;
        _fmtRight12.TrimmingGranularity = CanvasTextTrimmingGranularity.Character;
        _fmtRight12.TrimmingSign = CanvasTrimmingSign.Ellipsis;
        ds.DrawText(st.ControlsHint, new Rect(110f, VirtualHeight - 46f, VirtualWidth - 126f, 18f),
            Color.FromArgb(150, 255, 204, 102), _fmtRight12);
        _fmtRight12.WordWrapping = prevWrap;
        _fmtRight12.TrimmingGranularity = prevTrim;
        _fmtRight12.TrimmingSign = prevSign;
    }

    private void RenderNoSignal(CanvasDrawingSession ds, ICanvasResourceCreator rc, CrtDrawState st)
    {
        var titleAlpha = st.NoSignalBlinkOn ? 1f : 0.32f;
        const float titleSize = 36f;
        var titleW = MeasureWidth(rc, st.NoSignalTitle, titleSize);
        var titleRect = new Rect((VirtualWidth - MathF.Min(430f, titleW + 34f)) * 0.5f, 150f,
            MathF.Min(430f, titleW + 34f), 50f);
        ds.FillRectangle(titleRect, Color.FromArgb((byte)(titleAlpha * 210f), 0, 0, 0));
        ds.DrawRectangle(titleRect, Color.FromArgb((byte)(titleAlpha * 120f), 255, 176, 0), 1f);
        ds.DrawText(st.NoSignalTitle, new Rect(0, 156f, VirtualWidth, 54f), WithAlpha(Cream, titleAlpha), _fmtCenter36!);

        if (st.NoSignalUnlockVisible && !string.IsNullOrWhiteSpace(st.NoSignalUnlockText))
        {
            var (layout, height) = CreateLayout(rc, st.NoSignalUnlockText, 12f, 360f, CanvasWordWrapping.Wrap);
            var y = 214f;
            ds.FillRectangle(new Rect(60f, y - 6f, VirtualWidth - 120f, height + 12f), Color.FromArgb(185, 0, 0, 0));
            ds.DrawTextLayout(layout, (VirtualWidth - 360f) * 0.5f, y, Amber);
            layout.Dispose();
        }

        if (!string.IsNullOrWhiteSpace(st.ExitHint))
        {
            var w = MathF.Min(VirtualWidth - 24f, MeasureWidth(rc, st.ExitHint, 12f) + 22f);
            var x = (VirtualWidth - w) * 0.5f;
            var y = VirtualHeight - 38f;
            ds.FillRectangle(new Rect(x, y - 4f, w, 24f), Color.FromArgb(170, 0, 0, 0));
            ds.DrawText(st.ExitHint, new Rect(0, y, VirtualWidth, 20f), Amber, _fmtCenter12!);
        }
    }

    private void RenderDvd(CanvasDrawingSession ds, ICanvasResourceCreator rc, CrtDrawState st)
    {
        var x = st.DvdLogoX;
        var y = st.DvdLogoY;
        var color = st.DvdLogoColor;

        ds.DrawText("DVD", new Rect(x, y, DvdLogoWidth, 44f), color, _fmtDvdTitle!);
        var badge = new Rect(x + DvdLogoWidth * 0.5f - 28f, y + 40f, 56f, 15f);
        ds.FillRoundedRectangle(badge, 7.5f, 7.5f, color);
        ds.DrawText("VIDEO", new Rect(badge.X, badge.Y + 1f, badge.Width, 14f), Color.FromArgb(255, 8, 8, 10), _fmtDvdBadge!);

        if (st.DvdPerfectVisible)
        {
            var w = MeasureWidth(rc, st.DvdPerfectText, 24f) + 24f;
            var r = new Rect((VirtualWidth - w) * 0.5f, VirtualHeight * 0.5f - 22f, w, 36f);
            ds.FillRectangle(r, Color.FromArgb(210, 0, 0, 0));
            ds.DrawRectangle(r, Color.FromArgb(200, 255, 176, 0), 1f);
            ds.DrawText(st.DvdPerfectText, new Rect(0, r.Y + 6f, VirtualWidth, 30f), Amber, _fmtCenter24!);
        }

        if (!string.IsNullOrWhiteSpace(st.ExitHint))
        {
            var w = MathF.Min(VirtualWidth - 24f, MeasureWidth(rc, st.ExitHint, 12f) + 22f);
            var bx = (VirtualWidth - w) * 0.5f;
            var by = VirtualHeight - 38f;
            ds.FillRectangle(new Rect(bx, by - 4f, w, 24f), Color.FromArgb(170, 0, 0, 0));
            ds.DrawText(st.ExitHint, new Rect(0, by, VirtualWidth, 20f), Amber, _fmtCenter12!);
        }
    }

    private float MeasureWidth(ICanvasResourceCreator rc, string text, float size)
    {
        using var fmt = new CanvasTextFormat
        {
            FontFamily = _pixelFamily,
            FontSize = size,
            WordWrapping = CanvasWordWrapping.NoWrap
        };
        using var layout = new CanvasTextLayout(rc, text ?? "", fmt, 4000f, 200f);
        return MathF.Ceiling((float)layout.LayoutBounds.Width);
    }

    // -------------------- Small helpers --------------------

    private static Color WithAlpha(Color color, float alpha) =>
        Color.FromArgb((byte)Math.Clamp((int)MathF.Round(alpha * 255f), 0, 255), color.R, color.G, color.B);

    private static byte ToByte(float normalized) =>
        (byte)Math.Round(Math.Clamp(normalized, 0f, 1f) * 255f);

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        var v = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return v * v * (3f - 2f * v);
    }

    private static float Hash01(float value)
    {
        var f = MathF.Sin(value * 12.9898f) * 43758.5453f;
        return f - MathF.Floor(f);
    }

    private static float Frac(float v) => v - MathF.Floor(v);

    private static float EaseOutCubic(float v)
    {
        v = 1f - Math.Clamp(v, 0f, 1f);
        return 1f - v * v * v;
    }

    private static float EaseInQuad(float v)
    {
        v = Math.Clamp(v, 0f, 1f);
        return v * v;
    }
}
