namespace ArideevSunoPresence;

public sealed record PresencePublishOptions
{
    public bool PrivateMode { get; init; }
    public bool SecondButton { get; init; } = true;

    public PresencePublishOptions Sanitized() => this;
}
