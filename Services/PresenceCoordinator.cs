namespace ArideevSunoPresence;

/// <summary>Retains the latest browser state and retries publishing it if Discord is restarted.</summary>
public sealed class PresenceCoordinator : IAsyncDisposable
{
    private readonly DiscordRpcClient _rpc = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private TrackInfo? _latest;
    private string _appId = "";
    private PresenceTemplates _templates = new();
    private PresencePublishOptions _options = new();
    private DateTimeOffset? _startedAt;
    private DateTimeOffset _lastSentAt = DateTimeOffset.MinValue;
    private DateTimeOffset _lastPositionAt = DateTimeOffset.MinValue;
    private string _lastFingerprint = "";

    public bool IsConnected => _rpc.IsConnected;
    public string? CurrentDiscordUserId => _rpc.CurrentUserId;
    public event Action<string>? StatusChanged;
    public event Action<string?>? DiscordUserChanged;

    public PresenceCoordinator()
    {
        _rpc.ConnectionChanged += message => StatusChanged?.Invoke(message);
        _rpc.CurrentUserIdChanged += userId => DiscordUserChanged?.Invoke(userId);
    }

    public async Task ProbeDiscordUserAsync(string appId, CancellationToken cancellationToken = default)
    {
        if (!IsValidId(appId.Trim())) return;
        try
        {
            await _rpc.ConnectAsync(appId.Trim(), cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Discord IPC may not be running yet; the main window retries this probe later.
        }
    }

    public async Task ConfigureAsync(
        string appId,
        bool enabled,
        PresenceTemplates? templates = null,
        CancellationToken cancellationToken = default,
        PresencePublishOptions? options = null)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var previousAppId = _appId;
            var requestedAppId = appId.Trim();
            if (IsValidId(previousAppId) &&
                !string.Equals(previousAppId, requestedAppId, StringComparison.Ordinal))
            {
                try
                {
                    await _rpc.ClearActivityAsync(previousAppId, cancellationToken).ConfigureAwait(false);
                }
                catch
                {
                }
            }

            _appId = requestedAppId;
            _templates = (templates ?? new PresenceTemplates()).Sanitized();
            _options = (options ?? _options).Sanitized();

            if (!enabled || !IsValidId(_appId))
            {
                var clearId = IsValidId(_appId) ? _appId : previousAppId;
                if (IsValidId(clearId))
                {
                    try
                    {
                        await _rpc.ClearActivityAsync(clearId, cancellationToken).ConfigureAwait(false);
                    }
                    catch
                    {
                    }
                }

                StatusChanged?.Invoke(enabled ? "Falta un Application ID válido" : "Rich Presence desactivado");
                return;
            }

            if (_latest is { HasTrack: true })
            {
                await PublishLockedAsync(force: true, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                StatusChanged?.Invoke("Application ID configurado; esperando una canción de Suno");
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task UpdateTrackAsync(
        TrackInfo incoming,
        string appId,
        bool enabled,
        PresenceTemplates? templates = null,
        CancellationToken cancellationToken = default,
        PresencePublishOptions? options = null)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _appId = appId.Trim();
            _templates = (templates ?? new PresenceTemplates()).Sanitized();
            if (options is not null) _options = options.Sanitized();
            var track = incoming.Sanitized();

            if (!track.HasTrack)
            {
                _latest = null;
                _lastFingerprint = "";
                _startedAt = null;
                _lastPositionAt = DateTimeOffset.MinValue;

                if (enabled && IsValidId(_appId) && _rpc.IsConnected)
                {
                    try
                    {
                        await _rpc.ClearActivityAsync(_appId, cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        StatusChanged?.Invoke(ex.Message);
                    }
                }

                return;
            }

            var now = DateTimeOffset.UtcNow;
            var changed = _latest is null ||
                !string.Equals(_latest.TrackId ?? _latest.Title, track.TrackId ?? track.Title, StringComparison.Ordinal) ||
                !string.Equals(_latest.Title, track.Title, StringComparison.Ordinal) ||
                !string.Equals(_latest.Artist, track.Artist, StringComparison.Ordinal) ||
                !string.Equals(_latest.Album, track.Album, StringComparison.Ordinal) ||
                !string.Equals(_latest.CoverUrl, track.CoverUrl, StringComparison.Ordinal) ||
                !string.Equals(_latest.PageUrl, track.PageUrl, StringComparison.Ordinal);

            var seeked = false;
            if (_latest is { IsPlaying: true } previous &&
                track.IsPlaying &&
                _lastPositionAt != DateTimeOffset.MinValue)
            {
                var expected = previous.PositionSeconds +
                    Math.Max(0, (now - _lastPositionAt).TotalSeconds);
                seeked = Math.Abs(track.PositionSeconds - expected) > 3.0;
            }

            if (changed || seeked)
            {
                _startedAt = null;
            }

            _latest = track;
            if (track.IsPlaying)
            {
                _startedAt = now - TimeSpan.FromSeconds(Math.Max(0, track.PositionSeconds));
            }
            else
            {
                _startedAt = null;
            }

            _lastPositionAt = now;

            // Remember the latest state while disabled or while the ID is not configured.
            if (!enabled || !IsValidId(_appId))
            {
                return;
            }

            await PublishLockedAsync(
                force: changed || seeked || _lastFingerprint != track.Fingerprint,
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task TestDiscordAsync(
        string appId,
        bool enabled,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _appId = appId.Trim();

            if (!IsValidId(_appId))
            {
                throw new ArgumentException(
                    "Ese Application ID no parece válido… debe tener entre 17 y 20 dígitos ✨");
            }

            if (!enabled)
            {
                throw new InvalidOperationException(
                    "Primero activa Rich Presence para probar la conexión.");
            }

            StatusChanged?.Invoke("Conectando con Discord…");

            var testTrack = new TrackInfo
            {
                HasTrack = true,
                Title = "Prueba de SunoSync",
                Artist = "Modo de prueba",
                PageUrl = "https://suno.com",
                IsPlaying = true,
                PositionSeconds = 42,
                DurationSeconds = 210,
                Source = "test"
            };

            await _rpc.SetActivityAsync(
                _appId,
                testTrack,
                DateTimeOffset.UtcNow,
                cancellationToken).ConfigureAwait(false);
            StatusChanged?.Invoke("Prueba enviada. Comprueba tu estado en Discord.");

            await Task.Delay(TimeSpan.FromSeconds(6), cancellationToken).ConfigureAwait(false);

            if (_latest is { HasTrack: true })
            {
                await PublishLockedAsync(force: true, cancellationToken).ConfigureAwait(false);
                StatusChanged?.Invoke("Prueba terminada. Canción de Suno restaurada.");
            }
            else
            {
                await _rpc.ClearActivityAsync(_appId, cancellationToken).ConfigureAwait(false);
                StatusChanged?.Invoke("Prueba completada. Discord funciona correctamente.");
            }
        }
        catch (OperationCanceledException)
        {
            StatusChanged?.Invoke("Prueba cancelada.");
            throw;
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke($"No pude hablar con Discord 😔  {ex.Message}");
            throw;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task ClearPresenceNowAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!IsValidId(_appId))
            {
                StatusChanged?.Invoke("Falta un Application ID válido");
                return;
            }

            await _rpc.ClearActivityAsync(_appId, cancellationToken).ConfigureAwait(false);
            _lastFingerprint = "";
            _lastSentAt = DateTimeOffset.MinValue;
            StatusChanged?.Invoke("Presencia limpiada");
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke(ex.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RetryAsync(
        bool enabled,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!enabled ||
                _latest is not { HasTrack: true } ||
                !IsValidId(_appId))
            {
                return;
            }

            if (!IsConnected ||
                DateTimeOffset.UtcNow - _lastSentAt > TimeSpan.FromSeconds(25))
            {
                await PublishLockedAsync(force: true, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke(ex.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task PublishLockedAsync(
        bool force,
        CancellationToken cancellationToken)
    {
        if (_latest is null || !IsValidId(_appId))
        {
            return;
        }

        if (!force &&
            DateTimeOffset.UtcNow - _lastSentAt < TimeSpan.FromSeconds(20))
        {
            return;
        }

        try
        {
            await _rpc.SetActivityAsync(
                _appId,
                _latest,
                _startedAt,
                cancellationToken,
                _templates,
                _options).ConfigureAwait(false);
            _lastSentAt = DateTimeOffset.UtcNow;
            _lastFingerprint = _latest.Fingerprint;
            StatusChanged?.Invoke("Rich Presence actualizado");
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke(ex.Message);
        }
    }

    private static bool IsValidId(string value) =>
        value.Length is >= 17 and <= 20 && value.All(char.IsDigit);

    public async ValueTask DisposeAsync()
    {
        await _rpc.DisposeAsync().ConfigureAwait(false);
        _gate.Dispose();
    }
}
