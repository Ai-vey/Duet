namespace Duet.App.Pages;

/// <summary>Полноэкранный просмотр фотографии из чата.</summary>
public partial class PhotoViewerPage : ContentPage
{
    private bool _closing;

    public PhotoViewerPage(byte[] bytes)
    {
        InitializeComponent();
        Photo.Source = ImageSource.FromStream(() => new MemoryStream(bytes));
    }

    private async void OnCloseClicked(object? sender, EventArgs e)
    {
        if (_closing) return;
        _closing = true;
        if (Navigation.ModalStack.Count > 0)
            await Navigation.PopModalAsync();
    }
}
