# Favorite TV for Windows

A small Windows desktop wrapper for YouTube TV: your favorite live channel, revealable
rounded dark mute/pin controls, and remembered window size/location. Video fills the
window when the controls are hidden.

**Automatic mute is best-effort for the Teams and Zoom desktop apps. Browser
calls, including Zoom web and Google Meet, do not trigger auto-mute.
Webcam-triggered muting was removed at the user's request.**

## Run

Requires Windows and the Evergreen WebView2 runtime. Build from source with
the .NET 10 SDK:

```powershell
dotnet run --project .\src\CnbcTv\CnbcTv.csproj
```

The packaged ARM64 and x64 ZIP builds are self-contained folders: extract the entire ZIP
and run `FavoriteChannelTV.exe`. Keep its supporting DLLs and runtime files beside it.
Self-contained builds do not require a separate .NET runtime. Browser
authentication and protected YouTube TV playback still require WebView2.

Release 12 includes **one architecture-selecting per-user installer** named
`favorite-channel-tv-12-setup.exe`. It contains both builds and automatically installs
the native **x64 or ARM64** build for your Windows installation, including
ARM64 on ARM-based PCs rather than an emulated build. Starting with release 11,
32-bit Windows/x86 is no longer a release target, at the user's request.
Setup adds Start menu
shortcuts and an entry in Windows Installed apps; it requires no administrator
access. Releases use the private publisher signature described below; Windows
can still warn about or block an untrusted publisher.

Installer upgrades replace the app files. Close Favorite TV before
installing or uninstalling. Uninstall removes program files and shortcuts, but
preserves local settings and the signed-in WebView2 profile. ZIP builds remain
portable and are not removed by the installer. ZIP and installer builds share
the app's local settings and single running-instance limit. WebView2 is not
installed automatically. If the runtime is missing and browser initialization
fails, the app shows a prompt with Microsoft's download link. Install the
Evergreen Runtime, then restart Favorite TV. Other browser or page-loading failures
do not trigger this installation prompt.

Sign in normally yourself using a YouTube TV subscription carrying your channel.
No credentials should be sent to Copilot. Embedded sign-in and protected live
playback worked in local testing; that is not a promise that Google's policies
or compatibility will remain unchanged. If Google rejects embedded sign-in,
stop rather than use a workaround.

## Controls

Move the pointer over the TV or its narrow top edge to reveal the controls;
they hide after idle, but not while hovered, keyboard-focused, maximized or
filling the work area. Drag anywhere on the title bar outside its buttons to move the window;
dragging from full-size restores a smaller window. Resize
using the window edges. `Alt+F4` or **X** closes it.

- **Mute / Unmute** or `Ctrl+Shift+M`: manual TV mute.
- **On top** or `Ctrl+Shift+P`: keep the TV above other windows.
- `F6`: reveal and focus controls.
- **... > Set current channel as favorite**: save the current channel as your startup channel.
- **...**: check for updates or read protection/privacy information.
- **... > About Favorite TV**: open a small dialog with the running build number and a
  GitHub project link. There are no nested submenus.

The title bar starts as **Favorite TV**. Browse to your preferred channel in
YouTube TV, then choose **... > Set current channel as favorite**. The app saves
the channel page and name immediately and displays **Favorite TV - Channel name**
in its title bar. Each startup opens that channel's current visible Live program,
not the show/video that happened to be playing when it was saved. Choosing the
menu item again replaces the favorite. Merely browsing another channel does not
change it. Until you choose a favorite, the existing saved startup page (CNBC by
default) is preserved.

Channel naming uses explicitly identified channel logos, including open shadow
DOM, or the known default CNBC channel ID. Program headings, document titles and
ordinary link text are never used as channel names. Saved names from older
versions are corrected to CNBC for that known channel; other old names are hidden
until you select the favorite again, with a status message explaining why.
Your saved startup channel is preserved.
If the site exposes no unique channel
identity, open that channel's page before choosing the menu item; the app reports
the problem instead of guessing an ID or saving an unrelated channel. It does
not substitute a stream.

Shortcuts are app-local, not global. Page shortcuts apply only on YouTube TV,
not Google sign-in pages. The app does not replace the site's other controls.
Manual mute/unmute always remains available through the mute button or shortcut,
including during calls, detector failures and browser loading.

The black bottom status bar appears on mouse activity and hides after three
seconds of idle, including when maximized. Hovering over the bar keeps it visible.
Detecting a Teams or Zoom call also keeps it visible until neither call is
detected, then normal mouse/idle visibility resumes.
It stays one line tall; overflowing text scrolls horizontally, pausing at each
end. Errors show a short summary; hover over the bar for the full message and
call-detection details.

## Application updates

The app checks the repository's latest stable GitHub release at startup
and about once every 24 hours while running. **... > Check for updates** checks
manually. Declining an update leaves the app unchanged; it may be offered at the
next startup or daily check. The bottom status bar shows "Checking for updates..."
during a check, then its result, while the bar is revealed. Each update message
clears after 30 seconds; ordinary status refreshes and mouse activity do not bring
it back. The next check shows fresh update status. Check/download errors are
shown without closing the app, and a manual retry is available.

Checks use GitHub's unauthenticated public API. A private repository's releases
are not accessible this way; GitHub returns HTTP 404. The app reports that access
failure instead of claiming it is up to date. No credentials are embedded or
requested by the updater.

Accepting an update opens a Save dialog, then downloads the complete unified
installer (not a delta patch) to a staging directory. Before saving, the app
locks the downloaded file and verifies its size, SHA-256, pinned FuzzyDoodle
Software Authenticode signer and expected version. The verified bytes are
copied to a temporary file beside the chosen destination, marked as an Internet
download (`Zone.Identifier`, including the source URL), and atomically moved
to the final name without overwriting an existing file. Choose a local filesystem
that supports Windows download-origin metadata, such as NTFS; an inability to
record that metadata is an error, not a reason to silently omit security checks.
Incomplete or rejected copies are not exposed as a saved installer.

The app never starts Setup, closes itself for an update, or restarts afterward.
After a successful save it shows the installer path and instructions: close the
app when ready, find the installer in File Explorer, and run Setup interactively.
Launch the installed app yourself, or explicitly select Setup's initially
unchecked launch option. A saved download is not reported as an installed update.

Settings and sign-in stay in local app data. Setup preserves the existing
per-user installation identity. For a portable ZIP copy, Setup updates or creates
the installed copy; it does not overwrite the portable folder. Staged downloads
remain in `%LOCALAPPDATA%\CnbcTv\Updates\<attempt>` and the saved installer stays
where you chose. Remove old attempts only when no download is running.

No update helper, scripts, PowerShell, silent installation, execution-policy
bypass or dynamic compilation is shipped or invoked for updating.
Build/signing/test scripts still use PowerShell on the developer machine.
No new service, paid signing account, certificate installation, trust-store
change or Defender exclusion is required for this workflow. Windows security
checks remain enabled and may still block the installer or app; if blocked,
stop rather than bypassing protection. Self-signing does not establish public
trust or guarantee organizational-policy acceptance.

Release publishers must include the numeric version tag's unified
`favorite-channel-tv-<tag>-setup.exe`, GitHub's SHA-256 asset digest, matching Windows file
version and the expected signing key. Drafts, prereleases, older/equal versions,
unsigned packages and unexpected publishers are not saved as verified downloads. Signing-key
rotation requires shipping an app update with the new trusted fingerprint first.
The first updater-enabled release must be installed manually on older copies.

For download checks using an already signed installer, run
`.\tests\UpdateDownload.Tests.ps1 -SignedInstaller <setup.exe> -Version <four-part-version>`.
It verifies signature, hash, version, download-origin marking, cancellation and
existing-file protection without launching Setup or an app. This does not
substitute for native execution and disposable interactive install/upgrade/
uninstall checks on x64 and ARM64 with the relevant Defender rules enabled.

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

## Automatic call mute

The app reads English Teams desktop accessibility call controls, not meeting
or chat contents. The local probe reported Active during a joined call with
microphone muted and camera off, and Inactive after leaving.

After recognizing a Teams or Zoom meeting, the app remembers its native window
and process identity. It retains meeting detection while that meeting window remains
open, even when any submenu, device picker, camera effects or hidden toolbar
obscures the controls. Scan failures and timeouts use the same window-liveness
check rather than forgetting the meeting. No individual menu labels are required.
Closing the last tracked meeting window or exiting the client releases this
retention; the previous manual mute preference then applies. If a client keeps
the meeting window open after leaving, detection can remain active until it closes;
you can still manually unmute at any time.
These window-lifecycle assumptions still need live Teams/Zoom validation.

The full Zoom desktop client is checked using English accessibility controls.
A Leave or End control and another call control must both be present. A partial
match without a tracked meeting is **Unknown**. Zoom desktop detection has not yet been verified in real
calls. Browser tabs and addresses are not inspected for call detection.

These are heuristics, not supported call-state APIs. They can miss hidden,
changed or localized controls. An unrecognized toolbar can be treated as
inactive even during a call if no meeting window was previously tracked. Teams
or Zoom desktop running without a previously recognized live meeting window,
scan failures and timeouts are **Unknown**, not Inactive. There is no guarantee of instant or
universal detection.

TV starts with the saved manual mute preference. When a meeting is first detected,
mute turns on once, but you can always manually unmute or mute again. Repeated
scans and overlapping Teams/Zoom calls do not cancel that override.
When neither call remains detected, the pre-call mute preference returns:
previously unmuted TV becomes unmuted; previously muted TV stays muted.
In-call changes are temporary and do not replace the saved preference.
Unknown, initializing or failed detectors show warnings but never force or lock
mute. Loading, failed or unavailable playback does not lock the control either.
The status bar uses short call/detection labels; hover over it for detector details.
When neither detector finds an active call, it says "No Teams or Zoom calls
detected." Unavailable detection is still reported separately, so this is not
a guarantee that no call is in progress.
When no call is detected, the saved manual mute preference applies. A mute-application failure is shown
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

If detector health is Unknown, check the named app window and its
accessibility controls, or exit it if not needed. Do not interpret
Unknown as safe to unmute. If live startup fails, use the site's CNBC page
or restart the app. Sign-in expiry, navigation,
settings and mute failures are displayed explicitly.

## Develop and package

```powershell
dotnet test .\tests\CnbcTv.Tests\CnbcTv.Tests.csproj --configuration Release
dotnet publish .\src\CnbcTv\CnbcTv.csproj --configuration Release --runtime win-arm64 --self-contained true --output .\artifacts\favorite-channel-tv-win-arm64
```

The application version is in `src\Directory.Build.props`. Publishing produces
only the self-contained app; no updater helper or duplicate runtime is included.
Installer packaging rejects a stale `UpdateHelper` directory.
Distribution filenames use `FavoriteChannelTV` for binaries and
`favorite-channel-tv` for installers and archives. Always publish into fresh
directories; packaging rejects payload filenames containing the former channel
name. Installation identity, settings and browser-profile locations are unchanged.
Setup removes the specifically named legacy app binaries and shortcuts and the
dedicated legacy `UpdateHelper` directory
when upgrading. Older updaters expect the former installer filename and require
one manual installation of a release using the new naming convention.

For the GitHub release installer, install Inno Setup 6.7 or later, put both
release ZIPs and `SHA256SUMS-<release>.txt` in `artifacts`, then run:

```powershell
.\packaging\Build-Installer.ps1 -ReleaseNumber 4
```

The script verifies the ZIP checksums, extracts fresh payloads, checks native
architectures and version metadata, and creates one offline installer plus a
separate installer checksum file under `artifacts\installers\4`. It packages the exact
released binaries without rebuilding them. Use a fresh `-OutputDirectory`
for repeat builds; `-CompilerPath` can locate `ISCC.exe` if it is not installed
in a standard location. The setup bootstrapper is x86, but its supported
operating systems are x64 and ARM64 Windows only; only the selected native app payload is
installed. This EXE installer is for GitHub distribution;
it is unsigned unless private signing is explicitly requested as described below.

Installer input-guard tests can be run with
`.\tests\InstallerPackaging.Tests.ps1 -CompilerPath 'C:\path\to\ISCC.exe'`.

The manually dispatched **Windows release validation** GitHub Actions workflow
runs on disposable native x64 and ARM64 hosted runners. It checks out the
candidate's exact revision, runs the application tests, downloads the signed
candidate from a draft, and verifies native installation, launch with WebView2,
upgrade from the previous release, settings/profile preservation and uninstall.
It also verifies the default and persisted-favorite startup titles and tests a
standalone candidate install/uninstall. Evidence is uploaded
as workflow artifacts. The destructive installation script refuses to run
outside the disposable-workflow context. It does not import signing certificates,
change Defender policy or publish releases; local signing keys stay local.
GitHub requires push access to read draft releases, so these jobs use a
short-lived `contents: write` workflow token only for the download step;
checkout credentials are not persisted.
Hosted-runner checks do not prove acceptance by an organization's security
policy or verify signed-in YouTube TV playback or live meeting detection.

### Private publisher signing

The reusable private publisher identity is **FuzzyDoodle Software**. Use an
explicit code-signing certificate thumbprint from the current user's Personal
certificate store; the build never chooses a certificate by a fuzzy name.
See `Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert` for local identities.

```powershell
.\packaging\Build-Installer.ps1 -ReleaseNumber 4 `
  -CertificateThumbprint 'YOUR_40_CHARACTER_CERTIFICATE_THUMBPRINT' `
  -SignToolPath 'C:\path\to\Windows SDK\signtool.exe' `
  -OutputDirectory '.\artifacts\privately-signed-4'
```

This signs and SHA-256 timestamps `FavoriteChannelTV.exe` and `FavoriteChannelTV.dll` for both
architectures, plus Setup, its temporary copies, and the uninstaller via Inno's
signing hook. Third-party binaries retain their original signatures. The input
ZIPs are unchanged; signed ZIPs and new checksums are generated in the output's
`signed-archives` folder. Signing/timestamp/integrity errors stop the build;
it never silently falls back to unsigned output. The public `.cer` file can be
shared, but contains no private key. No existing GitHub assets are replaced.

Self-signing **does not establish public trust or eliminate SmartScreen
warnings**. Verification accepts only successful Windows Authenticode checks
or the specific untrusted-root result expected for a private certificate, then
checks the exact signer and presence of a timestamp. It does not install trust
roots or change machine policy.

Validate a signed output with
`.\tests\Signing.Tests.ps1 -SignedOutputDirectory <output> -CertificateThumbprint <thumbprint>`.
This includes rejecting modified executable contents and the wrong publisher.
Native installer testing on each target architecture is still required.

Keep the private key in `Cert:\CurrentUser\My`. To create an encrypted backup,
run the following **interactively**, outside CI, using a non-synced backup path:

```powershell
.\packaging\Backup-SigningCertificate.ps1 `
  -CertificateThumbprint 'YOUR_40_CHARACTER_CERTIFICATE_THUMBPRINT' `
  -BackupDirectory "$env:USERPROFILE\CodeSigningBackups\FuzzyDoodleSoftware"
```

The password is entered through a hidden terminal prompt, not a command argument,
environment variable or chat message. The script exports AES-256-encrypted PFX,
restores it in memory, and verifies that the restored private key can sign.
Keep the password separately and copy the backup to secure offline storage.
New backup directories are restricted to the current user and SYSTEM.
If verification was interrupted after the PFX was exported, rerun the same
backup command with `-VerifyExisting` and enter its original password. This
restores and checks the existing backup without overwriting it.
Never commit PFX/P12 files or upload private keys in release assets; sharing a
publisher key across apps means a compromise affects every app using that key.
GitHub Actions signing secrets and automatic publication are not configured.

See [privacy information](PRIVACY.md) for local data and third-party service
behavior.

Sources:
- [YouTube TV supported devices/browsers](https://support.google.com/youtubetv/answer/7129767)
- [Google embedded-browser sign-in restrictions](https://developers.googleblog.com/guidance-to-developers-affected-by-our-effort-to-block-less-secure-browsers-and-applications/)
- [Teams desktop integration retirement](https://help.elgato.com/hc/en-us/articles/26249796361613-How-to-pair-Stream-Deck-plugin-with-Microsoft-Teams)
