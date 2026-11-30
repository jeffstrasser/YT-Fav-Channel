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

internal static class CallActivityDetector
{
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

    public static ActivitySnapshot InspectZoomDesktop()
    {
        Process[] processes = [];
        try
        {
            processes = Process.GetProcessesByName("Zoom");
            if (processes.Length == 0) return new(ActivityState.Inactive, "Zoom desktop: no process is running.");
            var conditions = processes.Select(process =>
                (Condition)new PropertyCondition(AutomationElement.ProcessIdProperty, process.Id)).ToArray();
            var windows = AutomationElement.RootElement.FindAll(TreeScope.Children,
                conditions.Length == 1 ? conditions[0] : new OrCondition(conditions));
            if (windows.Count == 0)
                return new(ActivityState.Unknown, "Zoom is running but has no accessible desktop window.");

            var unknown = false;
            foreach (AutomationElement window in windows)
            {
                var state = ClassifyWindow(window);
                if (state == ActivityState.Active) return new(state, "Zoom desktop: recognized English call controls.");
                unknown |= state == ActivityState.Unknown;
            }
            return unknown
                ? new(ActivityState.Unknown, "Zoom desktop: call controls are incomplete.")
                : new(ActivityState.Inactive, "Zoom desktop: no recognized call controls (best-effort).");
        }
        catch (Exception exception) when (exception is ElementNotAvailableException or COMException
            or InvalidOperationException or Win32Exception or UnauthorizedAccessException)
        {
            return new(ActivityState.Unknown, $"Zoom desktop accessibility lookup failed: {exception.GetType().Name}.");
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
