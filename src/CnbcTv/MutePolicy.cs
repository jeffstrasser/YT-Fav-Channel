namespace CnbcTv;

public sealed class MutePolicy(bool userMuted)
{
    public bool UserMuted { get; private set; } = userMuted;
    public ActivityState Teams { get; private set; } = ActivityState.Unknown;
    public bool PlaybackReady { get; private set; }
    public bool Enforced => Teams != ActivityState.Inactive || !PlaybackReady;
    public bool EffectiveMuted => UserMuted || Enforced;

    public void UpdateTeams(ActivityState state)
    {
        if (!Enum.IsDefined(state))
        {
            throw new ArgumentOutOfRangeException(nameof(state));
        }

        Teams = state;
    }

    public void SetPlaybackReady(bool ready) => PlaybackReady = ready;

    public bool TryToggleManual()
    {
        if (Enforced)
        {
            return false;
        }

        UserMuted = !UserMuted;
        return true;
    }
}
