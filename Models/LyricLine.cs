namespace ArideevSunoPresence;

/// <summary>Una línea de letra y el instante de reproducción en el que debe aparecer.</summary>
public sealed record LyricLine(double Time, string Text, IReadOnlyList<LyricWord>? Words = null);

public sealed record LyricWord(double StartSeconds, double EndSeconds, string Text);
