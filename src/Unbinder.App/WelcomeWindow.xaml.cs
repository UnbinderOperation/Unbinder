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
