using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Xunit;

namespace CnbcTv.Tests;

public class LiveStartupBrowserTests
{
    [Fact]
    public async Task StartupFindsCurrentLiveProgramsInsteadOfPersistingAShowUrl()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            _ = dispatcher.InvokeAsync(async () =>
            {
                var directory = Path.Combine(AppContext.BaseDirectory, "startup-browser-" + Guid.NewGuid().ToString("N"));
                var browser = new WebView2();
                var window = new Window { Content = browser, Width = 600, Height = 400, Opacity = 0, ShowInTaskbar = false, ShowActivated = false };
                var browserExited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                Exception? failure = null;
                try
                {
                    window.Show();
                    var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: directory)
                        .WaitAsync(TimeSpan.FromSeconds(20));
                    environment.BrowserProcessExited += (_, _) => browserExited.TrySetResult();
                    await browser.EnsureCoreWebView2Async(environment).WaitAsync(TimeSpan.FromSeconds(20));
                    var core = browser.CoreWebView2;
                    async Task<string[]> Read(string html)
                    {
                        var navigated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                        void Completed(object? sender, CoreWebView2NavigationCompletedEventArgs args)
                        {
                            if (args.IsSuccess) navigated.TrySetResult();
                            else navigated.TrySetException(new InvalidOperationException(args.WebErrorStatus.ToString()));
                        }
                        core.NavigationCompleted += Completed;
                        try
                        {
                            core.NavigateToString("<base href='https://tv.youtube.com/'>" + html);
                            await navigated.Task.WaitAsync(TimeSpan.FromSeconds(15));
                        }
                        finally { core.NavigationCompleted -= Completed; }
                        var location = JsonSerializer.Serialize(new { href = AppSettings.DefaultChannelPage });
                        var json = await core.ExecuteScriptAsync("((location) => { return " + MainWindow.LiveLinkScript + "; })(" + location + ")")
                            .WaitAsync(TimeSpan.FromSeconds(15));
                        return JsonSerializer.Deserialize<string[]>(json)
                            ?? throw new InvalidDataException("The startup script returned no result.");
                    }

                    Assert.Equal(["https://tv.youtube.com/watch/morning-show"], await Read("""
                        <h1>CNBC</h1>
                        <a href='/watch/yesterday'>Yesterday's show</a>
                        <a href='https://example.com/watch/other'>Live</a>
                        <a href='/watch/morning-show'>Live</a>
                        """));
                    Assert.Equal(["https://tv.youtube.com/watch/next-show"], await Read("""
                        <h1>CNBC</h1><div id='host'></div><script>
                        document.getElementById('host').attachShadow({mode:'open'}).innerHTML =
                          "<a href='/watch/next-show' aria-label='Live'>New program</a>";
                        </script>
                        """));
                    Assert.Empty(await Read("<h1>CNBC</h1><a style='display:none' href='/watch/hidden'>Live</a>"));
                    Assert.Equal(2, (await Read("<a href='/watch/first'>Live</a><a href='/watch/second'>Live</a>")).Length);
                }
                catch (Exception exception) { failure = exception; }
                finally
                {
                    browser.Dispose();
                    window.Close();
                    try
                    {
                        if (Directory.Exists(directory))
                        {
                            await browserExited.Task.WaitAsync(TimeSpan.FromSeconds(15));
                            Directory.Delete(directory, recursive: true);
                        }
                    }
                    catch (Exception exception) { failure = failure is null ? exception : new AggregateException(failure, exception); }
                    if (failure is null) completion.TrySetResult();
                    else completion.TrySetException(failure);
                    dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
                }
            });
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        await completion.Task.WaitAsync(TimeSpan.FromSeconds(90));
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "The browser test thread did not stop.");
    }
}
