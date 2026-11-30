using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace CnbcTv;

public enum CallService { Zoom, Meet }

public static class CallClassification
{
    public static ActivityState Classify(bool leave, bool callControl) =>
        leave ? callControl ? ActivityState.Active : ActivityState.Unknown : ActivityState.Inactive;

    public static bool MatchesHost(CallService service, string address)
    {
        var candidate = address.Contains("://", StringComparison.Ordinal) ? address : "https://" + address;
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)) return false;
        return service == CallService.Meet
            ? uri.Host.Equals("meet.google.com", StringComparison.OrdinalIgnoreCase)
            : uri.Host.Equals("zoom.us", StringComparison.OrdinalIgnoreCase)
                || uri.Host.EndsWith(".zoom.us", StringComparison.OrdinalIgnoreCase);
    }
}

internal static class CallActivityDetector
{
    private static readonly Condition LeaveZoom = Buttons("Leave", "Leave meeting", "Leave Meeting", "End", "End meeting", "End Meeting");
    private static readonly Condition LeaveMeet = Buttons("Leave call", "Leave meeting");
    private static readonly Condition CallControls = Buttons("Mute", "Unmute", "Mute microphone", "Unmute microphone",
        "Turn microphone off", "Turn microphone on", "Turn off microphone", "Turn on microphone",
        "Turn camera on", "Turn camera off", "Turn off camera", "Turn on camera",
        "Stop Video", "Start Video", "Mute audio", "Unmute audio");

    public static ActivitySnapshot InspectZoomDesktop() => Inspect("Zoom desktop", ["Zoom"], window =>
        ClassifyWindow(window, LeaveZoom));

    public static ActivitySnapshot InspectBrowser(CallService service) =>
        Inspect(service == CallService.Meet ? "Google Meet browser" : "Zoom browser", ["chrome", "msedge"], window =>
        {
            if (window.Current.IsOffscreen) return ActivityState.Inactive;
            var address = window.FindFirst(TreeScope.Descendants, new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
                new OrCondition(
                    new PropertyCondition(AutomationElement.NameProperty, "Address and search bar"),
                    new PropertyCondition(AutomationElement.NameProperty, "Search or enter web address"),
                    new PropertyCondition(AutomationElement.NameProperty, "Search or enter address"))));
            if (address is null || !address.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern))
                return ActivityState.Unknown;
            var value = ((ValuePattern)pattern).Current.Value;
            if (!CallClassification.MatchesHost(service, value)) return ActivityState.Inactive;
            return ClassifyWindow(window, service == CallService.Meet ? LeaveMeet : LeaveZoom);
        });

    private static ActivityState ClassifyWindow(AutomationElement window, Condition leave)
    {
        var hasLeave = window.FindFirst(TreeScope.Descendants, leave) is not null;
        var hasControl = hasLeave && window.FindFirst(TreeScope.Descendants, CallControls) is not null;
        return CallClassification.Classify(hasLeave, hasControl);
    }

    private static ActivitySnapshot Inspect(string label, string[] processNames, Func<AutomationElement, ActivityState> inspect)
    {
        Process[] processes = [];
        try
        {
            processes = processNames.SelectMany(Process.GetProcessesByName).ToArray();
            if (processes.Length == 0) return new(ActivityState.Inactive, $"{label}: no process is running.");
            var conditions = processes.Select(process =>
                (Condition)new PropertyCondition(AutomationElement.ProcessIdProperty, process.Id)).ToArray();
            var windows = AutomationElement.RootElement.FindAll(TreeScope.Children,
                conditions.Length == 1 ? conditions[0] : new OrCondition(conditions));
            if (windows.Count == 0)
                return label == "Zoom desktop"
                    ? new(ActivityState.Unknown, "Zoom is running but has no accessible desktop window.")
                    : new(ActivityState.Inactive, $"{label}: no visible browser window found.");

            var unknown = false;
            foreach (AutomationElement window in windows)
            {
                if (label != "Zoom desktop" && window.Current.ClassName != "Chrome_WidgetWin_1") continue;
                var state = inspect(window);
                if (state == ActivityState.Active) return new(state, $"{label}: recognized English call controls.");
                unknown |= state == ActivityState.Unknown;
            }
            return unknown
                ? new(ActivityState.Unknown, $"{label}: controls or browser address are unavailable or incomplete.")
                : new(ActivityState.Inactive, $"{label}: no recognized call controls (best-effort).");
        }
        catch (Exception exception) when (exception is ElementNotAvailableException or COMException
            or InvalidOperationException or Win32Exception or UnauthorizedAccessException)
        {
            return new(ActivityState.Unknown, $"{label} accessibility lookup failed: {exception.GetType().Name}.");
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
