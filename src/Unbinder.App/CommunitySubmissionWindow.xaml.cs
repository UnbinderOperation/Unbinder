using System;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using Unbinder.Services;

namespace Unbinder;

public partial class CommunitySubmissionWindow : Window
{
    private readonly CommunityCatalogService _service = new();
    private SupabaseAuthResult? _session;
    private string? _assetFilePath;
    private string? _previewFilePath;

    public CommunitySubmissionWindow(SupabaseAuthResult session, string creatorName)
    {
        InitializeComponent();
        _session = session;
        CreatorNameBox.Text = creatorName;
        CreatorNameBox.IsReadOnly = true;
        AccountPanel.Visibility = Visibility.Collapsed;
        SubmitButton.IsEnabled = true;
        SubmissionStatusText.Text = $"Submitting as {creatorName}.";
    }

    private async void SignInButton_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateCredentials()) return;
        SetAuthBusy(true, "Signing in to Supabase...");
        try
        {
            _session = await _service.SignInAsync(EmailBox.Text.Trim(), PasswordBox.Password);
            AuthStatusText.Text = $"Signed in. Supabase user: {_session.UserId:D}";
            SubmissionStatusText.Text = "Authenticated. Complete the asset details and submit.";
            SubmitButton.IsEnabled = true;
        }
        catch (Exception ex)
        {
            _session = null;
            SubmitButton.IsEnabled = false;
            AuthStatusText.Text = ex.Message;
            SubmissionStatusText.Text = "Sign-in failed.";
        }
        finally { SetAuthBusy(false, AuthStatusText.Text); }
    }

    private async void CreateAccountButton_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateCredentials()) return;
        if (string.IsNullOrWhiteSpace(CreatorNameBox.Text))
        {
            AuthStatusText.Text = "Enter a creator display name before creating an account.";
            return;
        }

        SetAuthBusy(true, "Creating your Supabase account...");
        try
        {
            var signedIn = await _service.SignUpAsync(EmailBox.Text.Trim(), PasswordBox.Password, CreatorNameBox.Text.Trim());
            if (!signedIn)
            {
                _session = null;
                SubmitButton.IsEnabled = false;
                AuthStatusText.Text = "Account created. Check your email to confirm the account, then return here and sign in.";
                SubmissionStatusText.Text = "Email confirmation is required before submitting.";
                return;
            }

            _session = await _service.SignInAsync(EmailBox.Text.Trim(), PasswordBox.Password);
            AuthStatusText.Text = "Account created and signed in successfully.";
            SubmissionStatusText.Text = "Authenticated. Complete the asset details and submit.";
            SubmitButton.IsEnabled = true;
        }
        catch (Exception ex)
        {
            _session = null;
            SubmitButton.IsEnabled = false;
            AuthStatusText.Text = ex.Message;
            SubmissionStatusText.Text = "Account creation failed.";
        }
        finally { SetAuthBusy(false, AuthStatusText.Text); }
    }

    private void ChooseAssetButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose the asset file to submit",
            CheckFileExists = true,
            Multiselect = false,
            Filter = "All files (*.*)|*.*"
        };
        if (dialog.ShowDialog(this) != true) return;
        _assetFilePath = dialog.FileName;
        AssetFileBox.Text = $"{Path.GetFileName(_assetFilePath)} ({new FileInfo(_assetFilePath).Length / 1024d / 1024d:N1} MB)";
    }

    private void ChoosePreviewButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose a preview image",
            CheckFileExists = true,
            Multiselect = false,
            Filter = "Image files (*.png;*.jpg;*.jpeg;*.webp;*.gif)|*.png;*.jpg;*.jpeg;*.webp;*.gif"
        };
        if (dialog.ShowDialog(this) != true) return;
        _previewFilePath = dialog.FileName;
        PreviewFileBox.Text = Path.GetFileName(_previewFilePath);
    }

    private async void SubmitButton_Click(object sender, RoutedEventArgs e)
    {
        if (_session is null)
        {
            SubmissionStatusText.Text = "Sign in before submitting.";
            SubmitButton.IsEnabled = false;
            return;
        }
        if (string.IsNullOrWhiteSpace(CreatorNameBox.Text) ||
            string.IsNullOrWhiteSpace(TitleBox.Text) ||
            string.IsNullOrWhiteSpace(_assetFilePath))
        {
            SubmissionStatusText.Text = "Creator name, asset title, and asset file are required.";
            return;
        }

        SetSubmitBusy(true, "Uploading files and creating your pending submission...");
        try
        {
            var assetType = (AssetTypeCombo.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString() ?? "Other";
            await _service.SubmitAssetAsync(_session, CreatorNameBox.Text, TitleBox.Text,
                DescriptionBox.Text, GameNameBox.Text, assetType, _assetFilePath, _previewFilePath,
                AllowDownloadCheckBox.IsChecked == true);
            MessageBox.Show(this,
                "Your asset was uploaded and submitted successfully. It will appear in the Community Catalog after moderation approval.",
                "Submission received", MessageBoxButton.OK, MessageBoxImage.Information);
            DialogResult = true;
            Close();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or IOException)
        {
            SubmissionStatusText.Text = "Submission failed. Your asset was not added to the catalog.";
            MessageBox.Show(this, $"Supabase could not complete the submission.\n\n{ex.Message}",
                "Community submission failed", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            if (IsVisible) SetSubmitBusy(false, SubmissionStatusText.Text);
        }
    }

    private bool ValidateCredentials()
    {
        if (string.IsNullOrWhiteSpace(EmailBox.Text) || string.IsNullOrWhiteSpace(PasswordBox.Password))
        {
            AuthStatusText.Text = "Enter your email address and password.";
            return false;
        }
        return true;
    }

    private void SetAuthBusy(bool busy, string message)
    {
        CreateAccountButton.IsEnabled = !busy;
        SignInButton.IsEnabled = !busy;
        AuthStatusText.Text = message;
    }

    private void SetSubmitBusy(bool busy, string message)
    {
        SubmitButton.IsEnabled = !busy;
        CreateAccountButton.IsEnabled = !busy;
        SignInButton.IsEnabled = !busy;
        SubmissionStatusText.Text = message;
    }
}
