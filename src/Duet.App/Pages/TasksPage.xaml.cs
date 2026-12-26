using Duet.App.ViewModels;
using Duet.Shared.Contracts;

namespace Duet.App.Pages;

public partial class TasksPage : ContentPage
{
    private readonly TasksViewModel _vm;

    public TasksPage(TasksViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm.Init();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _vm.RefreshCommand.Execute(null);
    }

    private void OnToggleClicked(object? sender, EventArgs e)
    {
        if (sender is Button { BindingContext: TaskDto task })
            _vm.ToggleCompleteCommand.Execute(task);
    }

    private void OnEditTapped(object? sender, EventArgs e)
    {
        if (sender is Border { BindingContext: TaskDto task })
            _vm.OpenEditCommand.Execute(task);
    }

    private void OnAddClicked(object? sender, EventArgs e) => _vm.NewTaskCommand.Execute(null);

    private void OnRefreshClicked(object? sender, EventArgs e) => _vm.RefreshCommand.Execute(null);
}
