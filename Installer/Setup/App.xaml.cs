using System;
using System.IO;
using System.Windows;

namespace SunoSync.Setup;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var options = SetupArguments.Parse(e.Args);
        if (Path.GetFileName(SetupConstants.CurrentExecutablePath).Equals(
                SetupConstants.UninstallerExeName, StringComparison.OrdinalIgnoreCase))
            options.Uninstall = true;

        if (options.TrustCertificate)
        {
            try
            {
                WindowsIntegration.InstallMachinePublisherTrust();
                Shutdown(0);
            }
            catch (Exception ex)
            {
                SetupLog.Write("No se pudo confiar en el certificado del equipo: " + ex);
                Shutdown(1);
            }
            return;
        }
        if (options.UntrustCertificate)
        {
            try
            {
                WindowsIntegration.RemoveMachinePublisherTrustDirect();
                Shutdown(0);
            }
            catch (Exception ex)
            {
                SetupLog.Write("No se pudo quitar el certificado del equipo: " + ex);
                Shutdown(1);
            }
            return;
        }

        if (!WindowsIntegration.IsSupportedSystem())
        {
            const string message = "SunoSync requiere Windows 10 o superior de 64 bits.";
            SetupLog.Write(message);
            if (!options.Silent)
                MessageBox.Show(message, SetupConstants.AppName, MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        if (options.Silent && options.AfterUpdate && !options.Uninstall)
        {
            var updateWindow = new UpdateInstallWindow(options);
            MainWindow = updateWindow;
            updateWindow.Show();
            return;
        }

        if (options.Silent)
        {
            try
            {
                if (options.Uninstall) SetupOperations.Uninstall(options);
                else SetupOperations.Install(options);
                Shutdown(0);
            }
            catch (Exception ex)
            {
                SetupLog.Write(ex.ToString());
                Shutdown(1);
            }
            return;
        }

        var window = new SetupWindow(options);
        MainWindow = window;
        window.Show();
    }
}