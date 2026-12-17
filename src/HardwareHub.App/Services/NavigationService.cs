using Microsoft.UI.Xaml.Controls;

namespace HardwareHub.App.Services;

public interface INavigationService
{
    void Attach(Frame frame);
    bool Navigate<TPage>(object? parameter = null) where TPage : Page;
    bool Navigate(Type pageType, object? parameter = null);
}

internal sealed class NavigationService : INavigationService
{
    private Frame? _frame;

    public void Attach(Frame frame) => _frame = frame;

    public bool Navigate<TPage>(object? parameter = null) where TPage : Page => Navigate(typeof(TPage), parameter);

    public bool Navigate(Type pageType, object? parameter = null) =>
        _frame is not null && _frame.CurrentSourcePageType != pageType && _frame.Navigate(pageType, parameter);
}
