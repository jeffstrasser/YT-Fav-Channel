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

internal static class TeamsActivityDetector
{
    public static ActivitySnapshot Inspect()
    {
        Process[] processes = [];
        try
        {
            processes = Process.GetProcessesByName("ms-teams")
                .Concat(Process.GetProcessesByName("Teams")).ToArray();
            if (processes.Length == 0)
            {
                return new(ActivityState.Inactive, "No Teams desktop process is running.");
            }

            var processConditions = processes.Select(process =>
                (Condition)new PropertyCondition(AutomationElement.ProcessIdProperty, process.Id)).ToArray();
            var windows = AutomationElement.RootElement.FindAll(TreeScope.Children,
                processConditions.Length == 1 ? processConditions[0] : new OrCondition(processConditions));
            if (windows.Count == 0)
            {
                return new(ActivityState.Unknown, "Teams is running but no accessible desktop window is available.");
            }

            var hangup = ButtonNames("Leave", "Hang up", "Leave call", "Leave meeting");
            var callControls = ButtonNames("Mute", "Unmute", "Mute microphone", "Unmute microphone",
                "Turn camera on", "Turn camera off", "Camera", "Mic");
            foreach (AutomationElement window in windows)
            {
                var leave = window.FindFirst(TreeScope.Descendants, hangup);
                if (leave is not null
                    && window.FindFirst(TreeScope.Descendants, callControls) is not null)
                {
                    return new(ActivityState.Active, "English Teams call controls are present, independent of mic/camera state (best-effort).");
                }

                if (leave is not null)
                {
                    return new(ActivityState.Unknown, "A Teams Leave/Hang up control is present, but its call toolbar could not be confirmed.");
                }
            }

            return new(ActivityState.Inactive, "No recognized English call toolbar found in accessible Teams windows (best-effort; hidden/changed controls can be missed).");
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

    private static Condition ButtonNames(params string[] names) =>
        new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
            new OrCondition(names.Select(name =>
                (Condition)new PropertyCondition(AutomationElement.NameProperty, name)).ToArray()));
}
