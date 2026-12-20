using System.Text.Json.Serialization;

namespace ArideevSunoPresence;

public sealed class PrivateProject
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Notes { get; set; } = "";
    public string Link { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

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
}