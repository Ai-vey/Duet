using Duet.App.Services;
using Duet.App.ViewModels;

namespace Duet.App.Pages;

public partial class BudgetPage : ContentPage
{
    public BudgetPage(BudgetViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (BindingContext is BudgetViewModel vm)
            _ = UiGuard.RunAsync(async () =>
            {
                vm.Init();
                await vm.LoadAsync();
            });
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        if (BindingContext is BudgetViewModel vm) vm.Detach();
    }
}
