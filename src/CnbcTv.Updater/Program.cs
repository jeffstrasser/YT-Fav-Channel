using System.Runtime.InteropServices;

namespace CnbcTv.Updater;

internal static class Program
{
    [STAThread]
    private static int Main(string[] arguments)
    {
        string? logPath = null;
        UpdateResult result;
        try
        {
            var request = UpdateRequest.Parse(arguments);
            logPath = Path.Combine(Path.GetDirectoryName(request.InstallerPath)!, "update.log");
            result = UpdateWorker.Run(request, new WindowsUpdateHost(),
                message => File.AppendAllText(logPath, $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}"));
        }
        catch (Exception exception) when (UpdateWorker.IsExpectedFailure(exception))
        {
            result = new(UpdateOutcome.Failed, $"CNBC TV update failed: {exception.Message}");
        }
        var detail = result.Message;
        if (logPath is not null)
        {
            try
            {
                File.AppendAllText(logPath, $"{DateTimeOffset.Now:O} {result.Message}{Environment.NewLine}");
                detail += $"{Environment.NewLine}{Environment.NewLine}Details: {logPath}";
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                detail += $"{Environment.NewLine}The update log could not be written: {exception.Message}";
            }
        }
        if (result.Outcome != UpdateOutcome.Completed)
            MessageBox(IntPtr.Zero, detail, "CNBC TV update", result.Outcome == UpdateOutcome.Failed ? 0x10u : 0x30u);
        return (int)result.Outcome;
    }

    [DllImport("user32.dll", EntryPoint = "MessageBoxW", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(IntPtr owner, string text, string caption, uint type);
}
