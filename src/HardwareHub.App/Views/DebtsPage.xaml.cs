using HardwareHub.App.Helpers;
using HardwareHub.App.ViewModels;
using HardwareHub.Application.Debts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace HardwareHub.App.Views;

public sealed partial class DebtsPage : Page
{
    public DebtsViewModel ViewModel { get; } = App.Services.GetRequiredService<DebtsViewModel>();

    public DebtsPage() => InitializeComponent();

    /// <summary>Phần mềm đọc màn hình đọc tên khách và số nợ cho cả dòng.</summary>
    private void OnDebtorShown(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.Item is not DebtorDto d) return;
        var overdue = d.Overdue > 0 ? $", quá hạn {Format.Money(d.Overdue)}" : "";
        AutomationProperties.SetName(args.ItemContainer, $"{d.Name}, còn nợ {Format.Money(d.Outstanding)}{overdue}");
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e) => await ViewModel.LoadCommand.ExecuteAsync(null);
}
