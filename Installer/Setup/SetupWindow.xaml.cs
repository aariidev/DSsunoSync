using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

namespace SunoSync.Setup;

public partial class SetupWindow : Window
{
    private readonly SetupArguments _arguments;
    private readonly InstalledAppInfo _installed;
    private readonly bool _uninstallMode;
    private bool _isBusy;
    private bool _completed;
    private string _packageFamilyName;

    internal SetupWindow(SetupArguments arguments)
    {
        InitializeComponent();
        _arguments = arguments;
        _uninstallMode = arguments.Uninstall;
        _installed = WindowsIntegration.ReadInstalledInfo();
        VersionText.Text = "VERSIÓN " + SetupConstants.CurrentVersion;

        var architecture = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        PackageDetailsText.Text = "Editor: aarideev · " + architecture
            + (_installed.Packaged ? " · Instalada v" + _installed.VersionText : " · Nueva instalación");

        if (_uninstallMode)
        {
            TitleText.Text = "¿Quieres despedirte de SunoSync?";
            SubtitleText.Text = "Puedes quitar la aplicación y decidir si también quieres borrar tus preferencias.";
            InstallPanel.Visibility = Visibility.Collapsed;
            UninstallPanel.Visibility = Visibility.Visible;
            PrimaryActionButton.Content = "Desinstalar";
            StatusText.Text = "Se conservarán tus datos, a menos que marques la opción.";
        }
        else if (_installed.Packaged)
        {
            TitleText.Text = "SunoSync está a punto de renovarse.";
            SubtitleText.Text = "Tus preferencias y datos personales se conservarán durante la actualización del paquete MSIX.";
            DesktopShortcutCheck.IsChecked = File.Exists(SetupConstants.DesktopShortcutPath);
            StatusText.Text = "Se actualizará el paquete MSIX instalado.";
        }
        else if (_installed.ClassicRegistered)
        {
            TitleText.Text = "SunoSync está a punto de renovarse.";
            SubtitleText.Text = "Tu instalación actual se migrará al paquete firmado de Windows y conservará tus preferencias y datos personales.";
            DesktopShortcutCheck.IsChecked = File.Exists(SetupConstants.DesktopShortcutPath);
            StatusText.Text = "Se migrará la instalación actual al paquete MSIX.";
        }

        DialogTransitions.Attach(this, WindowTranslation, WindowScale, () => !_isBusy);
        Loaded += (_, _) => DialogTransitions.AnimateIn(this, WindowTranslation, WindowScale);
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        if (!_isBusy) DialogTransitions.Close(this);
    }

    private async void PrimaryActionButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy) return;
        if (_completed)
        {
            if (!_uninstallMode)
            {
                try { WindowsIntegration.LaunchPackagedApp(_packageFamilyName); }
                catch (Exception ex)
                {
                    StatusText.Text = ex.Message;
                    return;
                }
            }
            DialogTransitions.Close(this);
            return;
        }

        if (_uninstallMode)
        {
            if (MessageBox.Show("¿Seguro que quieres desinstalar SunoSync?", SetupConstants.AppName,
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            _arguments.RemoveUserData = RemoveDataCheck.IsChecked == true;
            await RunOperationAsync(progress => SetupOperations.Uninstall(_arguments, progress));
            return;
        }

        if (_installed.Version != null
            && WindowsIntegration.CompareVersions(_installed.Version, WindowsIntegration.SetupVersion) > 0)
        {
            StatusText.Text = "Ya hay una versión más reciente instalada (" + _installed.VersionText + ").";
            return;
        }
        if (_installed.Version != null
            && WindowsIntegration.CompareVersions(_installed.Version, WindowsIntegration.SetupVersion) == 0
            && MessageBox.Show("Ya tienes instalada esta versión. ¿Quieres reinstalarla?", SetupConstants.AppName,
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        _arguments.CreateDesktopShortcut = DesktopShortcutCheck.IsChecked == true;
        await RunOperationAsync(progress => SetupOperations.Install(_arguments, progress));
    }

    private async Task RunOperationAsync(Action<IProgress<SetupProgress>> operation)
    {
        _isBusy = true;
        PrimaryActionButton.IsEnabled = false;
        SecondaryActionButton.IsEnabled = false;
        InstallProgress.Value = 0;
        StatusText.Foreground = (System.Windows.Media.Brush)FindResource("TextSecondaryBrush");
        var progress = new Progress<SetupProgress>(state =>
        {
            InstallProgress.Value = state.Percent;
            StatusText.Text = state.Message;
        });

        try
        {
            await Task.Run(() => operation(progress));
            _completed = true;
            if (_uninstallMode)
            {
                TitleText.Text = "SunoSync se ha despedido.";
                SubtitleText.Text = "La aplicación se ha quitado. Tus datos personales se han tratado según tu elección.";
                StatusText.Text = "Desinstalación completada.";
                PrimaryActionButton.Content = "Cerrar";
                SecondaryActionButton.Visibility = Visibility.Collapsed;
            }
            else
            {
                var package = WindowsIntegration.ReadInstalledPackage();
                _packageFamilyName = package?.PackageFamilyName;
                TitleText.Text = "¡Todo listo!";
                SubtitleText.Text = "SunoSync está instalado como paquete firmado y preparado para acompañar tu música.";
                StatusText.Text = "Instalación completada. Ya puedes abrir la aplicación.";
                PrimaryActionButton.Content = "Iniciar SunoSync";
                SecondaryActionButton.Content = "Cerrar";
            }
            InstallProgress.Value = 100;
        }
        catch (Exception ex)
        {
            SetupLog.Write(ex.ToString());
            StatusText.Foreground = System.Windows.Media.Brushes.Salmon;
            StatusText.Text = ex.Message;
            MessageBox.Show(ex.Message, SetupConstants.AppName, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _isBusy = false;
            PrimaryActionButton.IsEnabled = true;
            SecondaryActionButton.IsEnabled = true;
        }
    }
}
