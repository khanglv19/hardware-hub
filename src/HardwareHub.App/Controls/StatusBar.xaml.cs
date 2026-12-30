using HardwareHub.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.System;
using Windows.UI.Core;

namespace HardwareHub.App.Controls;

/// <summary>Thanh trạng thái nằm trong cửa sổ chính nên có ở mọi màn hình, kể cả đăng nhập.</summary>
public sealed partial class StatusBar : UserControl
{
    /// <summary>Hỏi máy chủ, máy in và pin mỗi 5 giây; đồng hồ và Caps Lock xem nửa giây một lần.</summary>
    private const int CheckEvery = 10;

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private int _ticks;

    public StatusBarViewModel ViewModel { get; } = App.Services.GetRequiredService<StatusBarViewModel>();

    public StatusBar()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => Tick();
        Loaded += (_, _) => { Tick(); _timer.Start(); };
        Unloaded += (_, _) => _timer.Stop();
    }

    private void Tick()
    {
        ViewModel.ShowTime(DateTime.Now);
        ViewModel.CapsLockOn = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.CapitalLock).HasFlag(CoreVirtualKeyStates.Locked);
        if (_ticks++ % CheckEvery != 0) return;
        _ = ViewModel.CheckServerAsync();
        _ = ViewModel.CheckMachineAsync();
    }
}
