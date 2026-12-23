using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Physics;

namespace StrafeTrainer.Core.Telemetry;

/// <summary>
/// Recognizes dash-jump takeoffs from the readings around a flight's start and tracks which takeoff's
/// temporary boost may still apply. Uses only current and past readings.
/// </summary>
/// <remarks>
/// <para>
/// Ground detection is unreliable during a dash (the 635 u/s run rarely stays level long enough), so the
/// detector keys off impulse clusters rather than a grounded state. Each impulse reading remembers the
/// reading before it. When flight is confirmed, the gravity arc is extrapolated back to each impulse of the
/// latest cluster, oldest first. The first impulse the arc reaches within its reading interval marks the
/// takeoff, and energy conservation from the reading before it gives the vertical launch speed:
/// v0² = vz² + 2g(z − z_before).
/// </para>
/// <para>
/// Violet trials put dash-jumps at v0 401-424 u/s and 688-701 u/s horizontal, ordinary and double jumps at
/// 264-303 u/s and vents mostly above 500 u/s. A launch is a dash-jump only when its whole v0 allowance
/// and its horizontal speed fall in the dash bands, ordinary only when either is clearly outside them,
/// and uncertain in between. The gap matters: a double jump one or two ticks after a dash-jump replaces
/// the arc before flight is confirmed, and the energy from the dash takeoff then gives 305-335 u/s.
/// </para>
/// <para>
/// A flight whose start was not seen (after a capture gap or mid-air start) keeps the previous flight
/// when that flight's arc still predicts the readings. Otherwise it is uncertain if a dash-jump could
/// have produced the arc within the boost window, and ordinary if not. A second launch inside a possible
/// boost window, such as a double jump, makes the boost uncertain because whether it ends the boost is unknown.
/// </para>
/// <para>
/// Three cases keep that rule honest. When the classifier loses a flight's arc without a capture gap,
/// something bent it, so a possible boost becomes uncertain even if the old arc still predicts the readings
/// when flight resumes. The same holds before flight is confirmed: readings that fail the arc test a full
/// classifier window after the last impulse were bent by an unseen launch, such as a double jump 0.09 s
/// after a dash-jump that the energy from the dash takeoff would otherwise still call a dash-jump. The
/// bent arc may also miss the cluster altogether, so the climb up to the first bent reading gets the
/// same fast-climb test as a climb inside the cluster. Within
/// a cluster, the climb from one impulse to the reading before the next gives that takeoff's launch speed;
/// a dash-like climb that the final arc can't match was slowed by a later launch, such as a double jump
/// 20 ms after a dash-jump that leaves an ordinary-looking arc. When a new impulse cluster replaces one
/// that never reached confirmed flight, the same climb test on the old cluster flags an earlier launch.
/// </para>
/// <para>
/// Some double jumps leave no trace. One within about 15 ms of a dash takeoff (one reading plus 10 ms of
/// climb) can't be told from an ordinary jump, because capture timing makes shorter climbs too noisy, so
/// the flight is graded as ordinary. One that leaves the vertical speed within the classifier's noise,
/// near 0.14 s after a dash-jump, bends nothing the classifier can see.
/// </para>
/// </remarks>
/// <param name="gravity">Effective gravity in units per second squared.</param>
internal sealed class DashJumpDetector(double gravity)
{
    /// <summary>Lowest vertical launch speed, in u/s, accepted as a dash-jump.</summary>
    internal const double MinDashLaunchSpeed = 370;

    /// <summary>Highest vertical launch speed, in u/s, accepted as a dash-jump.</summary>
    internal const double MaxDashLaunchSpeed = 460;

    /// <summary>A launch whose v0 allowance lies entirely below this is ordinary.</summary>
    internal const double OrdinaryBelowLaunchSpeed = 315;

    /// <summary>A launch whose v0 allowance lies entirely above this is ordinary, such as a vent.</summary>
    internal const double OrdinaryAboveLaunchSpeed = 490;

    /// <summary>Lowest horizontal speed, in u/s, accepted as a dash-jump.</summary>
    internal const double MinDashHorizontalSpeed = 600;

    /// <summary>Highest horizontal speed, in u/s, accepted as a dash-jump.</summary>
    internal const double MaxDashHorizontalSpeed = 800;

    /// <summary>Lowest horizontal speed, in u/s, at which a dash-jump can't be ruled out.</summary>
    internal const double MinPossibleHorizontalSpeed = 520;

    /// <summary>Highest horizontal speed, in u/s, at which a dash-jump can't be ruled out.</summary>
    internal const double MaxPossibleHorizontalSpeed = 880;

    /// <summary>Allowance on the energy-based launch speed, in u/s, for reading and phase errors.</summary>
    internal const double LaunchSpeedError = 10;

    /// <summary>Impulses closer than this, in seconds, belong to one takeoff.</summary>
    internal const double ClusterSeconds = 0.050;

    /// <summary>A cluster not followed by confirmed flight within this many seconds is dropped.</summary>
    internal const double PendingSeconds = 1.0;

    /// <summary>
    /// Shortest climb, in seconds after an impulse reading, that can show a launch faster than an ordinary jump.
    /// </summary>
    internal const double MinClimbSeconds = 0.010;

    /// <summary>Allowed slack, in seconds, between the extrapolated takeoff and an impulse's reading interval.</summary>
    internal const double TakeoffSlackSeconds = 0.015;

    /// <summary>Padding, in seconds, added to both ends of a detected takeoff interval.</summary>
    internal const double TakeoffPaddingSeconds = 0.005;

    /// <summary>Height tolerance, in units, for an earlier arc to still predict the readings.</summary>
    internal const double ArcHeightTolerance = 3;

    /// <summary>Vertical speed tolerance, in u/s, for an earlier arc to still predict the readings.</summary>
    internal const double ArcSpeedTolerance = 30;

    /// <summary>Longest extrapolation, in seconds, of an earlier arc across interrupted readings.</summary>
    internal const double ArcSeconds = 1.0;

    // Matches the classifier's latest velocity window, so the arc point is available whenever flight is.
    private const double SampleAge = 0.015;
    private const double SampleSpan = 0.030;
    private const int MaxCandidates = 32;

    private readonly List<Candidate> _candidates = [];
    private double _lastImpulse;
    private FlightLaunch? _flight;
    private Arc? _arc;
    private bool _continuous;
    // The classifier lost the current flight's arc between continuous readings.
    private bool _arcBroken;
    // The pending cluster's readings failed the arc test after a full classifier window.
    private bool _clusterBent;
    // A takeoff in the pending cluster that climbed faster than an ordinary jump before a later impulse.
    private FastClimb? _fastClimb;
    // A replaced cluster that could have been a dash-jump takeoff.
    private FlightLaunch? _unresolved;

    /// <summary>The current flight's launch, or null before flight is confirmed and after landing.</summary>
    internal FlightLaunch? Flight => _flight;

    /// <summary>Forgets everything, for example when a capture ends.</summary>
    internal void Reset()
    {
        _candidates.Clear();
        _flight = null;
        _arc = null;
        _continuous = false;
        _arcBroken = false;
        _clusterBent = false;
        _fastClimb = null;
        _unresolved = null;
    }

    /// <summary>
    /// Marks the readings as discontinuous. The current flight and any pending impulses are kept, but the
    /// flight must be confirmed against its arc when flight resumes.
    /// </summary>
    internal void Interrupt() => _continuous = false;

    /// <summary>Processes one distinct reading after the state classifier has seen it.</summary>
    /// <param name="previous">The reading before <paramref name="history"/>'s latest, if it was continuous.</param>
    /// <param name="state">The classifier's state for the latest reading.</param>
    /// <param name="history">The history, already updated by the classifier.</param>
    internal void Observe(MovementSample? previous, MovementState state, MotionHistory history)
    {
        if (_continuous && _flight is not null && state is not (MovementState.Airborne or MovementState.GroundedOrSliding))
        {
            _arcBroken = true;
        }

        // A full window after the last impulse is enough to confirm a clean arc, so a rejection means a bend.
        // The bent arc may no longer extrapolate back to the cluster, so check the climb up to the bend now.
        if (!_clusterBent && _candidates.Count != 0 && state == MovementState.NoData
            && history.Duration >= MovementStateClassifier.WindowSeconds)
        {
            _clusterBent = true;
            _fastClimb ??= FastClimbTo(history[0]);
        }

        switch (state)
        {
            case MovementState.Impulse when previous is not null:
                AddImpulse(previous, history[0].Timestamp);
                break;
            case MovementState.GroundedOrSliding:
                Reset();
                break;
            case MovementState.Airborne:
                OnAirborne(history);
                break;
            default:
                _continuous = false;
                break;
        }
    }

    private void AddImpulse(MovementSample previous, double time)
    {
        _continuous = false;
        if (_candidates.Count != 0 && time - _lastImpulse <= ClusterSeconds)
        {
            _fastClimb ??= FastClimbTo(previous);
        }
        else
        {
            if (_candidates.Count != 0)
            {
                _unresolved = PossibleDash(previous) ?? _unresolved;
                _candidates.Clear();
            }

            _clusterBent = false;
            _fastClimb = null;
        }

        if (_candidates.Count == MaxCandidates)
        {
            _candidates.RemoveAt(0);
        }

        _candidates.Add(new Candidate(previous.Timestamp, previous.Position, time));
        _lastImpulse = time;
    }

    /// <summary>
    /// Whether the cluster being replaced could have been a dash-jump takeoff, judged by the climb to
    /// <paramref name="end"/>, the last reading before the new cluster.
    /// </summary>
    private FlightLaunch? PossibleDash(MovementSample end)
    {
        foreach (var candidate in _candidates)
        {
            if (!(end.Timestamp - candidate.Impulse > 0))
            {
                continue;
            }

            var (low, high, horizontal) = ClimbSpeeds(candidate, end);
            if (high >= OrdinaryBelowLaunchSpeed && low <= OrdinaryAboveLaunchSpeed
                && horizontal is >= MinPossibleHorizontalSpeed and <= MaxPossibleHorizontalSpeed)
            {
                return Takeoff(candidate, horizontal);
            }
        }

        return null;
    }

    /// <summary>
    /// The oldest impulse of the current cluster whose climb to <paramref name="end"/> was certainly faster
    /// than an ordinary jump yet slow enough for a dash-jump. The end is the reading before a later impulse
    /// of the same cluster, or the first reading that shows the cluster's arc was bent. Climbs shorter than
    /// <see cref="MinClimbSeconds"/> after the impulse are skipped: over them, capture timing made recorded
    /// ordinary jumps look as fast as 383 u/s, against at most 192 u/s over longer ones.
    /// </summary>
    private FastClimb? FastClimbTo(MovementSample end)
    {
        foreach (var candidate in _candidates)
        {
            if (!(end.Timestamp - candidate.Impulse >= MinClimbSeconds))
            {
                continue;
            }

            var (low, _, horizontal) = ClimbSpeeds(candidate, end);
            if (low is >= OrdinaryBelowLaunchSpeed and <= OrdinaryAboveLaunchSpeed
                && horizontal is >= MinPossibleHorizontalSpeed and <= MaxPossibleHorizontalSpeed)
            {
                return new FastClimb(Takeoff(candidate, horizontal), low, candidate.BeforePosition.Z);
            }
        }

        return null;
    }

    /// <summary>
    /// Vertical launch speeds, widened by <see cref="LaunchSpeedError"/>, that carry a takeoff inside the
    /// candidate's reading interval up to <paramref name="end"/>, and the mean horizontal speed in between.
    /// A takeoff from height z₀ at time t_L reaches Δz = z_end − z₀ after Δt = t_end − t_L only if
    /// v0 = Δz/Δt + gΔt/2. The caller ensures <paramref name="end"/> follows the impulse reading.
    /// </summary>
    private (double Low, double High, double Horizontal) ClimbSpeeds(Candidate candidate, MovementSample end)
    {
        var span = end.Timestamp - candidate.Before;
        var latest = end.Timestamp - candidate.Impulse;
        var rise = end.Position.Z - candidate.BeforePosition.Z;
        var fromBefore = rise / span + gravity * span / 2;
        var fromImpulse = rise / latest + gravity * latest / 2;
        return (Math.Min(fromBefore, fromImpulse) - LaunchSpeedError, Math.Max(fromBefore, fromImpulse) + LaunchSpeedError,
            (end.Position - candidate.BeforePosition).Horizontal.Length / span);
    }

    private void OnAirborne(MotionHistory history)
    {
        if (history.VelocityAt(SampleAge, SampleSpan) is not { } velocity)
        {
            _continuous = false;
            return;
        }

        var arc = new Arc(history[0].Timestamp - SampleAge, history.At(SampleAge).Position.Z, velocity.Z);
        var horizontal = velocity.Horizontal.Length;
        if (_candidates.Count != 0 && arc.Time - _lastImpulse > PendingSeconds)
        {
            _candidates.Clear();
        }

        if (_flight is null || (!_continuous && !(_arc is { } last && Predicts(last, arc))))
        {
            var launch = _candidates.Count != 0 ? FromPendingCluster(arc, horizontal) : Unseen(arc, horizontal);
            _flight = Inherit(_flight, Inherit(_unresolved, launch, arc.Time), arc.Time);
        }
        else if (_arcBroken && _flight is { } old && _arc is { } before)
        {
            // The old arc still fits, but something bent it in between, such as a double jump whose 299 u/s
            // nearly matched the arc's own vertical speed.
            _flight = Bend(old, before.Time, arc.Time, horizontal);
        }

        _candidates.Clear();
        _clusterBent = false;
        _fastClimb = null;
        _unresolved = null;
        _arcBroken = false;
        _arc = arc;
        _continuous = true;
    }

    /// <summary>
    /// The launch of a flight confirmed after the pending cluster, checked against what happened inside it.
    /// A climb faster than the final arc's launch speed means a later launch slowed it, such as a double jump
    /// soon after a dash-jump. When the arc can't be traced to an impulse, its speed comes from energy
    /// relative to the climb's takeoff height; a vent's push only adds energy, so it never looks slower. A
    /// bent arc after the cluster means a launch without an impulse. Either one counts as an ordinary launch
    /// after a possible dash-jump.
    /// </summary>
    private FlightLaunch FromPendingCluster(Arc arc, double horizontal)
    {
        var launch = FromCluster(arc, horizontal) ?? Unseen(arc, horizontal);
        if (_fastClimb is { } climb
            && (launch.LaunchSpeed ?? LaunchSpeedFrom(arc, climb.BeforeZ)) + LaunchSpeedError < climb.MinLaunchSpeed)
        {
            launch = Inherit(climb.Takeoff, launch, arc.Time);
        }

        return _clusterBent ? Bend(launch, _lastImpulse, arc.Time, horizontal) : launch;
    }

    /// <summary>
    /// Vertical launch speed, in u/s, of a ballistic flight from height <paramref name="z0"/> through the arc
    /// point, by energy conservation: v0² = vz² + 2g(z − z0). Zero if the arc can't come from that height.
    /// </summary>
    private double LaunchSpeedFrom(Arc arc, double z0) =>
        Math.Sqrt(Math.Max(0, arc.Vz * arc.Vz + 2 * gravity * (arc.Z - z0)));

    /// <summary>
    /// A launch whose arc something bent between <paramref name="from"/> and <paramref name="now"/> without a
    /// visible impulse. The bend counts as an ordinary launch, so a boost that could still apply becomes uncertain.
    /// </summary>
    private static FlightLaunch Bend(FlightLaunch launch, double from, double now, double horizontal) =>
        Inherit(launch, new FlightLaunch(LaunchKind.Ordinary, from, now, null, horizontal), now)
            is { Kind: LaunchKind.Uncertain } merged ? merged : launch;

    /// <summary>An uncertain launch over a candidate's padded reading interval.</summary>
    private static FlightLaunch Takeoff(Candidate candidate, double horizontal) =>
        new(LaunchKind.Uncertain, candidate.Before - TakeoffPaddingSeconds, candidate.Impulse + TakeoffPaddingSeconds,
            null, horizontal);

    /// <summary>Finds the oldest impulse of the cluster whose reading interval the arc's takeoff falls in.</summary>
    private FlightLaunch? FromCluster(Arc arc, double horizontal)
    {
        foreach (var candidate in _candidates)
        {
            var energy = arc.Vz * arc.Vz + 2 * gravity * (arc.Z - candidate.BeforePosition.Z);
            if (energy < 0)
            {
                continue;
            }

            var launchSpeed = Math.Sqrt(energy);
            var takeoff = arc.Time - (launchSpeed - arc.Vz) / gravity;
            if (takeoff < candidate.Before - TakeoffSlackSeconds || takeoff > candidate.Impulse + TakeoffSlackSeconds)
            {
                continue;
            }

            return new FlightLaunch(Classify(launchSpeed, horizontal),
                Math.Min(candidate.Before, takeoff) - TakeoffPaddingSeconds,
                Math.Max(candidate.Impulse, takeoff) + TakeoffPaddingSeconds, launchSpeed, horizontal);
        }

        return null;
    }

    private static LaunchKind Classify(double launchSpeed, double horizontal)
    {
        var low = launchSpeed - LaunchSpeedError;
        var high = launchSpeed + LaunchSpeedError;
        if (high < OrdinaryBelowLaunchSpeed || low > OrdinaryAboveLaunchSpeed
            || horizontal is < MinPossibleHorizontalSpeed or > MaxPossibleHorizontalSpeed)
        {
            return LaunchKind.Ordinary;
        }

        return low >= MinDashLaunchSpeed && high <= MaxDashLaunchSpeed
            && horizontal is >= MinDashHorizontalSpeed and <= MaxDashHorizontalSpeed
            ? LaunchKind.DashJump : LaunchKind.Uncertain;
    }

    /// <summary>
    /// A flight whose takeoff was not seen. A dash-jump launched at v0 would now be (v0 − vz)/g seconds old,
    /// so the boost is possible only for a matching horizontal speed and a fast enough climb.
    /// </summary>
    private FlightLaunch Unseen(Arc arc, double horizontal)
    {
        var newest = Math.Max(0, MinDashLaunchSpeed - arc.Vz) / gravity;
        if (horizontal is < MinPossibleHorizontalSpeed or > MaxPossibleHorizontalSpeed
            || arc.Vz > MaxDashLaunchSpeed || newest >= HeroProfiles.DashJumpBoostMaxSeconds)
        {
            return new FlightLaunch(LaunchKind.Ordinary, double.NaN, double.NaN, null, horizontal);
        }

        return new FlightLaunch(LaunchKind.Uncertain, arc.Time - (MaxDashLaunchSpeed - arc.Vz) / gravity,
            arc.Time - newest, null, horizontal);
    }

    /// <summary>
    /// A new launch that isn't itself a dash-jump leaves an earlier boost uncertain while that boost could
    /// still apply after the new takeoff.
    /// </summary>
    private static FlightLaunch Inherit(FlightLaunch? earlier, FlightLaunch launch, double now)
    {
        if (launch.Kind == LaunchKind.DashJump || earlier is not { Kind: not LaunchKind.Ordinary } old)
        {
            return launch;
        }

        var start = double.IsNaN(launch.EarliestTakeoff) ? now : launch.EarliestTakeoff;
        if (!(start - old.LatestTakeoff < HeroProfiles.DashJumpBoostMaxSeconds))
        {
            return launch;
        }

        return launch.Kind == LaunchKind.Uncertain
            ? launch with
            {
                EarliestTakeoff = Math.Min(old.EarliestTakeoff, launch.EarliestTakeoff),
                LatestTakeoff = Math.Max(old.LatestTakeoff, launch.LatestTakeoff),
            }
            : launch with
            {
                Kind = LaunchKind.Uncertain,
                EarliestTakeoff = old.EarliestTakeoff,
                LatestTakeoff = old.LatestTakeoff,
            };
    }

    /// <summary>Whether an earlier point's gravity arc still predicts a later point.</summary>
    private bool Predicts(Arc earlier, Arc later)
    {
        var dt = later.Time - earlier.Time;
        return dt is >= 0 and <= ArcSeconds
            && Math.Abs(earlier.Z + earlier.Vz * dt - gravity / 2 * dt * dt - later.Z) <= ArcHeightTolerance
            && Math.Abs(earlier.Vz - gravity * dt - later.Vz) <= ArcSpeedTolerance;
    }

    /// <summary>An impulse reading and the reading before it, which bracket a possible takeoff.</summary>
    private readonly record struct Candidate(double Before, Vector3D BeforePosition, double Impulse);

    /// <summary>A possible dash-jump takeoff, the lowest vertical launch speed in u/s its climb allows, and its height.</summary>
    private readonly record struct FastClimb(FlightLaunch Takeoff, double MinLaunchSpeed, double BeforeZ);

    /// <summary>A point on the current flight's arc: time, height and vertical speed.</summary>
    private readonly record struct Arc(double Time, double Z, double Vz);
}
