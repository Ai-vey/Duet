using Duet.App.ViewModels;

namespace Duet.App.Pages;

public partial class CalendarPage : ContentPage
{
    private readonly CalendarViewModel _vm;

    public CalendarPage(CalendarViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm.Init();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _vm.RefreshCommand.Execute(null);
    }

    private void OnDayTapped(object? sender, EventArgs e)
    {
        if (sender is Border { BindingContext: CalendarDay day })
            _vm.SelectDayCommand.Execute(day);
    }

    private void OnEventTapped(object? sender, EventArgs e)
    {
        if (sender is Border { BindingContext: CalendarEventItem item })
            _vm.EditEventCommand.Execute(item);
    }

    private void OnAddClicked(object? sender, EventArgs e) => _vm.NewEventCommand.Execute(null);

    private void OnRefreshClicked(object? sender, EventArgs e) => _vm.RefreshCommand.Execute(null);
}
