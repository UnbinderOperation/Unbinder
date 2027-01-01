using System;
using System.Windows;
using Unbinder.Services;

namespace Unbinder;

public enum CommunityAccessMode
{
    Choose,
    SignIn,
    SignUp
}

public partial class CommunityAccessWindow : Window
{
    private readonly CommunityCatalogService _service = new();

    public SupabaseAuthResult? AuthSession { get; private set; }
    public string CreatorName { get; private set; } = string.Empty;

    public CommunityAccessWindow(CommunityAccessMode mode = CommunityAccessMode.Choose)
    {
        InitializeComponent();

        CreateAccountButton.Visibility = mode == CommunityAccessMode.SignIn
            ? Visibility.Collapsed
            : Visibility.Visible;
        SignInButton.Visibility = mode == CommunityAccessMode.SignUp
            ? Visibility.Collapsed
            : Visibility.Visible;

        if (mode == CommunityAccessMode.SignIn)
        {
            CreatorNameLabel.Visibility = Visibility.Collapsed;
            CreatorNameBox.Visibility = Visibility.Collapsed;
            Title = "Sign in to Unbinder";
        }
        else if (mode == CommunityAccessMode.SignUp)
        {
            Title = "Create your Unbinder account";
        }
        else
        {
            Title = "Unbinder account access";
        }
    }

    private async void CreateAccountButton_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateFields(true)) return;
        SetBusy(true, "Creating your account...");
        try
        {
            var signedIn = await _service.SignUpAsync(EmailBox.Text.Trim(), PasswordBox.Password,
                CreatorNameBox.Text.Trim());
            if (!signedIn)
            {
                StatusText.Text = "Account created. Check your email to confirm it, then sign in here.";
                return;
            }

            AuthSession = await _service.SignInAsync(EmailBox.Text.Trim(), PasswordBox.Password);
            CreatorName = CreatorNameBox.Text.Trim();
            DialogResult = true;
        }
        catch (Exception ex)
        {
            AuthSession = null;
            StatusText.Text = ex.Message;
        }
        finally
        {
            if (IsVisible) SetBusy(false, StatusText.Text);
        }
    }

    private async void SignInButton_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateFields(false)) return;
        SetBusy(true, "Signing in...");
        try
        {
            AuthSession = await _service.SignInAsync(EmailBox.Text.Trim(), PasswordBox.Password);
            CreatorName = string.IsNullOrWhiteSpace(CreatorNameBox.Text)
                ? EmailBox.Text.Trim()
                : CreatorNameBox.Text.Trim();
            DialogResult = true;
        }
        catch (Exception ex)
        {
            AuthSession = null;
            StatusText.Text = ex.Message;
        }
        finally
        {
            if (IsVisible) SetBusy(false, StatusText.Text);
        }
    }

    private void GuestButton_Click(object sender, RoutedEventArgs e)
    {
        AuthSession = null;
        CreatorName = "Guest";
        DialogResult = true;
    }

    private bool ValidateFields(bool requireName)
    {
        if (requireName && string.IsNullOrWhiteSpace(CreatorNameBox.Text))
        {
            StatusText.Text = "Enter a display name to create an account.";
            return false;
        }
        if (string.IsNullOrWhiteSpace(EmailBox.Text) || string.IsNullOrWhiteSpace(PasswordBox.Password))
        {
            StatusText.Text = "Enter your email address and password.";
            return false;
        }
        if (PasswordBox.Password.Length < 6)
        {
            StatusText.Text = "Password must be at least 6 characters.";
            return false;
        }
        return true;
    }

    private void SetBusy(bool busy, string message)
    {
        CreateAccountButton.IsEnabled = !busy;
        SignInButton.IsEnabled = !busy;
        StatusText.Text = message;
    }
}