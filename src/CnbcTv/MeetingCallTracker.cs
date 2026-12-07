using System.Runtime.InteropServices;

namespace CnbcTv;

internal readonly record struct MeetingWindow(int ProcessId, IntPtr Handle)
{
    internal static bool IsAlive(MeetingWindow window) =>
        IsWindow(window.Handle)
        && GetWindowThreadProcessId(window.Handle, out var processId) != 0
        && processId == (uint)window.ProcessId;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
}

internal sealed record MeetingObservation(bool Running, bool Accessible, bool Sharing, bool Partial,
    bool UntrackedCall, IReadOnlyCollection<MeetingWindow> CallWindows);

internal sealed class MeetingCallTracker(string application)
{
    private readonly object gate = new();
    private readonly HashSet<MeetingWindow> meetingWindows = [];
    private bool untrackedCall;

    public ActivitySnapshot Evaluate(MeetingObservation observation, Func<MeetingWindow, bool> isAlive)
    {
        lock (gate)
        {
            if (!observation.Running)
            {
                meetingWindows.Clear();
                untrackedCall = false;
                return new(ActivityState.Inactive, $"No {application} desktop process is running.");
            }

            meetingWindows.RemoveWhere(window => !isAlive(window));
            if (observation.CallWindows.Count > 0)
            {
                meetingWindows.UnionWith(observation.CallWindows.Where(isAlive));
                untrackedCall = false;
            }

            if (observation.Sharing || observation.UntrackedCall)
            {
                if (observation.UntrackedCall || meetingWindows.Count == 0) untrackedCall = true;
                return new(ActivityState.Active, observation.Sharing
                    ? $"{application} screen-sharing controls are present (best-effort)."
                    : $"{application} call controls are present, but the meeting window could not be tracked.");
            }

            if (meetingWindows.Count > 0)
                return new(ActivityState.Active, observation.CallWindows.Count > 0
                    ? $"English {application} call controls are present, independent of mic/camera state (best-effort)."
                    : $"Retaining meeting detection for the previously detected {application} window; call controls are hidden or unavailable. Manual mute/unmute remains available.");
            if (!observation.Accessible)
                return new(ActivityState.Unknown, $"{application} is running but no accessible meeting controls are available.");
            if (observation.Partial)
                return new(ActivityState.Unknown, $"A {application} Leave/End control is present, but its call toolbar could not be confirmed.");
            if (untrackedCall)
                return new(ActivityState.Unknown, $"{application} call controls disappeared before a meeting window could be tracked.");
            return new(ActivityState.Inactive, $"No recognized {application} call or tracked meeting window found (best-effort).");
        }
    }

    public ActivitySnapshot Unavailable(string detail, Func<MeetingWindow, bool> isAlive)
    {
        var snapshot = Evaluate(new(true, false, false, false, false, []), isAlive);
        return snapshot with { Detail = $"{detail} {snapshot.Detail}" };
    }
}
