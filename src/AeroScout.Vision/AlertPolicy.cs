namespace AeroScout.Vision;

public enum AlertKind { None, PersonFound }

/// <summary>
/// Decides when to beep. A beep sounds when a person appears (the count of people
/// rises), never more often than the cooldown. While people stay in view, it
/// reminds again after <see cref="Reminder"/>. Brief dropouts of a scan or two do
/// not count as the person leaving, so a flickering box does not beep repeatedly.
/// </summary>
public sealed class AlertPolicy
{
    public TimeSpan Cooldown { get; init; } = TimeSpan.FromSeconds(2);
    public TimeSpan Reminder { get; init; } = TimeSpan.FromSeconds(8);
    public TimeSpan Forget { get; init; } = TimeSpan.FromSeconds(1.5);

    private int known;            // people we have already alerted about
    private TimeSpan lastAlert = TimeSpan.MinValue / 2;
    private TimeSpan lastSeen = TimeSpan.MinValue / 2;

    /// <param name="now">Monotonic time of this scan.</param>
    public AlertKind Update(int people, TimeSpan now)
    {
        if (people > 0) lastSeen = now;
        else if (now - lastSeen >= Forget) known = 0;

        bool more = people > known;
        bool remind = people > 0 && now - lastAlert >= Reminder;
        if ((more || remind) && now - lastAlert >= Cooldown)
        {
            known = Math.Max(known, people);
            lastAlert = now;
            return AlertKind.PersonFound;
        }
        return AlertKind.None;
    }
}
