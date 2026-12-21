using System.Text.Json.Serialization;

namespace ArideevSunoPresence;

public sealed class PrivateProject
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Notes { get; set; } = "";
    public string Link { get; set; } = "";
    public string Status
    {
        get => _status;
        set => _status = NormalizeStatus(value);
    }
    public bool IsPinned { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    private string _status = IdeaStatus;

    public const string IdeaStatus = "Idea";
    public const string InProgressStatus = "En curso";
    public const string ReadyStatus = "Listo";

    public static string NormalizeStatus(string? value) => value switch
    {
        InProgressStatus or ReadyStatus => value,
        _ => IdeaStatus
    };

    [JsonIgnore]
    public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);

    [JsonIgnore]
    public bool HasLink => !string.IsNullOrWhiteSpace(Link);

    [JsonIgnore]
    public string NotesPreview
    {
        get
        {
            var notes = Notes ?? "";
            return notes.Length <= 180 ? notes : notes[..177] + "…";
        }
    }

    [JsonIgnore]
    public string UpdatedLabel => UpdatedAt.ToLocalTime().ToString("dd MMM yyyy");

    [JsonIgnore]
    public string PinActionLabel => IsPinned ? "Desfijar" : "Fijar";
}