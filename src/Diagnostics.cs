namespace ZanFocus;

// Values already available to Scan. No actor references, extra status queries or player IDs in logs.
internal readonly record struct Observation(
    long Now, int Own, Choice Best, int Minimum, Gate Gate, uint Status, bool Ready,
    bool ActorCasting, uint CastId, float Elapsed, float Duration, ushort Used, ushort Handled)
{
    internal bool Enough => Best.Id != 0 && Best.Marks >= Minimum;
    internal string Reason => Best.Id == 0 ? "unreachable" : !Enough ? "below-min" :
        Gate.Conflict ? "conflict" : Gate.Guard ? "guard" : Gate.Casting ? "casting" :
        Gate.Queued ? "queued" : !float.IsFinite(Gate.Lock) || Gate.Lock > 0 ? "lock" :
        Status != 0 ? "status" : Ready ? "ready" : "backoff";
}

// Track only the observed interval. A flag alone never proves an action would have landed.
internal sealed class Diagnostics
{
    private const int PeriodMs = 750, ChangeMs = 200;
    private long nextLog, since, last;
    private int samples, peak, actorIdle, castOnly, idleOnly, changes;
    private int guarded, queued, locked, unavailable;
    private long firstIdleOnly;
    private ulong lastCenter;
    private uint lastCast, reportedCast;
    private bool reportedActor;
    private long maxGap;

    internal bool Tracking => samples != 0;

    internal void Reset()
    {
        samples = 0;
        nextLog = 0;
        lastCenter = 0;
    }

    private string Finish(long now, string cause)
    {
        string text = $"cast=end exit={cause} observedMs={now-since} lastBlockedMs={last-since} maxGapMs={Math.Max(maxGap,now-last)} samples={samples} peak={peak} actorIdleSamples={actorIdle} castOnlySamples={castOnly} idleOnlySamples={idleOnly} firstIdleOnlyMs={firstIdleOnly} guardSamples={guarded} queuedSamples={queued} lockSamples={locked} statusSamples={unavailable} centerChanges={changes} lastCastId={lastCast}";
        Reset();
        return text;
    }

    internal string? End(long now, string cause) =>
        Tracking ? $"[Zan] {Finish(now,cause)} tick={now}" : null;

    internal string? Observe(in Observation o, string outcome = "none", ushort? after = null)
    {
        bool blocked = o.Enough && o.Gate.Casting;
        string? transition = null;
        if (blocked)
        {
            if (!Tracking)
            {
                since = last = o.Now;
                peak = actorIdle = castOnly = idleOnly = changes = 0;
                guarded = queued = locked = unavailable = 0;
                firstIdleOnly = -1;
                maxGap = 0;
                transition = "cast=start";
            }
            else
            {
                if (lastCenter != o.Best.Id) changes++;
                if ((reportedCast != o.CastId || reportedActor != o.ActorCasting) &&
                    o.Now >= nextLog - PeriodMs + ChangeMs)
                    transition = "cast=change";
            }
            samples++;
            maxGap = Math.Max(maxGap,o.Now-last);
            last = o.Now;
            peak = Math.Max(peak,o.Best.Marks);
            lastCenter = o.Best.Id;
            lastCast = o.CastId;
            if (!o.ActorCasting) actorIdle++;
            if (o.Gate.Guard) guarded++;
            if (o.Gate.Queued) queued++;
            if (o.Gate.Lock > 0 || !float.IsFinite(o.Gate.Lock)) locked++;
            if (o.Status != 0) unavailable++;
            // Count simultaneous conditions, not the intersection of separate totals.
            if (o.Status == 0 && (o.Gate with { Casting=false }).Reason == null)
            {
                castOnly++;
                if (!o.ActorCasting)
                {
                    if (idleOnly == 0) firstIdleOnly = o.Now - since;
                    idleOnly++;
                }
            }
        }
        else if (Tracking)
            transition = Finish(o.Now,o.Reason);

        if (transition == null && !o.Ready && o.Now < nextLog) return null;
        nextLog = o.Now + PeriodMs;
        reportedCast = o.CastId;
        reportedActor = o.ActorCasting;
        transition ??= blocked ? "cast=held" : "cast=sample";
        var b = o.Best;
        var g = o.Gate;
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"[Zan] {transition} tick={o.Now} reason={o.Reason} own={o.Own} best={b.Marks} total={b.Total} anchor={!b.Own && b.Id!=0} min={o.Minimum} status={o.Status} guard={g.Guard} conditionCast={g.Casting} actorCast={o.ActorCasting} castId={o.CastId} elapsed={o.Elapsed:F3} duration={o.Duration:F3} lock={g.Lock:F3} queued={g.Queued} ready={o.Ready} used={o.Used} handled={o.Handled} outcome={outcome} after={after}");
    }
}
