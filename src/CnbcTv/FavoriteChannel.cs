using System.IO;
using System.Text.Json;

namespace CnbcTv;

internal sealed record FavoriteChannel(string Page, string Name)
{
    internal static bool IsValidName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 120 && !name.Any(char.IsControl);

    internal static string? KnownName(string page) => page == AppSettings.DefaultChannelPage ? "CNBC" : null;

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
        {
            channels = channels.Where(channel => channel.Page == source.GetLeftPart(UriPartial.Path)).ToArray();
            if (KnownName(source.GetLeftPart(UriPartial.Path)) is { } knownName)
                return new(source.GetLeftPart(UriPartial.Path), knownName);
        }
        if (knownChannel is not null && source.AbsolutePath.StartsWith("/watch/", StringComparison.Ordinal))
        {
            var matches = channels.Where(channel => channel.Page == knownChannel.Page).ToArray();
            if (matches.Length == 1)
                return knownChannel with { Name = KnownName(knownChannel.Page) ?? knownChannel.Name };
            if (channels.Length == 0 && SettingsStore.IsChannelPage(knownChannel.Page) && IsValidName(knownChannel.Name))
                return knownChannel with { Name = KnownName(knownChannel.Page) ?? knownChannel.Name };
            throw new InvalidDataException("The visible channel does not match the live channel opened by Favorite TV. Open the channel page before setting a favorite.");
        }
        if (channels.Length != 1)
            throw new InvalidDataException("The current channel could not be identified unambiguously. Open its channel page in YouTube TV, then choose Set current channel as favorite again.");
        return channels[0] with { Name = KnownName(channels[0].Page) ?? channels[0].Name.Trim() };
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
          if (!currentPage && !location.pathname.startsWith('/watch/')) return result;
          const parent = node => node.parentElement || node.getRootNode()?.host;
          const channels = new Map();
          for (const root of roots) {
            for (const image of root.querySelectorAll('img[alt]')) {
              if (!image.getClientRects().length) continue;
              let page = null;
              let linked = false;
              let channelLogo = false;
              for (let node = image; node; node = parent(node)) {
                const hint = `${node.localName} ${node.id} ${node.getAttribute('class') || ''}`;
                if (/(?:channel|network|station)[-_ ]*logo|logo[-_ ]*(?:channel|network|station)/i.test(hint))
                  channelLogo = true;
                if (!linked && node.localName === 'a' && node.hasAttribute('href')) {
                  linked = true;
                  page = channelPage(node.href);
                }
              }
              if (!linked) page = currentPage;
              const name = clean(image.getAttribute('alt'));
              if (!channelLogo || !page || (currentPage && page !== currentPage) || !validName(name)) continue;
              if (!channels.has(page)) channels.set(page, new Set());
              channels.get(page).add(name);
            }
          }
          result.Channels = [...channels].flatMap(([Page, names]) =>
            [...names].map(Name => ({ Page, Name })));
          return result;
        })()
        """;
}
