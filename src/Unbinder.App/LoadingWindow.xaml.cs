using System.Windows;

namespace Unbinder;

public partial class LoadingWindow : Window
{
    public LoadingWindow()
    {
        InitializeComponent();
    }

    private void LoadingVideo_Loaded(object sender, RoutedEventArgs e)
    {
        LoadingVideo.Play();
    }

    private void LoadingVideo_MediaEnded(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void LoadingVideo_MediaFailed(object sender, ExceptionRoutedEventArgs e)
    {
        // Never block startup if a machine cannot decode the bundled video.
        Close();
    }
}
