using Duet.App.Services;
using Duet.App.ViewModels;

namespace Duet.App.Pages;

public partial class ChatPage : ContentPage
{
    public ChatPage(ChatViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (BindingContext is ChatViewModel vm)
            _ = UiGuard.RunAsync(async () =>
            {
                vm.Init();
                await vm.LoadAsync();
                await vm.LoadQuotaAsync();
            });
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        if (BindingContext is ChatViewModel vm) vm.Detach();
    }

    public void ScrollToLast()
    {
        if (MessagesList.ItemsSource is IList<ChatMessageItem> items && items.Count > 0)
            MessagesList.ScrollTo(items[^1], position: ScrollToPosition.End, animate: false);
    }
}
