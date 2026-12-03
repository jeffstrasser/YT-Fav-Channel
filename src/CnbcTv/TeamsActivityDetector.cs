using System.Diagnostics;
using System.Windows.Automation;

namespace CnbcTv;

public enum ActivityState
{
    Inactive,
    Active,
    Unknown
}

internal sealed record ActivitySnapshot(ActivityState State, string Detail);

internal sealed class TeamsActivityDetector
{
    private readonly MeetingCallTracker tracker = new("Teams");

    public ActivitySnapshot Unavailable(string detail) => tracker.Unavailable(detail, MeetingWindow.IsAlive);

    public ActivitySnapshot Inspect()
    {
        Process[] processes = [];
        try
        {
            processes = Process.GetProcessesByName("ms-teams")
                .Concat(Process.GetProcessesByName("Teams")).ToArray();
            if (processes.Length == 0)
            {
                return tracker.Evaluate(new(false, false, false, false, false, []), MeetingWindow.IsAlive);
            }

            var processConditions = processes.Select(process =>
                (Condition)new PropertyCondition(AutomationElement.ProcessIdProperty, process.Id)).ToArray();
            var windows = AutomationElement.RootElement.FindAll(TreeScope.Children,
                processConditions.Length == 1 ? processConditions[0] : new OrCondition(processConditions));
            if (windows.Count == 0)
            {
                return tracker.Evaluate(new(true, false, false, false, false, []), MeetingWindow.IsAlive);
            }

            var hangup = ButtonNames("Leave", "Hang up", "Leave call", "Leave meeting");
            var callControls = ButtonNames("Mute", "Unmute", "Mute microphone", "Unmute microphone",
                "Turn camera on", "Turn camera off", "Camera", "Mic");
            var shareControls = ButtonNames("Stop sharing", "Stop presenting", "Stop screen sharing",
                "Stop sharing screen", "Stop sharing your screen", "Stop sharing content");
            var callWindows = new List<MeetingWindow>();
            var sharing = false;
            var partial = false;
            var untrackedCall = false;
            foreach (AutomationElement window in windows)
            {
                var handle = window.Current.NativeWindowHandle;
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

            return tracker.Evaluate(new(true, true, sharing, partial, untrackedCall, callWindows), MeetingWindow.IsAlive);
        }
        catch (Exception exception) when (exception is ElementNotAvailableException
            or System.Runtime.InteropServices.COMException or InvalidOperationException
            or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            return Unavailable($"Teams accessibility lookup failed: {exception.GetType().Name}.");
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    private static Condition ButtonNames(params string[] names) =>
        new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
            new OrCondition(names.Select(name =>
                (Condition)new PropertyCondition(AutomationElement.NameProperty, name)).ToArray()));
}
