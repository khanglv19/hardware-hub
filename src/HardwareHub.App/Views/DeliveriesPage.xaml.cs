using HardwareHub.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace HardwareHub.App.Views;

public sealed partial class DeliveriesPage : Page
{
    public DeliveriesViewModel ViewModel { get; } = App.Services.GetRequiredService<DeliveriesViewModel>();

    public DeliveriesPage() => InitializeComponent();

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        await ViewModel.SearchCommand.ExecuteAsync(null);
        if (e.Parameter is Guid invoiceId)
        {
            Tabs.SelectedIndex = 1;
            await ViewModel.OpenInvoiceAsync(invoiceId);
        }
    }
}
