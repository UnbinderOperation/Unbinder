using System;
using System.Diagnostics;
using System.Net.Http;
using System.Net.Mail;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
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
    private const int FrameCount = 53;
    private const int FramesPerRow = 9;
    private const int FrameWidth = 240;
    private const int FrameHeight = 248;
    private const int FramesPerSecond = 15;

    private readonly CommunityCatalogService _service = new();
    private readonly DispatcherTimer _loadingTimer = new();
    private bool _signingUp;
    private bool _started;
    private bool _formOpen;

    /// <summary>Raised once. The session is null for guests.</summary>
    public event Action<SupabaseAuthResult?, string>? Completed;

    public bool ShowLoadingScreen { get; set; } = true;

    public OnboardingView()
    {
        InitializeComponent();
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

        PlayLoadingAnimation();
    }

    // The animation is a sheet of transparent frames, because WPF video playback has no transparency.
    private void PlayLoadingAnimation()
    {
        var sheet = new BitmapImage(new Uri("pack://application:,,,/Assets/loading-sprite.png", UriKind.Absolute));
        var frames = new CroppedBitmap[FrameCount];
        for (var i = 0; i < FrameCount; i++)
            frames[i] = new CroppedBitmap(sheet, new Int32Rect(
                i % FramesPerRow * FrameWidth, i / FramesPerRow * FrameHeight, FrameWidth, FrameHeight));

        var clock = Stopwatch.StartNew();
        LoadingImage.Source = frames[0];
        _loadingTimer.Interval = TimeSpan.FromSeconds(1.0 / FramesPerSecond);
        _loadingTimer.Tick += (_, _) =>
        {
            var index = (int)(clock.Elapsed.TotalSeconds * FramesPerSecond);
            if (index >= FrameCount) FinishLoading();
            else LoadingImage.Source = frames[index];
        };
        _loadingTimer.Start();
    }

    private void FinishLoading()
    {
        _loadingTimer.Stop();
        if (AccountPanel.Visibility == Visibility.Visible) return;

        LoadingPanel.Visibility = Visibility.Collapsed;
        AccountPanel.Visibility = Visibility.Visible;
        LanguagePicker.SelectedValue = LocalizationManager.CurrentLanguage;
        ShowChoices();
    }

    private static string L(string key) => LocalizationManager.GetText("Onb" + key);

    private static string L(string key, params object[] values) => string.Format(L(key), values);

    private void LanguagePicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LanguagePicker.SelectedValue is not string code || code == LocalizationManager.CurrentLanguage) return;
        LocalizationManager.SetLanguage(code);
        StatusText.Text = string.Empty;
        ApplyTexts();
    }

    // Texts set from code; everything else in the view follows DynamicResource.
    private void ApplyTexts()
    {
        HeadingText.Text = !_formOpen ? L("Welcome") : _signingUp ? L("CreateTitle") : L("LogIn");
        SubheadingText.Text = !_formOpen ? L("HowContinue") : _signingUp ? L("CreateSubtitle") : L("WelcomeBack");
        SubmitButton.Content = _signingUp ? L("CreateAccount") : L("LogIn");
        SwitchButton.Content = _signingUp ? L("HaveAccount") : L("NewAccount");
        UpdatePasswordHint();
    }

    private void ShowChoices()
    {
        _formOpen = false;
        ApplyTexts();
        StatusText.Text = string.Empty;
        FormPanel.Visibility = Visibility.Collapsed;
        ChoicePanel.Visibility = Visibility.Visible;
    }

    private void ShowForm(bool signingUp)
    {
        _signingUp = signingUp;
        _formOpen = true;
        NameSection.Visibility = signingUp ? Visibility.Visible : Visibility.Collapsed;
        ConfirmSection.Visibility = signingUp ? Visibility.Visible : Visibility.Collapsed;
        ClearPasswords();
        StatusText.Text = string.Empty;
        ChoicePanel.Visibility = Visibility.Collapsed;
        FormPanel.Visibility = Visibility.Visible;
        ApplyTexts();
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
            ? L("PasswordOk")
            : L("PasswordCount", MinimumNewPasswordLength, length);
    }

    private string? Validate()
    {
        if (_signingUp && NameBox.Text.Trim().Length < 2)
            return L("ErrName");

        var email = EmailBox.Text.Trim();
        if (!MailAddress.TryCreate(email, out var address) || address.Address != email)
            return L("ErrEmail");

        if (Password.Length == 0)
            return L("ErrNoPassword");

        if (_signingUp && Password.Length < MinimumNewPasswordLength)
            return L("ErrShort", MinimumNewPasswordLength);

        if (_signingUp && Password != ConfirmInput.Password)
            return L("ErrMismatch");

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
        LanguagePicker.IsEnabled = false;
        StatusText.Text = _signingUp ? L("Creating") : L("LoggingIn");
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            if (_signingUp &&
                !await _service.SignUpAsync(email, password, NameBox.Text.Trim(), timeout.Token))
            {
                ShowForm(false);
                StatusText.Text = L("CheckEmail");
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
            LanguagePicker.IsEnabled = true;
        }
    }

    private static string Describe(Exception ex)
    {
        if (ex is HttpRequestException)
            return L("ErrNetwork");
        if (ex is TaskCanceledException)
            return L("ErrTimeout");
        if (ex.Message.Contains("Invalid login credentials", StringComparison.OrdinalIgnoreCase))
            return L("ErrCredentials");
        if (ex.Message.Contains("Email not confirmed", StringComparison.OrdinalIgnoreCase))
            return L("ErrUnconfirmed");
        if (ex.Message.Contains("already registered", StringComparison.OrdinalIgnoreCase))
            return L("ErrExists");
        return ex.Message;
    }
}
