# Microsoft Store preparation

The app is a full-trust WPF desktop application, not a UWP app. Use MSIX for
Store distribution; the existing ZIP releases are not Store installers.
The script builds self-contained x64, ARM64 (not 32-bit ARM), and x86 packages
and one architecture-selecting MSIX bundle. No Store submission is automatic.

## Identity and build

1. Reserve the app in Partner Center. Copy **Package/Identity/Name**,
   **Package/Identity/Publisher** and **Package/Properties/PublisherDisplayName**
   from Product management > Product identity. Use the exact casing and
   punctuation. Never invent these values for a real submission.
2. Install the .NET 10 SDK and Windows SDK packaging tools on Windows.
   `makeappx.exe` must be on PATH, in an installed Windows SDK, or supplied
   through `-WindowsSdkBin`. On ARM64, x64 SDK tools can run under emulation.
3. Run the following from the repository root, replacing the example identity
   values with the assigned values. Placeholder values are rejected:

   ```powershell
   .\packaging\Build-Store.ps1 `
     -IdentityName 'REPLACE_WITH_PARTNER_CENTER_IDENTITY' `
     -Publisher 'CN=REPLACE_WITH_PARTNER_CENTER_PUBLISHER' `
     -PublisherDisplayName 'REPLACE_WITH_PARTNER_CENTER_PUBLISHER_DISPLAY_NAME' `
     -PackageVersion '4.0.0.0'
   ```

Use the same identity and application ID for future Store updates. Choose a
version higher than the installed Store version; the fourth component must be
zero. The Store allows components up to 65535, but this script limits them to
65534 so they also fit .NET assembly metadata. This example does not release
version 4. The GitHub release number is independent of Store package identity.
`-DisplayName` overrides the manifest display name to match the reserved Store
name; changing the app's in-window branding still requires a source change.

Output defaults to `artifacts\store\<version>`. A pre-existing output directory
is rejected to avoid stale files; use `-OutputDirectory` with a fresh path for
another attempt. The script runs regression tests, publishes all three native
architectures, checks executable/runtime/WebView2 loader architecture and version
metadata, generates icons from the existing artwork, and invokes MakeAppx with
semantic validation enabled. It leaves staging files for inspection.

Upload `CnbcTv-<version>.msixbundle` in the MSIX submission's Packages page,
not the ZIPs or staging folders. Individual `.msix` files and SHA-256 checksums
are also retained. Store MSIX submissions do not require buying a signing
certificate; Microsoft signs the accepted packages. These outputs are unsigned
and are not directly installable on ordinary customer PCs before Store signing.
The script does not create an `.msixupload` symbols archive. Configure symbols
submission separately if Store crash diagnostics are needed.

To exercise the input guards and build/inspect a bundle with a clearly named
test identity (never submit that output), run:

```powershell
.\tests\StorePackaging.Tests.ps1 -WindowsSdkBin 'C:\path\to\Windows SDK\bin\10.0.26100.0\x64'
```

## Submission blockers to resolve

- **Identity:** real Partner Center values are still required. Test identities
  only verify packaging; do not upload them or change identity after publishing.
- **Rights and Store policy:** confirm permission/legal entitlement to the CNBC
  name, content, artwork and third-party-service integration before submission.
  Do not imply CNBC/NBCUniversal/Google endorsement without authorization.
  A disclaimer alone is not permission. Store policy 10.1 also restricts web-app
  submissions to site owners; obtain clarification if Microsoft classifies this
  wrapper as a web app. Packaging does not establish eligibility.
- **Privacy:** review `PRIVACY.md` for the actual publisher's practices, publish
  it at a stable public HTTPS URL, and enter that URL in Partner Center.
  A GitHub-hosted rendered policy may be used if accessible to all customers.
  Replace/add the publisher's preferred support/privacy contact if needed.
  The same text is embedded in the app's **... > Privacy information** dialog.
- **Listing:** provide the reserved name, accurate description, support URL,
  actual app screenshots, age rating/content questionnaire, target markets and
  any required service/content disclosures. `assets\StoreListingLogo.png` in
  build output is a 300x300 rendition of the existing artwork, not a screenshot.
  Explain that a paid third-party YouTube TV subscription carrying CNBC and
  supported service location are required; do not advertise free TV.
- **Restricted capability:** explain `runFullTrust` in submission/certification
  notes. WPF, WebView2 and desktop UI Automation call checks need a normal
  interactive desktop process. The app requests no elevation or `uiAccess`,
  does not record meetings, and does not modify other applications.
- **Dependencies:** .NET is self-contained, but Evergreen WebView2 is not
  bundled. Verify it on clean supported Windows installations. When absent,
  the app explains how to open Microsoft's runtime download page; it never
  silently installs software. If certification requires offline or automatic
  provisioning, resolve that before submission rather than assuming WebView2
  is present. Fixed-version WebView2 is not configured by this packaging.
- **Updates:** packaged processes disable GitHub update checks and installer
  downloads. Keep distribution and updates in the Store. Verify that **Check
  for updates** directs the installed package's user to Store updates.

## Certification and installed-package checks

The manifest targets Windows Desktop 10.0.19045.0 and later (Windows 10 22H2 /
Windows 11); .NET's current supported-OS/servicing requirements still apply.
The declared manifest versions are not evidence of testing on those systems.

Before submitting, run Windows App Certification Kit against the real packages
and review all failures. For local MSIX installation, sign with a development
certificate whose subject exactly matches the package publisher and trust it
only on the test device. Do not commit/export private keys, distribute that
certificate to customers, or alter machine trust automatically. Alternatively,
use a Partner Center private flight after upload for Store-signed testing.

Check the installed Store package, not just `dotnet run`, on native x64,
ARM64, and x86-capable Windows hardware:

- Install/launch as a standard user without a separate .NET runtime; verify
  architecture selection, shortcut/icon quality, missing-WebView2 handling,
  update and uninstall/reset behavior.
- Sign in normally, validate DRM/live CNBC playback, sign-out and profile
  persistence. Google may reject embedded sign-in; do not bypass restrictions.
  Consider the service's regional and account limits during certification.
- Verify mute/pin, resizing/placement, keyboard access, screen-reader controls,
  privacy information, and a long-running playback session.
- Verify Teams/Zoom calls, hidden/closed/replaced meeting windows, sharing and
  detector failures under MSIX identity. Desktop UI Automation behavior must
  be tested in the packaged process; never "fix" it with elevation or uiAccess.
- Verify an update retains intended settings and no install-directory writes
  occur. Store and ZIP installations may have separate virtualized profiles.
  Do not promise migration or copy browser authentication between them.
- Provide reviewers reproducible steps and lawful access to required content
  through Partner Center's private certification notes, not public repository
  issues. Do not embed credentials in the app or package.

## References

- [Manual desktop MSIX packaging](https://learn.microsoft.com/windows/msix/desktop/desktop-to-uwp-manual-conversion)
- [Store package requirements and signing](https://learn.microsoft.com/windows/apps/publish/publish-your-app/msix/app-package-requirements)
- [Microsoft Store policies](https://learn.microsoft.com/windows/apps/publish/store-policies)
- [WebView2 deployment](https://learn.microsoft.com/microsoft-edge/webview2/concepts/distribution)
- [Windows App Certification Kit](https://learn.microsoft.com/windows/uwp/debug-test-perf/windows-app-certification-kit)
