using System.Diagnostics.CodeAnalysis;

namespace Gizmo86.Core.Gameplay;

public enum AnimatedGhostPlaybackState
{
    Stopped,
    WaitingForLevel,
    Playing,
    Paused,
    UnsupportedBuild,
    UnsupportedRig,
    VisitFinished
}

/// <summary>
/// Runtime-side selector for a saved rendered-pose run. It only follows level arrivals
/// observed from normal gameplay; it never requests or writes a level transition.
/// </summary>
public sealed class AnimatedGhostRuntimePlayback
{
    private readonly AnimatedGhostRun _run;
    private readonly AnimatedGhostPlayback _sampler;
    private int _lastVisitIndex = -1;
    private int _currentVisitIndex = -1;
    private uint _currentLevelCrc;
    private ulong _arrivalSequence;
    private long _anchorClockTicks;
    private long _rawElapsedAtAnchor;
    private long _signedOffsetTicks;
    private bool _playRequested;
    private bool _paused;

    public AnimatedGhostRuntimePlayback(AnimatedGhostRun run)
    {
        AnimatedGhostCodec.Validate(run);
        _run = run;
        _sampler = new AnimatedGhostPlayback(run);
    }

    public AnimatedGhostPlaybackState State { get; private set; } = AnimatedGhostPlaybackState.Stopped;
    public int CurrentVisitIndex => _currentVisitIndex;
    public long SignedOffsetTicks => _signedOffsetTicks;

    /// <summary>Arms playback for the next observed natural arrival.</summary>
    public void Play()
    {
        _playRequested = true;
        if (_currentVisitIndex >= 0)
        {
            State = _paused ? AnimatedGhostPlaybackState.Paused : AnimatedGhostPlaybackState.Playing;
            return;
        }
        _paused = false;
        State = AnimatedGhostPlaybackState.WaitingForLevel;
    }

    public void Stop()
    {
        _playRequested = false;
        _paused = false;
        _currentVisitIndex = -1;
        _lastVisitIndex = -1;
        _currentLevelCrc = 0;
        // Keep the latest observed token so a delayed pre-stop arrival cannot restart playback.
        _anchorClockTicks = 0;
        _rawElapsedAtAnchor = 0;
        State = AnimatedGhostPlaybackState.Stopped;
    }

    /// <summary>
    /// Matches exactly one newly observed arrival token. A duplicate token cannot consume a
    /// later repeated visit to the same level.
    /// </summary>
    public bool OnNaturalLevelArrival(uint levelCrc, ulong arrivalSequence, long clockTicks)
    {
        if (levelCrc == 0 || arrivalSequence == 0 || clockTicks < 0)
            throw new ArgumentOutOfRangeException(nameof(levelCrc), "A natural level arrival needs a nonzero level, sequence, and monotonic clock.");
        if (arrivalSequence <= _arrivalSequence) return false;
        _arrivalSequence = arrivalSequence;
        if (!_playRequested)
        {
            State = AnimatedGhostPlaybackState.Stopped;
            return false;
        }

        int next = _sampler.FindNextVisit(levelCrc, _lastVisitIndex);
        if (next < 0)
        {
            _currentVisitIndex = -1;
            _currentLevelCrc = levelCrc;
            State = AnimatedGhostPlaybackState.WaitingForLevel;
            return false;
        }

        _lastVisitIndex = next;
        _currentVisitIndex = next;
        _currentLevelCrc = levelCrc;
        _anchorClockTicks = clockTicks;
        _rawElapsedAtAnchor = 0;
        State = _paused ? AnimatedGhostPlaybackState.Paused : AnimatedGhostPlaybackState.Playing;
        return true;
    }

    public void Pause(long clockTicks)
    {
        RequireVisit();
        if (_paused) return;
        _rawElapsedAtAnchor = GetRawElapsed(clockTicks);
        _anchorClockTicks = clockTicks;
        _paused = true;
        State = AnimatedGhostPlaybackState.Paused;
    }

    public void Resume(long clockTicks)
    {
        RequireVisit();
        if (!_paused) return;
        if (clockTicks < _anchorClockTicks)
            throw new ArgumentOutOfRangeException(nameof(clockTicks), "Playback clock cannot move backwards.");
        _anchorClockTicks = clockTicks;
        _paused = false;
        State = AnimatedGhostPlaybackState.Playing;
    }

    /// <summary>A signed alignment offset, in the recording's 100 ns ticks.</summary>
    public void SetSignedOffset(long offsetTicks)
    {
        if (offsetTicks < -AnimatedGhostCodec.MaximumRunTicks || offsetTicks > AnimatedGhostCodec.MaximumRunTicks)
            throw new ArgumentOutOfRangeException(nameof(offsetTicks));
        _signedOffsetTicks = offsetTicks;
    }

    /// <summary>Moves the playback cursor within the currently matched visit.</summary>
    public void Seek(long elapsedTicks, long clockTicks)
    {
        RequireVisit();
        AnimatedGhostVisit visit = _run.Visits[_currentVisitIndex];
        if (elapsedTicks < 0 || elapsedTicks > visit.DurationTicks || clockTicks < _anchorClockTicks)
            throw new ArgumentOutOfRangeException(nameof(elapsedTicks));
        _rawElapsedAtAnchor = elapsedTicks - _signedOffsetTicks;
        _anchorClockTicks = clockTicks;
        if (!_paused) State = AnimatedGhostPlaybackState.Playing;
    }

    /// <summary>
    /// Returns the recorded resource tuple that a renderer must resolve and retain before
    /// requesting a pose. This does not acquire game resources or touch the render device.
    /// </summary>
    public bool TryGetRequiredRig(uint observedLevelCrc, ulong arrivalSequence, long clockTicks,
        string? runtimeBuild, out AnimatedGhostRig requiredRig)
    {
        requiredRig = default;
        if (!_playRequested || _currentVisitIndex < 0 || observedLevelCrc != _currentLevelCrc ||
            arrivalSequence != _arrivalSequence || clockTicks < _anchorClockTicks)
            return false;
        if (!AnimatedGhostCodec.BuildMatches(_run.BuildFingerprint, runtimeBuild))
        {
            State = AnimatedGhostPlaybackState.UnsupportedBuild;
            return false;
        }
        long elapsed;
        try { elapsed = checked(GetRawElapsed(clockTicks) + _signedOffsetTicks); }
        catch (OverflowException) { return false; }
        if (elapsed < 0 || elapsed > _run.Visits[_currentVisitIndex].DurationTicks)
            return false;
        return _sampler.TryGetRequiredRig(_currentVisitIndex, observedLevelCrc, elapsed, runtimeBuild, out requiredRig);
    }

    /// <summary>
    /// Supplies a pose only for the exact naturally active visit, build, model, and rig.
    /// The caller may draw it with a render-only path; this class never touches game state.
    /// </summary>
    public bool TryGetPose(uint observedLevelCrc, ulong arrivalSequence, long clockTicks,
        string? runtimeBuild, AnimatedGhostRig resolvedRig,
        [NotNullWhen(true)] out AnimatedGhostFrame? pose)
    {
        pose = null;
        if (!_playRequested || _currentVisitIndex < 0 || observedLevelCrc != _currentLevelCrc ||
            arrivalSequence != _arrivalSequence || clockTicks < _anchorClockTicks)
            return false;

        if (!AnimatedGhostCodec.BuildMatches(_run.BuildFingerprint, runtimeBuild))
        {
            State = AnimatedGhostPlaybackState.UnsupportedBuild;
            return false;
        }

        long elapsed;
        try { elapsed = checked(GetRawElapsed(clockTicks) + _signedOffsetTicks); }
        catch (OverflowException) { return false; }
        AnimatedGhostVisit visit = _run.Visits[_currentVisitIndex];
        if (elapsed > visit.DurationTicks)
        {
            State = AnimatedGhostPlaybackState.VisitFinished;
            return false;
        }
        if (elapsed < 0) return false;

        if (!_sampler.TrySample(_currentVisitIndex, observedLevelCrc, elapsed, runtimeBuild, resolvedRig, out pose))
        {
            if (_sampler.TryGetRequiredRig(_currentVisitIndex, observedLevelCrc, elapsed, runtimeBuild, out _))
                State = AnimatedGhostPlaybackState.UnsupportedRig;
            return false;
        }
        State = _paused ? AnimatedGhostPlaybackState.Paused : AnimatedGhostPlaybackState.Playing;
        return true;
    }

    private long GetRawElapsed(long clockTicks)
    {
        if (clockTicks < _anchorClockTicks)
            throw new ArgumentOutOfRangeException(nameof(clockTicks), "Playback clock cannot move backwards.");
        return checked(_rawElapsedAtAnchor + (_paused ? 0 : clockTicks - _anchorClockTicks));
    }

    private void RequireVisit()
    {
        if (_currentVisitIndex < 0)
            throw new InvalidOperationException("Playback must match a natural level arrival before pause or seek is available.");
    }
}
