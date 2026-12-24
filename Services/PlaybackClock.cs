using System.Diagnostics;

namespace ArideevSunoPresence;

/// <summary>
/// Reloj de reproducción suavizado para la letra.
/// Interpola con un reloj monotónico entre las muestras del navegador y corrige
/// la pequeña deriva de forma gradual; solo salta ante un cambio grande (seek,
/// pausa/reanudación o cambio de pista).
/// </summary>
public sealed class PlaybackClock
{
    // Las muestras llegan muy a menudo (~70 ms): si la deriva supera 100 ms se
    // corrige al instante y, por debajo, se converge en unas pocas muestras.
    private const double SnapThresholdSeconds = 0.10;
    private const double CorrectionHorizonSeconds = 0.12;
    private const double MaxCorrectionRate = 0.30;
    private const double DeadbandSeconds = 0.005;
    private const double MaxCompensationSeconds = 0.28;
    private const double MaxTrustedAgeSeconds = 0.80;

    private bool _hasAnchor;
    private bool _playing;
    private double _anchorPosition;
    private long _anchorTimestamp;
    private double _rate = 1.0;
    private double _durationSeconds;
    private long _lastCapturedAtUnixMs;
    private double _smoothedDelaySeconds = 0.035;

    public void Reset()
    {
        _hasAnchor = false;
        _playing = false;
        _anchorPosition = 0;
        _anchorTimestamp = 0;
        _rate = 1.0;
        _durationSeconds = 0;
        _lastCapturedAtUnixMs = 0;
        _smoothedDelaySeconds = 0.035;
    }

    /// <summary>
    /// Actualiza el reloj con una posición capturada por la extensión.
    /// <paramref name="capturedAtUnixMs"/> permite compensar el retardo entre
    /// la captura en el navegador y la recepción en la app.
    /// </summary>
    public void Update(double positionSeconds, bool isPlaying, double durationSeconds, long capturedAtUnixMs)
    {
        if (!double.IsFinite(positionSeconds)) return;
        if (capturedAtUnixMs > 0 && _lastCapturedAtUnixMs > 0 && capturedAtUnixMs + 15 < _lastCapturedAtUnixMs)
            return;

        var now = Stopwatch.GetTimestamp();
        var duration = double.IsFinite(durationSeconds) && durationSeconds > 0 ? durationSeconds : 0;
        _durationSeconds = duration;
        if (capturedAtUnixMs > _lastCapturedAtUnixMs)
            _lastCapturedAtUnixMs = capturedAtUnixMs;

        var position = Clamp(positionSeconds, duration);
        if (!isPlaying)
        {
            _hasAnchor = true;
            _playing = false;
            _anchorPosition = position;
            _anchorTimestamp = now;
            _rate = 1.0;
            return;
        }

        // Compensa solo el retraso reciente del puente. Un desfase grande de reloj
        // no debe adelantar la letra varios cientos de milisegundos.
        var sample = position;
        if (capturedAtUnixMs > 0)
        {
            var ageMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - capturedAtUnixMs;
            if (ageMs >= 0 && ageMs <= MaxTrustedAgeSeconds * 1000)
            {
                var age = ageMs / 1000.0;
                _smoothedDelaySeconds = (_smoothedDelaySeconds * 0.65) + (age * 0.35);
            }
            sample += Math.Clamp(_smoothedDelaySeconds, 0, MaxCompensationSeconds);
        }
        sample = Clamp(sample, duration);

        if (!_hasAnchor)
        {
            AnchorAt(sample, now, 1.0, playing: true);
            return;
        }

        var predicted = CurrentAt(now);
        var error = sample - predicted;
        if (!_playing || Math.Abs(error) >= SnapThresholdSeconds)
        {
            AnchorAt(sample, now, 1.0, playing: true);
            return;
        }

        if (Math.Abs(error) <= DeadbandSeconds)
        {
            AnchorAt(predicted, now, 1.0, playing: true);
            return;
        }

        // Ajuste fino: acelera o frena ligeramente el reloj en lugar de saltar.
        var rate = 1.0 + Math.Clamp(error / CorrectionHorizonSeconds, -MaxCorrectionRate, MaxCorrectionRate);
        AnchorAt(predicted, now, rate, playing: true);
    }

    public double GetPositionSeconds()
    {
        if (!_hasAnchor) return 0;
        var position = _playing ? CurrentAt(Stopwatch.GetTimestamp()) : _anchorPosition;
        return Clamp(position, _durationSeconds);
    }

    private void AnchorAt(double position, long timestamp, double rate, bool playing)
    {
        _hasAnchor = true;
        _playing = playing;
        _anchorPosition = position;
        _anchorTimestamp = timestamp;
        _rate = rate;
    }

    private double CurrentAt(long timestamp)
    {
        var elapsed = (timestamp - _anchorTimestamp) / (double)Stopwatch.Frequency;
        return _anchorPosition + elapsed * _rate;
    }

    private static double Clamp(double position, double duration)
    {
        if (position < 0) position = 0;
        return duration > 0 ? Math.Min(position, duration) : position;
    }
}
