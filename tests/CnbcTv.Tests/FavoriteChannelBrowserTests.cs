using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Xunit;

namespace CnbcTv.Tests;

public class FavoriteChannelBrowserTests
{
    [Fact]
    public async Task BrowserExtractionHandlesChannelPagesWatchLinksAndAmbiguity()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            _ = dispatcher.InvokeAsync(async () =>
            {
                var directory = Path.Combine(AppContext.BaseDirectory, "favorite-browser-" + Guid.NewGuid().ToString("N"));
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
                    async Task<FavoriteChannel> Read(string html, string path)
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
                        var source = new Uri("https://tv.youtube.com" + path);
                        var location = JsonSerializer.Serialize(new { href = source.AbsoluteUri, origin = "https://tv.youtube.com", pathname = source.AbsolutePath });
                        var json = await core.ExecuteScriptAsync("((location) => { return " + FavoriteChannel.ReadScript + "; })(" + location + ")")
                            .WaitAsync(TimeSpan.FromSeconds(15));
                        return FavoriteChannel.Read(json, source);
                    }

                    Assert.Equal(new("https://tv.youtube.com/browse/UC123", "ESPN"),
                        await Read("<title>SportsCenter - YouTube TV</title><h1>SportsCenter</h1><div class='channel-logo'><img alt='ESPN'></div><a href='/browse/UC456'>Other channel</a>", "/browse/UC123"));
                    Assert.Equal(new("https://tv.youtube.com/browse/UC123", "ESPN"),
                        await Read("<title>SportsCenter - YouTube TV</title><h1>SportsCenter</h1><a class='channel-logo' href='/browse/UC123?from=player'><img alt='ESPN'>SportsCenter</a>", "/watch/current-program"));
                    Assert.Equal(new("https://tv.youtube.com/browse/UC456", "Bloomberg"),
                        await Read("<a class='channel-logo' href='/browse/UC456'><div id='host'></div></a><script>document.getElementById('host').attachShadow({mode:'open'}).innerHTML = \"<img alt='Bloomberg'>\";</script>", "/watch/other-program"));
                    Assert.Equal(new(AppSettings.DefaultChannelPage, "CNBC"),
                        await Read("<title>Mad Money - YouTube TV</title><h1>Mad Money</h1><div class='channel-logo'><img alt='CNBC'></div>",
                            new Uri(AppSettings.DefaultChannelPage).AbsolutePath));
                    Assert.Equal(new(AppSettings.DefaultChannelPage, "CNBC"),
                        await Read("<title>Mad Money - YouTube TV</title><h1>Mad Money</h1>",
                            new Uri(AppSettings.DefaultChannelPage).AbsolutePath));
                    await Assert.ThrowsAsync<InvalidDataException>(() =>
                        Read("<title>SportsCenter - YouTube TV</title><h1>SportsCenter</h1><a href='/browse/UC123'><img alt='SportsCenter'>SportsCenter</a>", "/browse/UC123"));
                    await Assert.ThrowsAsync<InvalidDataException>(() =>
                        Read("<a class='channel-logo' href='https://example.com/browse/UC123'><img alt='Other'></a>", "/browse/UC123"));
                    await Assert.ThrowsAsync<InvalidDataException>(() =>
                        Read("<title>Mad Money - YouTube TV</title><h1>Mad Money</h1><a href='/browse/UC123' aria-label='Mad Money'><img class='show-logo' alt='Mad Money'>Mad Money</a>", "/watch/program-title-only"));
                    await Assert.ThrowsAsync<InvalidDataException>(() =>
                        Read("<a class='channel-logo' href='/browse/UC123'><img alt='ESPN'></a><a class='channel-logo' href='/browse/UC456'><img alt='Bloomberg'></a>", "/watch/ambiguous"));
                    await Assert.ThrowsAsync<InvalidDataException>(() =>
                        Read("<a class='channel-logo' href='/browse/UC123'><img alt='ESPN'><img alt='Other'></a><a class='channel-logo' href='/browse/UC456'><img alt='Bloomberg'></a>", "/watch/conflicting-logos"));
                    await Assert.ThrowsAsync<InvalidDataException>(() =>
                        Read("<title>Some program - YouTube TV</title><a style='display:none' href='/browse/UC123'>ESPN</a><a href='https://example.com/browse/UC456'>Other</a>", "/watch/unknown"));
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
