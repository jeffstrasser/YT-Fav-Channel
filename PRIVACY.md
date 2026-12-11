# Privacy information

Favorite TV opens YouTube TV in Microsoft Edge WebView2. A qualifying subscription
and your own sign-in are required. The app does not provide television content
or subscription rights.

## Local app data

The app saves mute and always-on-top preferences and window position and size
locally. CNBC is the fixed favorite and startup channel; the app ignores old
saved favorite choices and writes the fixed CNBC page and name when saving
settings. There is no favorite picker or app-operated channel search. At startup,
the app reads CNBC's channel page to find its current visible Live program link.
WebView2 separately stores cookies, sign-in
state, cache and browsing data in its local browser profile. These can contain
personal information. The app does not copy authentication data out of that
profile or send local settings to its developer.

Data is stored under the current user's local app data in CnbcTv. The app does
not add its own encryption to these files. Do not share the settings/browser-profile
directory.

## Automatic call muting

While the app is running, it looks for Teams and Zoom desktop processes and
reads English accessibility button names to infer call and screen-sharing
activity. It temporarily tracks Teams process IDs and meeting window handles.
These observations stay in memory and are not saved or sent to the developer.
It does not read meeting/chat messages or browser tabs for call detection, and
does not capture screen, microphone or camera media. WebView2 camera and
microphone permission requests are denied.

Detection is best-effort, not a privacy or audio-safety guarantee. Browser calls
are not detected. A detected meeting turns mute on once; you can manually
override it. In-call overrides stay in memory, and the saved pre-call mute
preference applies again after neither desktop call is detected. Unknown or
failed detection does not force mute. Close the app to stop its call-activity checks.

## Third-party services

Pages loaded in WebView2 communicate directly with Google/YouTube and their
service providers, which can receive account information, cookies, IP addresses
and viewing activity under their own privacy policies and terms. WebView2
runtime installation, updates and diagnostics are governed by Microsoft.
The app has no developer-operated analytics, advertising SDK or telemetry
endpoint. This does not disable third-party site or runtime data collection.

Google privacy policy: https://policies.google.com/privacy
Microsoft privacy statement: https://privacy.microsoft.com/privacystatement

## Update checks

The app contacts GitHub's public API when started and about once every
24 hours while running to check this repository's latest stable release.
GitHub receives ordinary network request information, such as your IP address
and an app update-checker User-Agent. No Google account, cookies, meeting state
or local settings are sent with these requests.

Only after you approve an available update does the app download the full
unified installer from GitHub and its release-asset CDN. It verifies its
size, SHA-256 digest, expected version and pinned FuzzyDoodle Software signature.
You choose where to save the verified installer. The saved file retains its
Internet origin and GitHub source URL in Windows download-origin metadata.
The app does not run Setup, close itself for updates or restart automatically.
Close the app and run Setup yourself when ready; Windows security checks remain
enabled. A download is not an installation.
Staged installers are retained under CnbcTv\Updates in local app data; they can
be deleted when no download is running. Saved installers remain in the folder
you chose until you delete them.

GitHub privacy statement:
https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement

## Your controls

Use the site's sign-out and Google account controls to manage account activity.
To reset the local browser profile and app preferences, close the app and
remove its local app data (including CnbcTv\WebView2Probe). This signs you out and
discards local preferences; it does not delete data held by Google or Microsoft.
Uninstalling the app or deleting a portable ZIP copy does not automatically
remove its local app data.

For app support and privacy inquiries, use the repository issue tracker:
https://github.com/jeffstrasser/youtube-CNBC-desktop/issues
Issues are public; do not include passwords, cookies, sign-in data, meeting
details or other personal information.
