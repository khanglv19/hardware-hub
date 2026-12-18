using HardwareHub.App.ViewModels;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Partners;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;

namespace HardwareHub.App.Views;

public sealed partial class PosPage : Page
{
    // Giữ một phiên bán hàng suốt thời gian app chạy để đơn đang giữ không mất khi chuyển màn hình.
    public PosViewModel ViewModel { get; } = App.Services.GetRequiredService<PosViewModel>();

    public PosPage()
    {
        InitializeComponent();
        NavigationCacheMode = NavigationCacheMode.Required;
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        ProductSearch.Focus(FocusState.Programmatic);
        // Từ màn hình Báo giá: (id, true) = sửa báo giá, (id, false) = chuyển thành đơn
        if (e.Parameter is (Guid quotationId, bool edit)) await ViewModel.LoadQuotationAsync(quotationId, edit);
    }

    private void OnProductQuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args) =>
        ViewModel.SubmitProductSearchCommand.Execute(args.ChosenSuggestion as ProductSearchItem);

    private void OnCustomerTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput) ViewModel.SearchCustomersCommand.Execute(null);
    }

    private void OnCustomerQuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        var chosen = args.ChosenSuggestion as CustomerDto ?? ViewModel.CustomerSuggestions.FirstOrDefault();
        if (chosen is not null) ViewModel.SelectCustomerCommand.Execute(chosen);
        ProductSearch.Focus(FocusState.Programmatic);
    }

    private void OnWalkIn(object sender, RoutedEventArgs e) => ViewModel.SelectCustomerCommand.Execute(null);

    private void OnRemoveLine(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: CartLineViewModel line }) ViewModel.RemoveLineCommand.Execute(line);
    }

    private void OnCashNote(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: CashNote note }) ViewModel.AddCashNoteCommand.Execute(note);
    }

    private void OnResumeHeld(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is HeldOrder order) ViewModel.ResumeOrderCommand.Execute(order);
    }

    private void OnFocusSearch(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e) { ProductSearch.Focus(FocusState.Keyboard); e.Handled = true; }
    private void OnFocusCustomer(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e) { CustomerSearch.Focus(FocusState.Keyboard); e.Handled = true; }
    private void OnCheckout(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e) { ViewModel.CheckoutCommand.Execute(null); e.Handled = true; }
    private void OnHold(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e) { ViewModel.HoldOrderCommand.Execute(null); e.Handled = true; }
}
