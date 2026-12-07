using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace CnbcTv;

public static class CallClassification
{
    public static ActivityState Classify(bool leave, bool callControl) =>
        leave ? callControl ? ActivityState.Active : ActivityState.Unknown : ActivityState.Inactive;
}

internal sealed class CallActivityDetector
{
    private readonly MeetingCallTracker tracker = new("Zoom");

    public ActivitySnapshot Unavailable(string detail) => tracker.Unavailable(detail, MeetingWindow.IsAlive);

    private static readonly Condition LeaveZoom = Buttons("Leave", "Leave meeting", "Leave Meeting", "End", "End meeting", "End Meeting");
    private static readonly Condition CallControls = Buttons("Mute", "Unmute", "Mute microphone", "Unmute microphone",
        "Turn microphone off", "Turn microphone on", "Turn off microphone", "Turn on microphone",
        "Turn camera on", "Turn camera off", "Turn off camera", "Turn on camera",
        "Stop Video", "Start Video", "Mute audio", "Unmute audio");

    private static ActivityState ClassifyWindow(AutomationElement window)
    {
        var hasLeave = window.FindFirst(TreeScope.Descendants, LeaveZoom) is not null;
        var hasControl = hasLeave && window.FindFirst(TreeScope.Descendants, CallControls) is not null;
        return CallClassification.Classify(hasLeave, hasControl);
    }

    public ActivitySnapshot InspectZoomDesktop()
    {
        Process[] processes = [];
        try
        {
            processes = Process.GetProcessesByName("Zoom");
            if (processes.Length == 0)
                return tracker.Evaluate(new(false, false, false, false, false, []), MeetingWindow.IsAlive);
            var conditions = processes.Select(process =>
                (Condition)new PropertyCondition(AutomationElement.ProcessIdProperty, process.Id)).ToArray();
            var windows = AutomationElement.RootElement.FindAll(TreeScope.Children,
                conditions.Length == 1 ? conditions[0] : new OrCondition(conditions));
            if (windows.Count == 0)
                return Unavailable("Zoom is running but has no accessible desktop window.");

            var unknown = false;
            var untrackedCall = false;
            var callWindows = new List<MeetingWindow>();
            foreach (AutomationElement window in windows)
            {
                var state = ClassifyWindow(window);
                if (state == ActivityState.Active)
                {
                    var handle = window.Current.NativeWindowHandle;
                    if (handle == 0) untrackedCall = true;
                    else callWindows.Add(new(window.Current.ProcessId, new IntPtr(handle)));
                }
                unknown |= state == ActivityState.Unknown;
            }
            return tracker.Evaluate(new(true, true, false, unknown, untrackedCall, callWindows), MeetingWindow.IsAlive);
        }
        catch (Exception exception) when (exception is ElementNotAvailableException or COMException
            or InvalidOperationException or Win32Exception or UnauthorizedAccessException)
        {
            return Unavailable($"Zoom desktop accessibility lookup failed: {exception.GetType().Name}.");
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
    }

    private static Condition Buttons(params string[] names) =>
        new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
            new OrCondition(names.Select(name =>
                (Condition)new PropertyCondition(AutomationElement.NameProperty, name)).ToArray()));
}
