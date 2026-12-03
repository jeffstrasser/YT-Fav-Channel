# CNBC TV for Windows

A small Windows desktop wrapper for YouTube TV: live CNBC startup, revealable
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
and run `CnbcTv.exe`. Keep its supporting DLLs and runtime files beside it.
Self-contained builds do not require a separate .NET runtime. Browser
authentication and protected YouTube TV playback still require WebView2.

Release 4 also includes **one universal per-user installer** named
`cnbc-tv-4-setup.exe`. It contains all three builds and automatically installs
the native **x64, ARM64 or x86** build for your Windows installation, including
ARM64 on ARM-based PCs rather than an emulated x86 build. Setup adds Start menu
shortcuts and an entry in Windows Installed apps; it requires no administrator
access. Packages are unsigned, so Windows may warn about an unknown publisher.

Installer upgrades replace the app files. Close CNBC TV before
installing or uninstalling. Uninstall removes program files and shortcuts, but
preserves local settings and the signed-in WebView2 profile. ZIP builds remain
portable and are not removed by the installer. ZIP and installer builds share
the app's local settings and single running-instance limit. WebView2 is not
installed automatically; use the app's runtime-download menu action if needed.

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
- `F6`: reveal and focus controls.
- **...**: reload CNBC live, open YouTube TV home, save a CNBC channel page,
  read protection/privacy information, or open Microsoft's WebView2 runtime
  download page if the runtime is missing.

CNBC is the only supported channel. If its channel page changes, open the CNBC
channel page in YouTube TV, then select **... > Save current page for CNBC** and
confirm. The app stores only that validated YouTube TV channel page and resolves
its current visible Live program. It does not guess channel IDs or substitute a
stream.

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

To update the saved CNBC channel page, use the site's channel logo to open the
CNBC page, then select **... > Save current page for CNBC** and confirm.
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

The full Zoom desktop client is checked using English accessibility controls.
A Leave or End control and another call control must both be present. A partial
match is **Unknown**. Zoom desktop detection has not yet been verified in real
calls. Browser tabs and addresses are not inspected for call detection.

These are heuristics, not supported call-state APIs. They can miss hidden,
changed or localized controls. An unrecognized toolbar can be treated as
inactive even during a call if no meeting window was previously tracked. Teams
or Zoom desktop running without an accessible window, scan failures and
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

If detector health is Unknown, check the named app window and its
accessibility controls, or exit it if not needed. Do not interpret
Unknown as safe to unmute. If live startup fails, use the site's CNBC page
and confirm/reload the channel page. Sign-in expiry, navigation,
settings and mute failures are displayed explicitly.

## Develop and package

```powershell
dotnet test .\tests\CnbcTv.Tests\CnbcTv.Tests.csproj --configuration Release
dotnet publish .\src\CnbcTv\CnbcTv.csproj --configuration Release --runtime win-arm64 --self-contained true --output .\artifacts\cnbc-tv-win-arm64
```

For the GitHub release installer, install Inno Setup 6.7 or later, put all three
release ZIPs and `SHA256SUMS-<release>.txt` in `artifacts`, then run:

```powershell
.\packaging\Build-Installer.ps1 -ReleaseNumber 4
```

The script verifies the ZIP checksums, extracts fresh payloads, checks native
architectures and version metadata, and creates one offline installer plus a
separate installer checksum file under `artifacts\installers\4`. It packages the exact
released binaries without rebuilding them. Use a fresh `-OutputDirectory`
for repeat builds; `-CompilerPath` can locate `ISCC.exe` if it is not installed
in a standard location. The setup bootstrapper is x86 so it can start on all
three supported architectures; only the selected native app payload is
installed. This EXE installer is for GitHub distribution, not Store submission;
it is unsigned unless private signing is explicitly requested as described below.

Installer input-guard tests can be run with
`.\tests\InstallerPackaging.Tests.ps1 -CompilerPath 'C:\path\to\ISCC.exe'`.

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

This signs and SHA-256 timestamps `CnbcTv.exe` and `CnbcTv.dll` for all three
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
roots, change machine policy, or establish Store publisher identity.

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

For Microsoft Store MSIX packaging on **x64, ARM64 and x86**, use
[`packaging\Build-Store.ps1`](packaging/Build-Store.ps1) and the
[Store submission guide](packaging/STORE.md). Real Partner Center identity,
service/branding rights review, privacy-policy hosting and installed-package
certification are required before submission. Packaging alone is not Store
approval. See [privacy information](PRIVACY.md) for local data and third-party
service behavior.

Sources:
- [YouTube TV supported devices/browsers](https://support.google.com/youtubetv/answer/7129767)
- [Google embedded-browser sign-in restrictions](https://developers.googleblog.com/guidance-to-developers-affected-by-our-effort-to-block-less-secure-browsers-and-applications/)
- [Teams desktop integration retirement](https://help.elgato.com/hc/en-us/articles/26249796361613-How-to-pair-Stream-Deck-plugin-with-Microsoft-Teams)
