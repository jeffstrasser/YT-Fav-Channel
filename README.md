# CNBC TV for Windows

A small Windows desktop wrapper for YouTube TV: live CNBC startup, revealable
rounded dark mute/pin controls, and remembered window size/location. Video fills the
window when the controls are hidden.

**Automatic mute is Teams-desktop-only and best-effort. Webcam-triggered
muting was removed at the user's request after its local detector failed.
Zoom and Google Meet detection are future work.**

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

Move the pointer over the TV to reveal the top strip; it hides after idle,
but not while hovered or keyboard-focused. Drag the strip, not the video,
to move the window. Resize using the window edges. `Alt+F4` or **X** closes it.

- **Mute / Unmute** or `Ctrl+Shift+M`: manual TV mute.
- **On top** or `Ctrl+Shift+P`: keep the TV above other windows.
- `F6`: reveal and focus controls.
- **...**: reload live CNBC, open YouTube TV home, confirm a different CNBC
  channel page, or read protection details.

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

To change the saved channel, use the site's CNBC logo to open its channel
page, then **... > Use current CNBC channel page** and confirm it is CNBC.
Only a validated HTTPS `tv.youtube.com/browse/UC...` page can be saved.

## Teams-only automatic mute

The app reads English Teams desktop accessibility call controls, not meeting
or chat contents. The local probe reported Active during a joined call with
microphone muted and camera off, and Inactive after leaving.

The detector is a heuristic, not a supported Teams call-state API. It can
miss hidden, changed or localized controls. Teams running without accessible
windows, inaccessible UI or a timed-out scan is **Unknown**, not Inactive.
Minimized/popout/reconnect and Teams update coverage must be checked on the
client being used. There is no guarantee of instant or universal detection.

TV starts muted until the browser and detector are ready. A detected Teams
call, Unknown detector or unavailable playback enforces mute. All reasons
must clear before returning to the previous manual mute preference; ending
a call does not override manual mute. A mute-application failure is shown
separately rather than falsely claiming successful protection. Only the
WebView2 TV host is muted, not system volume or other applications.

The retired Teams third-party desktop API is not used. No camera or microphone
capture is performed. Browser Teams, Zoom and Google Meet are not monitored.

## Persistence and troubleshooting

Settings live in `%LOCALAPPDATA%\CnbcTv\settings.json`. Window bounds are
stored in physical pixels with DPI, scaled/clamped into a connected monitor's
work area when restored, and rechecked on display changes. Minimized bounds
are not saved. Manual mute and pin preferences are also retained.

The signed-in browser profile remains in
`%LOCALAPPDATA%\CnbcTv\WebView2Probe` for continuity with the initial probe.
The app never copies authentication data out of that profile.

If detector health is Unknown, open Teams' desktop window and check its
call-state controls, or exit Teams if it is not needed. Do not interpret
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
