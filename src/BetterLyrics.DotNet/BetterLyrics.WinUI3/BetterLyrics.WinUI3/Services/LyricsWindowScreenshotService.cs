using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Messages.LyricsWindow;
using BetterLyrics.WinUI3.Helpers;
using CommunityToolkit.Mvvm.Messaging;
using System;

namespace BetterLyrics.WinUI3.Services;

public sealed class LyricsWindowScreenshotService : ILyricsWindowScreenshotService
{
    private readonly IWindowManagerProvider _windowManagerProvider;
    private readonly IGlobalToastProvider _toastProvider;

    public LyricsWindowScreenshotService(IWindowManagerProvider windowManagerProvider,
        IGlobalToastProvider toastProvider)
    {
        _windowManagerProvider = windowManagerProvider;
        _toastProvider = toastProvider;
    }

    public void Capture()
    {
        var search = LyricsWindowCaptureTargetFinder.Find(_windowManagerProvider);
        if (search.Window?.LyricsWindowStatus is not { } status)
        {
            _toastProvider.Show(search.Result == CaptureTargetFindResult.Ambiguous
                    ? "LyricsWindowScreenshotPointToWindow"
                    : "LyricsWindowScreenshotNoWindow",
                null, MessageSeverity.Informational);
            return;
        }

        string filePath;
        try
        {
            filePath = PathHelper.CreateSaveFilePath(SaveLocationKind.Screenshot,
                $"{status.Name} {DateTime.Now:yyyy-MM-dd HH-mm-ss}", ".png");
        }
        catch (Exception ex)
        {
            _toastProvider.Show("ScreenshotFailed", ex.Message, MessageSeverity.Error);
            return;
        }

        WeakReferenceMessenger.Default.Send(new LyricsWindowScreenshotRequestedMessage(status, filePath));
    }
}
