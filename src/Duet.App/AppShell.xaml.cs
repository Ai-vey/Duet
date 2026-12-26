using Duet.App.Pages;
using Duet.App.Services;

namespace Duet.App;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();
        Routing.RegisterRoute("taskedit", typeof(TaskEditPage));
        Routing.RegisterRoute("eventedit", typeof(EventEditPage));
        Routing.RegisterRoute("couplefeatures", typeof(CoupleFeaturesPage));

        Loaded += (_, _) => _ = UiGuard.NavigateAsync("//main/tasks");
    }
}
