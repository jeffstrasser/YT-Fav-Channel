# CNBC TV for Windows

A small Windows desktop wrapper for YouTube TV: live CNBC startup, revealable
rounded dark mute/pin controls, and remembered window size/location. Video fills the
window when the controls are hidden.

**Automatic mute is best-effort for Teams and Zoom desktop, and visible Zoom
and Google Meet tabs in Edge and Chrome. Background browser calls may be
missed. Webcam-triggered muting was removed at the user's request.**

## Run

Requires Windows and the Evergreen WebView2 runtime. Build from source with
the .NET 10 SDK:

```powershell
dotnet run --project .\src\CnbcTv\CnbcTv.csproj
```

The packaged ARM64 build is a self-contained folder: extract the entire ZIP
and run `CnbcTv.exe`. Keep its supporting DLLs and runtime files beside it.
Self-contained builds do not require a separate .NET runtime. Browser
authentication and protected YouTube TV playback still require WebView2.

Sign in normally yourself using a YouTube TV subscription carrying CNBC.
No credentials should be sent to Copilot. Embedded sign-in and protected live
playback worked in local testing; that is not a promise that Google's policies
or compatibility will remain unchanged. If Google rejects embedded sign-in,
stop rather than use a workaround.

## Controls

Move the pointer over the TV or its narrow top edge to reveal the controls;
they hide after idle, but not while hovered, keyboard-focused, maximized or
filling the work area. Drag the **CNBC TV** title area to move the window;
dragging from full-size restores a smaller window. Resize
using the window edges. `Alt+F4` or **X** closes it.

- **Mute / Unmute** or `Ctrl+Shift+M`: manual TV mute.
- **On top** or `Ctrl+Shift+P`: keep the TV above other windows.
- **Channel menu**: choose CNBC, Fox Business, or Bloomberg.
- `F6`: reveal and focus controls.
- **...**: reload the selected live channel, open YouTube TV home, save a
  channel page for the selected network, or read protection details.

CNBC remains the default. Fox Business and Bloomberg need a one-time setup:
choose the network, find and open its channel page in YouTube TV, then select
**... > Save current page for selected channel** and confirm. The app stores
only that validated YouTube TV channel page and resolves its current visible
Live program when you select the network again. It does not guess channel IDs
or substitute a stream. The selected network is restored on next launch.

Shortcuts are app-local, not global. Page shortcuts apply only on YouTube TV,
not Google sign-in pages. The app does not replace the site's other controls.
Automatic mute stays focusable but locked; it cannot be overridden by the
mute button or shortcut.

## Live startup

The default CNBC channel page was observed during the user's setup; the app
loads that page and resolves its current visible **Live** link. It does not
save today's program `/watch/` URL as a permanent channel identifier.
Missing or ambiguous links are visible failures; another stream is never
substituted. Site layout changes and program rollover require continued
validation.

The app attempts ordinary browser playback, without disabling autoplay
policy. If YouTube TV/browser policy requires a user gesture, click the
site's **Play** button. No authentication, DRM or autoplay-policy bypass,
cookie copying, User-Agent spoofing or remote-debugging login is used.

To update a saved channel, use the site's channel logo to open its page, then
**... > Save current page for selected channel** and confirm the network.
Only a validated HTTPS `tv.youtube.com/browse/UC...` page can be saved.

## Automatic call mute

The app reads English Teams desktop accessibility call controls, not meeting
or chat contents. The local probe reported Active during a joined call with
microphone muted and camera off, and Inactive after leaving.

After recognizing a Teams meeting, the app remembers that meeting window.
If its controls disappear while the window remains open, call state becomes
**Unknown** and the TV stays muted, including while selecting another window.
As requested, the app can resume when the tracked meeting window closes and
no other recognized call or sharing controls remain. Teams can replace a
window during a call, so this is not a guarantee of continued mute. If sharing
is detected without a trackable meeting window, the TV stays muted until the
meeting window is recognized or Teams exits.

Zoom desktop and visible Edge/Chrome tabs are checked using English accessibility
controls. For browser windows, the current address is read locally solely to
identify the Zoom or Google Meet host; it is not stored or reported. A Leave
control and another call control must both be present. A partial match is
**Unknown**. Zoom and Meet detection has not yet been verified in real calls.

These are heuristics, not supported call-state APIs. They can miss hidden,
changed or localized controls, background tabs, minimized browser windows,
browser popouts and inaccessible pages. An unrecognized toolbar can be treated
as inactive even during a call if no meeting window was previously tracked.
No browser other than Edge or Chrome and no
browser Teams call is monitored. Teams or Zoom desktop running without an
accessible window, an inaccessible browser address bar, scan failures and
timeouts are **Unknown**, not Inactive. There is no guarantee of instant or
universal detection.

TV starts muted until playback and all detectors are ready. A detected call,
Unknown detector or unavailable playback enforces mute. All reasons
must clear before returning to the previous manual mute preference; ending
a call does not override manual mute. A mute-application failure is shown
separately rather than falsely claiming successful protection. Only the
WebView2 TV host is muted, not system volume or other applications.

The retired Teams third-party desktop API is not used. No camera or microphone
capture is performed.

## Persistence and troubleshooting

Settings live in `%LOCALAPPDATA%\CnbcTv\settings.json`. Window bounds are
stored in physical pixels with DPI, scaled/clamped into a connected monitor's
work area when restored, and rechecked on display changes. Minimized bounds
are not saved. Manual mute and pin preferences are also retained.

The signed-in browser profile remains in
`%LOCALAPPDATA%\CnbcTv\WebView2Probe` for continuity with the initial probe.
The app never copies authentication data out of that profile.

If detector health is Unknown, check the named app or browser window and its
accessibility controls, or exit it if not needed. Do not interpret
Unknown as safe to unmute. If live startup fails, use the site's own CNBC
selection and confirm/reload the channel page. Sign-in expiry, navigation,
settings and mute failures are displayed explicitly.

## Develop and package

```powershell
dotnet test .\tests\CnbcTv.Tests\CnbcTv.Tests.csproj --configuration Release
dotnet publish .\src\CnbcTv\CnbcTv.csproj --configuration Release --runtime win-arm64 --self-contained true --output .\artifacts\cnbc-tv-win-arm64
```

Sources:
- [YouTube TV supported devices/browsers](https://support.google.com/youtubetv/answer/7129767)
- [Google embedded-browser sign-in restrictions](https://developers.googleblog.com/guidance-to-developers-affected-by-our-effort-to-block-less-secure-browsers-and-applications/)
- [Teams desktop integration retirement](https://help.elgato.com/hc/en-us/articles/26249796361613-How-to-pair-Stream-Deck-plugin-with-Microsoft-Teams)
