using System;
using System.IO;
using System.Net.Http;
using System.Net.Mail;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Unbinder.Services;

namespace Unbinder;

/// <summary>
/// Loading screen followed by the log in / sign up / guest choice.
/// It is hosted inside an existing window and never opens one of its own.
/// </summary>
public partial class OnboardingView : UserControl
{
    private const int MinimumNewPasswordLength = 8;

    private readonly CommunityCatalogService _service = new();
    private readonly DispatcherTimer _loadingTimer = new();
    private bool _signingUp;
    private bool _started;

    /// <summary>Raised once. The session is null for guests.</summary>
    public event Action<SupabaseAuthResult?, string>? Completed;

    public bool ShowLoadingScreen { get; set; } = true;

    public OnboardingView()
    {
        InitializeComponent();
        _loadingTimer.Tick += (_, _) => FinishLoading();
        Loaded += (_, _) => Start();
    }

    private void Start()
    {
        if (_started) return;
        _started = true;

        if (!ShowLoadingScreen)
        {
            FinishLoading();
            return;
        }

        var videoPath = Path.Combine(AppContext.BaseDirectory, "Assets", "loading.mp4");
        if (File.Exists(videoPath))
        {
            LoadingFallback.Visibility = Visibility.Collapsed;
            LoadingVideo.Visibility = Visibility.Visible;
            LoadingVideo.Source = new Uri(videoPath, UriKind.Absolute);
            LoadingVideo.Play();
            // Safety limit so a stalled video can never trap the user.
            _loadingTimer.Interval = TimeSpan.FromSeconds(15);
        }
        else
        {
            _loadingTimer.Interval = TimeSpan.FromSeconds(2);
        }

        _loadingTimer.Start();
    }

    private void LoadingVideo_MediaEnded(object sender, RoutedEventArgs e) => FinishLoading();

    private void LoadingVideo_MediaFailed(object? sender, ExceptionRoutedEventArgs e) => FinishLoading();

    private void FinishLoading()
    {
        _loadingTimer.Stop();
        if (AccountPanel.Visibility == Visibility.Visible) return;

        LoadingVideo.Close();
        LoadingPanel.Visibility = Visibility.Collapsed;
        AccountPanel.Visibility = Visibility.Visible;
        ShowChoices();
    }

    private void ShowChoices()
    {
        HeadingText.Text = "Welcome to Unbinder";
        SubheadingText.Text = "How would you like to continue?";
        StatusText.Text = string.Empty;
        FormPanel.Visibility = Visibility.Collapsed;
        ChoicePanel.Visibility = Visibility.Visible;
    }

    private void ShowForm(bool signingUp)
    {
        _signingUp = signingUp;
        HeadingText.Text = signingUp ? "Create your account" : "Log in";
        SubheadingText.Text = signingUp
            ? "Your display name is shown on anything you submit to the Community Catalog."
            : "Welcome back.";
        SubmitButton.Content = signingUp ? "Create account" : "Log in";
        SwitchButton.Content = signingUp ? "I already have an account" : "Create a new account";
        NameSection.Visibility = signingUp ? Visibility.Visible : Visibility.Collapsed;
        ConfirmSection.Visibility = signingUp ? Visibility.Visible : Visibility.Collapsed;
        ClearPasswords();
        StatusText.Text = string.Empty;
        ChoicePanel.Visibility = Visibility.Collapsed;
        FormPanel.Visibility = Visibility.Visible;
        UpdatePasswordHint();
        var first = signingUp ? NameBox : EmailBox;
        Dispatcher.BeginInvoke(new Action(() => first.Focus()), DispatcherPriority.Input);
    }

    private void ShowLogin_Click(object sender, RoutedEventArgs e) => ShowForm(false);
    private void ShowSignUp_Click(object sender, RoutedEventArgs e) => ShowForm(true);
    private void Switch_Click(object sender, RoutedEventArgs e) => ShowForm(!_signingUp);
    private void Back_Click(object sender, RoutedEventArgs e) => ShowChoices();
    private void Guest_Click(object sender, RoutedEventArgs e) => Completed?.Invoke(null, "Guest");

    private string Password =>
        ShowPasswordCheck.IsChecked == true ? PasswordPlain.Text : PasswordInput.Password;

    private void ShowPassword_Click(object sender, RoutedEventArgs e)
    {
        var show = ShowPasswordCheck.IsChecked == true;
        if (show) PasswordPlain.Text = PasswordInput.Password;
        else PasswordInput.Password = PasswordPlain.Text;
        PasswordPlain.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        PasswordInput.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ClearPasswords()
    {
        ShowPasswordCheck.IsChecked = false;
        PasswordPlain.Visibility = Visibility.Collapsed;
        PasswordInput.Visibility = Visibility.Visible;
        PasswordPlain.Clear();
        PasswordInput.Clear();
        ConfirmInput.Clear();
    }

    private void PasswordInput_Changed(object sender, RoutedEventArgs e) => UpdatePasswordHint();
    private void PasswordPlain_Changed(object sender, TextChangedEventArgs e) => UpdatePasswordHint();

    private void UpdatePasswordHint()
    {
        var length = Password.Length;
        PasswordHint.Text = length >= MinimumNewPasswordLength
            ? "Password length is OK."
            : $"At least {MinimumNewPasswordLength} characters ({length} so far).";
    }

    private string? Validate()
    {
        if (_signingUp && NameBox.Text.Trim().Length < 2)
            return "Enter a display name with at least 2 characters.";

        var email = EmailBox.Text.Trim();
        if (!MailAddress.TryCreate(email, out var address) || address.Address != email)
            return "Enter a valid email address.";

        if (Password.Length == 0)
            return "Enter your password.";

        if (_signingUp && Password.Length < MinimumNewPasswordLength)
            return $"Use a password with at least {MinimumNewPasswordLength} characters.";

        if (_signingUp && Password != ConfirmInput.Password)
            return "The two passwords do not match.";

        return null;
    }

    private async void Submit_Click(object sender, RoutedEventArgs e)
    {
        var problem = Validate();
        if (problem is not null)
        {
            StatusText.Text = problem;
            return;
        }

        var email = EmailBox.Text.Trim();
        var password = Password;
        FormPanel.IsEnabled = false;
        StatusText.Text = _signingUp ? "Creating your account..." : "Logging in...";
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            if (_signingUp &&
                !await _service.SignUpAsync(email, password, NameBox.Text.Trim(), timeout.Token))
            {
                ShowForm(false);
                StatusText.Text = "Almost done: check your email for a confirmation link, then log in here.";
                return;
            }

            var session = await _service.SignInAsync(email, password, timeout.Token);
            ClearPasswords();
            Completed?.Invoke(session, session.DisplayName ?? email);
        }
        catch (Exception ex)
        {
            StatusText.Text = Describe(ex);
        }
        finally
        {
            FormPanel.IsEnabled = true;
        }
    }

    private static string Describe(Exception ex)
    {
        if (ex is HttpRequestException)
            return "Could not reach the account server. Check your connection, or use Back to continue as a guest.";
        if (ex is TaskCanceledException)
            return "The account server took too long to answer. Please try again.";
        if (ex.Message.Contains("Invalid login credentials", StringComparison.OrdinalIgnoreCase))
            return "That email and password do not match an account.";
        if (ex.Message.Contains("Email not confirmed", StringComparison.OrdinalIgnoreCase))
            return "Confirm your email address first, using the link we sent you.";
        if (ex.Message.Contains("already registered", StringComparison.OrdinalIgnoreCase))
            return "An account with this email already exists. Log in instead.";
        return ex.Message;
    }
}
