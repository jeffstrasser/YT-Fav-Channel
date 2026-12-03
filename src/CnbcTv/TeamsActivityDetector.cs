using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace CnbcTv;

public enum ActivityState
{
    Inactive,
    Active,
    Unknown
}

internal sealed record ActivitySnapshot(ActivityState State, string Detail);

internal readonly record struct TeamsWindow(int ProcessId, IntPtr Handle);

internal sealed record TeamsObservation(bool Running, bool Accessible, bool Sharing, bool Partial,
    bool UntrackedCall, IReadOnlyCollection<TeamsWindow> CallWindows,
    IReadOnlyCollection<TeamsWindow>? CameraEffectsWindows = null);

internal sealed class TeamsCallTracker
{
    private readonly HashSet<TeamsWindow> meetingWindows = [];
    private bool untrackedCall;

    public ActivitySnapshot Evaluate(TeamsObservation observation, Func<TeamsWindow, bool> isAlive)
    {
        if (!observation.Running)
        {
            meetingWindows.Clear();
            untrackedCall = false;
            return new(ActivityState.Inactive, "No Teams desktop process is running.");
        }

        if (!observation.Accessible)
            return new(ActivityState.Unknown, "Teams is running but no accessible desktop window is available.");

        meetingWindows.RemoveWhere(window => !isAlive(window));
        if (observation.CallWindows.Count > 0)
        {
            meetingWindows.UnionWith(observation.CallWindows);
            untrackedCall = false;
        }

        if (observation.Sharing || observation.UntrackedCall)
        {
            if (observation.UntrackedCall || meetingWindows.Count == 0) untrackedCall = true;
            return new(ActivityState.Active, observation.Sharing
                ? "Teams screen-sharing controls are present (best-effort)."
                : "Teams call controls are present, but the meeting window could not be tracked.");
        }

        if (observation.CallWindows.Count > 0)
            return new(ActivityState.Active, "English Teams call controls are present, independent of mic/camera state (best-effort).");
        if (observation.CameraEffectsWindows?.Any(meetingWindows.Contains) == true)
            return new(ActivityState.Active, "Camera effects are open in the previously detected Teams meeting window (best-effort).");
        if (observation.Partial)
            return new(ActivityState.Unknown, "A Teams Leave/Hang up control is present, but its call toolbar could not be confirmed.");
        if (meetingWindows.Count > 0)
            return new(ActivityState.Unknown, "The detected Teams meeting window is still open, but its call controls are hidden or unavailable.");
        if (untrackedCall)
            return new(ActivityState.Unknown, "Teams call controls disappeared before a meeting window could be tracked. Open the meeting window or exit Teams.");
        return new(ActivityState.Inactive, "No recognized Teams call or tracked meeting window found (best-effort).");
    }
}

internal sealed class TeamsActivityDetector
{
    private readonly TeamsCallTracker tracker = new();

    public ActivitySnapshot Inspect()
    {
        Process[] processes = [];
        try
        {
            processes = Process.GetProcessesByName("ms-teams")
                .Concat(Process.GetProcessesByName("Teams")).ToArray();
            if (processes.Length == 0)
            {
                return tracker.Evaluate(new(false, false, false, false, false, []), IsAlive);
            }

            var processConditions = processes.Select(process =>
                (Condition)new PropertyCondition(AutomationElement.ProcessIdProperty, process.Id)).ToArray();
            var windows = AutomationElement.RootElement.FindAll(TreeScope.Children,
                processConditions.Length == 1 ? processConditions[0] : new OrCondition(processConditions));
            if (windows.Count == 0)
            {
                return tracker.Evaluate(new(true, false, false, false, false, []), IsAlive);
            }

            var hangup = ButtonNames("Leave", "Hang up", "Leave call", "Leave meeting");
            var callControls = ButtonNames("Mute", "Unmute", "Mute microphone", "Unmute microphone",
                "Turn camera on", "Turn camera off", "Camera", "Mic");
            var shareControls = ButtonNames("Stop sharing", "Stop presenting", "Stop screen sharing",
                "Stop sharing screen", "Stop sharing your screen", "Stop sharing content");
            var callWindows = new List<TeamsWindow>();
            var cameraEffectsWindows = new List<TeamsWindow>();
            var sharing = false;
            var partial = false;
            var untrackedCall = false;
            foreach (AutomationElement window in windows)
            {
                var handle = window.Current.NativeWindowHandle;
                if (handle != 0
                    && window.FindFirst(TreeScope.Descendants,
                        new PropertyCondition(AutomationElement.NameProperty, "Effects and settings")) is not null
                    && window.FindFirst(TreeScope.Descendants,
                        new PropertyCondition(AutomationElement.NameProperty, "More video effects and settings")) is not null)
                    cameraEffectsWindows.Add(new(window.Current.ProcessId, new IntPtr(handle)));
                sharing |= window.FindFirst(TreeScope.Descendants, shareControls) is not null;
                var leave = window.FindFirst(TreeScope.Descendants, hangup);
                if (leave is not null
                    && window.FindFirst(TreeScope.Descendants, callControls) is not null)
                {
                    if (handle == 0)
                        untrackedCall = true;
                    else
                        callWindows.Add(new(window.Current.ProcessId, new IntPtr(handle)));
                }
                else if (leave is not null) partial = true;
            }

            return tracker.Evaluate(new(true, true, sharing, partial, untrackedCall, callWindows, cameraEffectsWindows), IsAlive);
        }
        catch (Exception exception) when (exception is ElementNotAvailableException
            or System.Runtime.InteropServices.COMException or InvalidOperationException
            or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            return new(ActivityState.Unknown, $"Teams accessibility lookup failed: {exception.GetType().Name}.");
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    private static bool IsAlive(TeamsWindow window)
    {
        if (!IsWindow(window.Handle)) return false;
        if (GetWindowThreadProcessId(window.Handle, out var processId) == 0)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        return processId == (uint)window.ProcessId;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(IntPtr window);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    private static Condition ButtonNames(params string[] names) =>
        new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
            new OrCondition(names.Select(name =>
                (Condition)new PropertyCondition(AutomationElement.NameProperty, name)).ToArray()));
}
