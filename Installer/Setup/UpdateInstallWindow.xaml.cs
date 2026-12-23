using System;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace SunoSync.Setup;

public partial class UpdateInstallWindow : Window
{
    private readonly SetupArguments _arguments;
    private readonly StringBuilder _console = new StringBuilder();
    private bool _finished;

    internal UpdateInstallWindow(SetupArguments arguments)
    {
        InitializeComponent();
        _arguments = arguments;
        VersionText.Text = "Versión " + SetupConstants.CurrentVersion + " · paquete MSIX firmado";
        SetupLog.LineWritten += OnLogLine;
        Loaded += async (_, _) => await RunUpdateAsync();
        Closed += (_, _) => SetupLog.LineWritten -= OnLogLine;
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_finished) e.Cancel = true;
        base.OnClosing(e);
    }

    private void OnLogLine(string line)
    {
        Dispatcher.BeginInvoke(new Action(() => AppendConsole(line)));
    }

    private void AppendConsole(string line)
    {
        if (_console.Length > 0) _console.AppendLine();
        _console.Append(line);
        ConsoleText.Text = _console.ToString();
        ConsoleScroll.ScrollToEnd();
    }

    private async Task RunUpdateAsync()
    {
        AppendConsole("[" + DateTime.Now.ToString("HH:mm:ss") + "] Enlace de actualización iniciado.");
        var progress = new Progress<SetupProgress>(state =>
        {
            InstallProgress.Value = state.Percent;
            PercentText.Text = state.Percent + "%";
            StatusText.Text = state.Message;
        });

        try
        {
            await Task.Run(() => SetupOperations.Install(_arguments, progress));
            InstallProgress.Value = 100;
            PercentText.Text = "100%";
            StatusText.Text = "Actualización instalada. Abriendo SunoSync…";
            FooterText.Text = "Listo. SunoSync se abrirá en primer plano.";
            AppendConsole("[" + DateTime.Now.ToString("HH:mm:ss") + "] Instalación completada.");
            await Task.Delay(900);
            _finished = true;
            Close();
            Application.Current.Shutdown(0);
        }
        catch (Exception ex)
        {
            SetupLog.Write(ex.ToString());
            StatusText.Foreground = Brushes.Salmon;
            StatusText.Text = ex.Message;
            FooterText.Text = "La actualización no se pudo completar.";
            PercentText.Foreground = Brushes.Salmon;
            _finished = true;
            MessageBox.Show(ex.Message, SetupConstants.AppName, MessageBoxButton.OK, MessageBoxImage.Error);
            Application.Current.Shutdown(1);
        }
    }
}
