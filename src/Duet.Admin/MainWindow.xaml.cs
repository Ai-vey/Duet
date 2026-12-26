using System.Windows;
using System.Windows.Input;
using Duet.Admin.Services;
using Duet.Admin.ViewModels;

namespace Duet.Admin;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm = new(new AdminClient());

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;
        PasswordInput.Password = _vm.Password;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && !_vm.IsSignedIn && !_vm.IsBusy)
                _vm.SignInCommand.Execute(null);
        };
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e) =>
        _vm.Password = PasswordInput.Password;
}
