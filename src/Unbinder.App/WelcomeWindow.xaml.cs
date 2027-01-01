using System.Windows;
using Unbinder.Services;

namespace Unbinder;

public partial class WelcomeWindow : Window
{
    public SupabaseAuthResult? AuthSession { get; private set; }
    public string CreatorName { get; private set; } = "Guest";

    public WelcomeWindow()
    {
        InitializeComponent();
    }

    private void LoadingVideo_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            LoadingVideo.Play();
        }
        catch
        {
            ShowWelcomeContent();
        }
    }

    private void LoadingVideo_MediaEnded(object sender, RoutedEventArgs e)
    {
        ShowWelcomeContent();
    }

    private void LoadingVideo_MediaFailed(object sender, ExceptionRoutedEventArgs e)
    {
        // Video playback is optional; never prevent the user from opening the app.
        ShowWelcomeContent();
    }

    private void ShowWelcomeContent()
    {
        LoadingVideo.Stop();
        LoadingScreen.Visibility = Visibility.Collapsed;
        WelcomeContent.Visibility = Visibility.Visible;
    }

    private void SignIn_Click(object sender, RoutedEventArgs e)
    {
        OpenAccountAccess(CommunityAccessMode.SignIn);
    }

    private void SignUp_Click(object sender, RoutedEventArgs e)
    {
        OpenAccountAccess(CommunityAccessMode.SignUp);
    }

    private void Guest_Click(object sender, RoutedEventArgs e)
    {
        AuthSession = null;
        CreatorName = "Guest";
        DialogResult = true;
    }

    private void OpenAccountAccess(CommunityAccessMode mode)
    {
        var access = new CommunityAccessWindow(mode) { Owner = this };
        if (access.ShowDialog() != true)
            return;

        AuthSession = access.AuthSession;
        CreatorName = access.CreatorName;
        DialogResult = true;
    }
}
