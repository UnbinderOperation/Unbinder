using System.Windows;
using Unbinder.Services;

namespace Unbinder;

public partial class CommunityAccessWindow : Window
{
    public SupabaseAuthResult? AuthSession { get; private set; }
    public string CreatorName { get; private set; } = string.Empty;

    public CommunityAccessWindow()
    {
        InitializeComponent();
        AccountView.Completed += (session, name) =>
        {
            AuthSession = session;
            CreatorName = name;
            DialogResult = true;
        };
    }
}
