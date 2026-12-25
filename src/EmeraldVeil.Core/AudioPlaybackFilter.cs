namespace EmeraldVeil.Core;

/// <summary>
/// Distinguishes sustained media playback from brief notification chimes.
/// A burst of non-system audio must span at least RequiredSustainedDuration
/// without gaps longer than MaxGapDuration before it counts as active playback.
/// </summary>
public sealed class AudioPlaybackFilter
{
    private readonly ulong _requiredSustainedMs;
    private readonly ulong _maxGapMs;
    private bool _hasBurst;
    private ulong _burstStartTick64;
    private ulong _lastAudibleTick64;

    public AudioPlaybackFilter(TimeSpan? requiredSustained = null, TimeSpan? maxGap = null)
    {
        var sustained = requiredSustained ?? TimeSpan.FromMilliseconds(2_500);
        var gap = maxGap ?? TimeSpan.FromMilliseconds(1_500);
        if (sustained < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(requiredSustained));
        if (gap <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(maxGap));
        _requiredSustainedMs = (ulong)sustained.TotalMilliseconds;
        _maxGapMs = (ulong)gap.TotalMilliseconds;
    }

    public bool Observe(ulong nowTick64, bool nonSystemAudible)
    {
        if (_hasBurst && (nowTick64 < _lastAudibleTick64 || nowTick64 - _lastAudibleTick64 > _maxGapMs))
            _hasBurst = false;

        if (nonSystemAudible)
        {
            if (!_hasBurst)
            {
                _hasBurst = true;
                _burstStartTick64 = nowTick64;
            }
            _lastAudibleTick64 = nowTick64;
        }

        return _hasBurst && _lastAudibleTick64 >= _burstStartTick64 &&
            _lastAudibleTick64 - _burstStartTick64 >= _requiredSustainedMs;
    }
}
