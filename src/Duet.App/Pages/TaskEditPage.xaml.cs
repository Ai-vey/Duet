using Duet.App.ViewModels;

namespace Duet.App.Pages;

public partial class TaskEditPage : ContentPage
{
    public TaskEditPage(TaskEditViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
