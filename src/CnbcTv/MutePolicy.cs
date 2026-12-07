namespace CnbcTv;

public sealed class MutePolicy(bool userMuted)
{
    private bool callMuted = true;
    public bool UserMuted { get; private set; } = userMuted;
    public ActivityState Teams { get; private set; } = ActivityState.Unknown;
    public ActivityState ZoomDesktop { get; private set; } = ActivityState.Unknown;
    public bool HasActiveCall => Teams == ActivityState.Active || ZoomDesktop == ActivityState.Active;
    public bool EffectiveMuted => HasActiveCall ? callMuted : UserMuted;

    public void UpdateTeams(ActivityState state) => UpdateCalls(state, ZoomDesktop);

    public void UpdateZoomDesktop(ActivityState state) => UpdateCalls(Teams, state);

    public void UpdateCalls(ActivityState teams, ActivityState zoomDesktop)
    {
        Validate(teams);
        Validate(zoomDesktop);
        var wasActive = HasActiveCall;
        Teams = teams;
        ZoomDesktop = zoomDesktop;
        if (!wasActive && HasActiveCall) callMuted = true;
    }

    private static void Validate(ActivityState state)
    {
        if (!Enum.IsDefined(state)) throw new ArgumentOutOfRangeException(nameof(state));
    }

    public void ToggleManual()
    {
        if (HasActiveCall) callMuted = !callMuted;
        else UserMuted = !UserMuted;
    }
}
