using Duet.App.ViewModels;

namespace Duet.App.Pages;

public partial class EventEditPage : ContentPage
{
    public EventEditPage(EventEditViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
