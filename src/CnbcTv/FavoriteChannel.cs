using System.IO;
using System.Text.Json;

namespace CnbcTv;

internal sealed record FavoriteChannel(string Page, string Name)
{
    internal static bool IsValidName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 120 && !name.Any(char.IsControl);

    internal static FavoriteChannel Read(string json, Uri source, FavoriteChannel? knownChannel = null)
    {
        var snapshot = JsonSerializer.Deserialize<BrowserSnapshot>(json);
        if (source.Scheme != Uri.UriSchemeHttps || source.Host != "tv.youtube.com"
            || source.Port != 443 || source.UserInfo.Length != 0
            || snapshot?.Source != source.AbsoluteUri
            || !(SettingsStore.IsChannelPage(source.GetLeftPart(UriPartial.Path))
                || source.AbsolutePath.StartsWith("/watch/", StringComparison.Ordinal)))
            throw new InvalidDataException("Open a YouTube TV channel or its live program before setting a favorite.");

        var channels = snapshot.Channels ?? [];
        if (channels.Any(channel => channel is null || !SettingsStore.IsChannelPage(channel.Page) || !IsValidName(channel.Name)))
            throw new InvalidDataException("YouTube TV returned invalid channel information. The favorite was not changed.");
        if (SettingsStore.IsChannelPage(source.GetLeftPart(UriPartial.Path)))
            channels = channels.Where(channel => channel.Page == source.GetLeftPart(UriPartial.Path)).ToArray();
        if (knownChannel is not null && source.AbsolutePath.StartsWith("/watch/", StringComparison.Ordinal))
        {
            var matches = channels.Where(channel => channel.Page == knownChannel.Page).ToArray();
            if (matches.Length == 1) return matches[0];
            if (channels.Length == 0 && SettingsStore.IsChannelPage(knownChannel.Page) && IsValidName(knownChannel.Name))
                return knownChannel;
            throw new InvalidDataException("The visible channel does not match the live channel opened by Favorite TV. Open the channel page before setting a favorite.");
        }
        if (channels.Length != 1)
            throw new InvalidDataException("The current channel could not be identified unambiguously. Open its channel page in YouTube TV, then choose Set current channel as favorite again.");
        return channels[0] with { Name = channels[0].Name.Trim() };
    }

    private sealed record BrowserSnapshot(string Source, FavoriteChannel[]? Channels);

    internal const string ReadScript = """
        (() => {
          const result = { Source: location.href, Channels: [] };
          if (location.origin !== 'https://tv.youtube.com') return result;
          const roots = [];
          function visit(root) {
            roots.push(root);
            for (const element of root.querySelectorAll('*'))
              if (element.shadowRoot) visit(element.shadowRoot);
          }
          visit(document);
          const clean = text => (text || '').replace(/\s+/g, ' ').trim();
          const validName = text => text && text.length <= 120 &&
            !/^(?:YouTube TV|Live|Home|Watch|View channel|Channel page)$/i.test(text);
          const channelPage = href => {
            if (!URL.canParse(href, location.href)) return null;
            const url = new URL(href, location.href);
            return url.origin === 'https://tv.youtube.com' && !url.username && !url.password &&
              /^\/browse\/UC[A-Za-z0-9_-]+$/.test(url.pathname)
                ? url.origin + url.pathname : null;
          };
          const currentPage = channelPage(location.href);
          if (currentPage) {
            const headings = [...new Set(roots.flatMap(root => [...root.querySelectorAll('h1')]
              .filter(element => element.getClientRects().length > 0)
              .map(element => clean(element.textContent))).filter(validName))];
            const title = clean(document.title.replace(/\s*[-|]\s*YouTube TV\s*$/i, ''));
            const name = headings.length === 1 ? headings[0] : title;
            if (validName(name)) result.Channels.push({ Page: currentPage, Name: name });
          } else if (location.pathname.startsWith('/watch/')) {
            const channels = new Map();
            for (const root of roots) {
              for (const link of root.querySelectorAll('a[href]')) {
                if (!link.getClientRects().length) continue;
                const page = channelPage(link.href);
                if (!page) continue;
                const name = [link.querySelector('img[alt]')?.getAttribute('alt'),
                  link.textContent, link.getAttribute('aria-label')].map(clean).find(validName);
                if (name && !channels.has(page)) channels.set(page, { Page: page, Name: name });
              }
            }
            result.Channels = [...channels.values()];
          }
          return result;
        })()
        """;
}
