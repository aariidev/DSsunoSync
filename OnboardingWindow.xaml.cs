using System.Windows;
using System.Windows.Controls;

namespace ArideevSunoPresence;

public partial class OnboardingWindow : Window
{
    private readonly MainWindow _owner;
    private int _step;

    public bool OpenExtension { get; private set; }
    public bool OpenDiscord { get; private set; }
    public string? ChosenTheme { get; private set; }

    public OnboardingWindow(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
        foreach (var key in new[] { "ThemeAccentBrush", "ThemeAccentStrongBrush" })
        {
            if (owner.Resources[key] is { } resource)
                Resources[key] = resource;
        }
        Render();
        Loaded += (_, _) => Motion.PlayWindowEnter(this);
    }

    private void Render()
    {
        StepPanel.Children.Clear();
        BackButton.IsEnabled = _step > 0;
        NextButton.Content = _step == 4 ? "Empezar" : "Continuar";
        StepCount.Text = $"{_step + 1} de 5";
        switch (_step)
        {
            case 0:
                StepTitle.Text = "Tu música, en Discord";
                StepBody.Text = "SunoSync detecta lo que suena en Suno y lo muestra en tu perfil. Puedes cambiar todo esto más adelante.";
                StepPanel.Children.Add(Hint("Abre Suno en Brave, Chrome o Edge, inicia sesión y deja que suene una canción."));
                break;
            case 1:
                StepTitle.Text = "Conecta la extensión";
                StepBody.Text = "La extensión lee la canción del navegador y se la pasa a SunoSync. Si ya estaba instalada, recárgala una vez.";
                StepPanel.Children.Add(Hint("Después de cargarla o recargarla, vuelve a Suno y pulsa Ctrl+R."));
                StepPanel.Children.Add(ActionButton("Abrir la página de extensiones", () => OpenExtension = true));
                break;
            case 2:
                StepTitle.Text = "Letra en vivo";
                StepBody.Text = "Con la sesión de Suno iniciada, SunoSync puede seguir la letra palabra a palabra.";
                StepPanel.Children.Add(Hint("Si no has iniciado sesión, la letra puede aparecer con tiempos estimados."));
                break;
            case 3:
                StepTitle.Text = "Enlaza Discord";
                StepBody.Text = "Pega el Application ID en Configuración y deja Discord abierto.";
                StepPanel.Children.Add(ActionButton("Abrir Discord Developer Portal", () => OpenDiscord = true));
                break;
            default:
                StepTitle.Text = "Elige un tema";
                StepBody.Text = "El color de la portada se suma al tema que elijas.";
                var themes = new ComboBox { Padding = new Thickness(8, 6, 8, 6) };
                foreach (var key in new[] { "rose", "lavender", "ocean", "sunset", "forest", "midnight", "aurora", "cyber", "ember", "neon", "synthwave" })
                    themes.Items.Add(new ComboBoxItem { Content = ThemePicker.DisplayName(key), Tag = key });
                themes.SelectedIndex = 0;
                themes.SelectionChanged += (_, _) =>
                {
                    if (themes.SelectedItem is ComboBoxItem { Tag: string key }) ChosenTheme = key;
                };
                ChosenTheme = "rose";
                StepPanel.Children.Add(themes);
                break;
        }
    }

    private static TextBlock Hint(string text) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        Foreground = System.Windows.Media.Brushes.White,
        FontSize = 13
    };

    private Button ActionButton(string text, Action onClick)
    {
        var button = new Button
        {
            Content = text,
            Padding = new Thickness(12, 8, 12, 8),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        button.Click += (_, _) =>
        {
            onClick();
            DialogResult = true;
        };
        return button;
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (_step == 0) return;
        _step--;
        Render();
    }

    private void Next_Click(object sender, RoutedEventArgs e)
    {
        if (_step < 4)
        {
            _step++;
            Render();
            return;
        }
        DialogResult = true;
    }

    private void Skip_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
