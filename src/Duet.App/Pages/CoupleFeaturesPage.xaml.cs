using Duet.App.Services;
using Duet.App.ViewModels;

namespace Duet.App.Pages;

public partial class CoupleFeaturesPage : ContentPage
{
    public CoupleFeaturesPage(CoupleFeaturesViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (BindingContext is CoupleFeaturesViewModel vm)
            _ = UiGuard.RunAsync(async () =>
            {
                vm.Init();
                await vm.LoadAllAsync();
            });
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        if (BindingContext is CoupleFeaturesViewModel vm) vm.Detach();
    }
}
