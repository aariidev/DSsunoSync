using System.Windows;

namespace ArideevSunoPresence.Projects;

public partial class ProjectEditorWindow : Window
{
    private readonly PrivateProject _original;

    public PrivateProject? Result { get; private set; }

    public ProjectEditorWindow(PrivateProject? project = null)
    {
        InitializeComponent();
        _original = project is null
            ? new PrivateProject()
            : new PrivateProject
            {
                Id = project.Id,
                Name = project.Name,
                Description = project.Description,
                Notes = project.Notes,
                Link = project.Link,
                Status = project.Status,
                IsPinned = project.IsPinned,
                CreatedAt = project.CreatedAt,
                UpdatedAt = project.UpdatedAt
            };

        if (project is not null)
        {
            EditorTitle.Text = "Editar proyecto";
            Title = "Editar proyecto · SunoSync";
        }

        NameBox.Text = _original.Name;
        StatusBox.SelectedIndex = _original.Status switch
        {
            PrivateProject.InProgressStatus => 1,
            PrivateProject.ReadyStatus => 2,
            _ => 0
        };
        DescriptionBox.Text = _original.Description;
        LinkBox.Text = _original.Link;
        NotesBox.Text = _original.Notes;
        Loaded += (_, _) => NameBox.Focus();
    }

    private void SaveProject_Click(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        var link = LinkBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            ShowValidationError("Escribe un nombre para el proyecto.");
            NameBox.Focus();
            return;
        }

        if (!string.IsNullOrWhiteSpace(link)
            && (!Uri.TryCreate(link, UriKind.Absolute, out var uri)
                || uri is null
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
                || !string.IsNullOrEmpty(uri.UserInfo)))
        {
            ShowValidationError("El enlace debe ser una dirección web HTTP o HTTPS válida.");
            LinkBox.Focus();
            return;
        }

        Result = new PrivateProject
        {
            Id = _original.Id,
            Name = name,
            Description = DescriptionBox.Text.Trim(),
            Notes = NotesBox.Text.Trim(),
            Link = link,
            Status = StatusBox.SelectedIndex switch
            {
                1 => PrivateProject.InProgressStatus,
                2 => PrivateProject.ReadyStatus,
                _ => PrivateProject.IdeaStatus
            },
            IsPinned = _original.IsPinned,
            CreatedAt = _original.CreatedAt,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        DialogResult = true;
    }

    private void ShowValidationError(string message)
    {
        ValidationMessage.Text = message;
        ValidationMessage.Visibility = Visibility.Visible;
    }
}