using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

namespace CamelRoots.Installer;

/// <summary>
/// The single installer window. Four states (welcome, progress, done, error)
/// live in one borderless black-and-white layout; code-behind switches
/// between them — the flow is too small to justify MVVM.
/// </summary>
public partial class MainWindow : Window
{
    private bool _uninstalling;

    /// <summary>Creates the window and applies the launch mode.</summary>
    public MainWindow()
    {
        InitializeComponent();

        VersionText.Text = "v" + InstallerEngine.SetupVersion();
        InstallPathText.Text = "Installs for this user only (no admin rights): " + InstallerEngine.BundleDir;

        // Detect which supported Revit releases are installed so the user knows
        // the matching add-in will load (the bundle ships all years; Revit picks).
        var detected = InstallerEngine.DetectRevitYears();
        DetectedText.Text = detected.Length > 0
            ? "Detected Revit " + string.Join(", ", detected) + " — the matching version loads automatically."
            : "No supported Revit (2020–2027) detected. You can still install; the ribbon appears once one is present.";
        DetectedText.Visibility = Visibility.Visible;

        var installed = InstallerEngine.InstalledVersion();
        if (installed != null)
        {
            RemoveButton.Visibility = Visibility.Visible;
            var display = Version.TryParse(installed, out var v)
                ? v.Major + "." + v.Minor + "." + Math.Max(v.Build, 0)
                : installed;
            InstallButton.Content = "Update install (v" + display + " found)";
        }

        if (InstallerEngine.IsRevitRunning())
        {
            RunningWarning.Visibility = Visibility.Visible;
        }

        if (App.UninstallMode)
        {
            // Launched from Add/Remove Programs: confirm, then remove.
            Loaded += (_, _) => Remove_Click(this, new RoutedEventArgs());
        }
    }

    // ------------------------------------------------------------- actions

    private void Install_Click(object sender, RoutedEventArgs e)
    {
        _uninstalling = false;
        ShowPanel(ProgressPanel);
        ProgressTitle.Text = "Installing…";

        Task.Run(() =>
        {
            try
            {
                InstallerEngine.Install((percent, status) => Dispatcher.Invoke(() =>
                {
                    Progress.Value = percent;
                    ProgressStatus.Text = status;
                }));
                Dispatcher.Invoke(ShowInstallDone);
            }
            catch (Exception ex)
            {
                Dispatcher.Invoke(() => ShowError(ex.Message));
            }
        });
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        var confirm = MessageBox.Show(
            this,
            "Remove the BIMCamel CamelRoots from this machine?\n\nYour Revit projects, saved filters and settings are not touched.",
            "BIMCamel CamelRoots Setup",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm == MessageBoxResult.Yes)
        {
            _uninstalling = true;
            RunUninstall();
        }
    }

    private void RunUninstall()
    {
        ShowPanel(ProgressPanel);
        ProgressTitle.Text = "Removing…";
        Progress.IsIndeterminate = true;

        Task.Run(() =>
        {
            try
            {
                InstallerEngine.Uninstall();
                Dispatcher.Invoke(() =>
                {
                    Progress.IsIndeterminate = false;
                    DoneTitle.Text = "Removed.";
                    DoneBody.Text = "The BIMCamel CamelRoots has been uninstalled. Your Revit projects, saved filters and settings were left untouched.";
                    ShowPanel(DonePanel);
                });
            }
            catch (Exception ex)
            {
                Dispatcher.Invoke(() =>
                {
                    Progress.IsIndeterminate = false;
                    ShowError(ex.Message);
                });
            }
        });
    }

    private void ShowInstallDone()
    {
        DoneTitle.Text = "Installed.";
        var detected = InstallerEngine.DetectRevitYears();
        var which = detected.Length > 0
            ? "Revit " + string.Join("/", detected)
            : "Revit 2020–2027";
        var verb = InstallerEngine.IsRevitRunning() ? "Restart" : "Start";
        DoneBody.Text = verb + " " + which +
            " — the BIMCamel ribbon tab appears with the CamelRoots tools.";
        ShowPanel(DonePanel);
    }

    private void ShowError(string message)
    {
        ErrorBody.Text = message;
        ShowPanel(ErrorPanel);
    }

    private void ShowPanel(UIElement active)
    {
        WelcomePanel.Visibility = Visibility.Collapsed;
        ProgressPanel.Visibility = Visibility.Collapsed;
        DonePanel.Visibility = Visibility.Collapsed;
        ErrorPanel.Visibility = Visibility.Collapsed;
        active.Visibility = Visibility.Visible;
    }

    // -------------------------------------------------------------- chrome

    private void Retry_Click(object sender, RoutedEventArgs e)
    {
        if (_uninstalling)
        {
            RunUninstall();
        }
        else
        {
            Install_Click(sender, e);
        }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Website_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("https://www.bimcamel.com/plugins")
        {
            UseShellExecute = true,
        });
}
