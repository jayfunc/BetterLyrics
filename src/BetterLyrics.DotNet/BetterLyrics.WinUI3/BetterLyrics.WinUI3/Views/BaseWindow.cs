using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.ViewModels;
using BetterLyrics.Core.Messages.AppSettings;
using BetterLyrics.WinUI3.Extensions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.UI.Xaml;
using System.Collections.Generic;

namespace BetterLyrics.WinUI3.Views;

public abstract class BaseWindow : Window
{
    private bool _isInitialized;
    private bool _isClosed;

    protected readonly IWindowManagerProvider _windowManagerProvider = Ioc.Default.GetRequiredService<IWindowManagerProvider>();

    protected virtual bool EnableAppThemeChangeSync => true;

    public BaseWindow()
    {
        Activated += BaseWindow_Activated;
        Closed += BaseWindow_Closed;

        // 在构造时注册消息：任务栏模式等窗口会被重挂到父窗口，永远不会被激活，
        // 若等到首次 Activated 才注册，这类窗口的所有 Receive 都不会被调用。
        WeakReferenceMessenger.Default.RegisterAll(this);
        WeakReferenceMessenger.Default.Register<AppThemeChangedMessage>(this, static (r, m) =>
        {
            var window = (BaseWindow)r;
            if (window.EnableAppThemeChangeSync)
            {
                window.OnAppThemeChanged(m);
            }
        });
    }

    private void BaseWindow_Activated(object sender, WindowActivatedEventArgs args)
    {
        if (!_isInitialized)
        {
            _isInitialized = true;
            Activated -= BaseWindow_Activated;

            if (EnableAppThemeChangeSync)
            {
                OnAppThemeChanged();
            }

            foreach (var item in GetAdditionalTrackedViewModels())
            {
                if (item is ITransientViewModel && item is ObservableRecipient observableRecipient)
                {
                    observableRecipient.IsActive = true;
                }
            }
        }
    }

    protected virtual void OnAppThemeChanged(AppThemeChangedMessage? message = null)
    {
        this.SyncTheme();
    }

    public void BaseWindow_Closed(object sender, WindowEventArgs args)
    {
        if (_isClosed)
        {
            return;
        }

        _isClosed = true;

        Activated -= BaseWindow_Activated;
        Closed -= BaseWindow_Closed;

        WeakReferenceMessenger.Default.UnregisterAll(this);
        _windowManagerProvider.OnWindowClosed(this);

        foreach (var item in GetAdditionalTrackedViewModels())
        {
            if (item is ObservableRecipient observableRecipient)
            {
                observableRecipient.IsActive = false;
            }
        }

        MemoryLeakDetector.Track(this);

        foreach (var item in GetAdditionalTrackedViewModels())
        {
            if (item is ITransientViewModel)
            {
                MemoryLeakDetector.Track(item);
            }
        }

        OnClosed();
    }

    protected virtual IEnumerable<object> GetAdditionalTrackedViewModels() => [];

    protected virtual void OnClosed() { }
}
