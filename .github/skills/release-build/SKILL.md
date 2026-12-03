---
name: release-build
description: Run a project's release test pass, build Windows x86, x64, and ARM64 binaries, create one architecture-selecting universal Windows installer, increment the user-selected major/minor/patch version, and publish the verified build to that project's GitHub Releases. Use when the user requests this release workflow or invokes /release-build. Not for routine builds, test-only requests, or release planning.
---

# Cross-project Windows release

Execute this workflow for the current project, adapting commands to its actual stack. This skill defines release requirements, not universal build commands. Do not claim a framework supports a target without verifying it. Loading this skill does not override permissions, repository instructions, branch protections, signing requirements, or approval prompts.

## 1. Identify the project and release path

- Read the repository instructions, Git status, remote, build manifests, test configuration, installer configuration, and existing release workflows/scripts. Reuse the project's supported tooling instead of introducing a competing release system.
- Resolve the intended GitHub repository and authenticated account from the project context and remote. Ask if the target is ambiguous. Do not publish to a guessed repository or fork.
- Work only in an authorized coding workspace. In a read-only primary checkout or general chat, hand execution to an isolated project coding session using the app's supported tools; do not build or edit the primary checkout. Preserve user changes and never silently include unrelated work in a release.
- Identify the intended release branch/ref and commit. If releasing the current branch would include unrelated or unapproved changes, ask which ref to release. Check required CI and release policy.
- Prefer an existing release workflow that can enforce all gates before publication. Inspect its triggers before pushing tags or commits: a tag-triggered workflow must not publish before verification.
- If an existing pipeline cannot meet these requirements, make the smallest directly necessary changes when authorized. Ask before consequential new infrastructure, paid services, signing setup, or product/installer design choices.

## 2. Ask for the version increment

Before changing versions or creating tags, use the available user-question tool to ask **major, minor, or patch**, unless the current release request explicitly specifies the choice or exact version. Show the current stable version and the proposed next version for each choice:

- Major: `1.2.3` becomes `2.0.0`.
- Minor: `1.2.3` becomes `1.3.0`.
- Patch: `1.2.3` becomes `1.2.4`.

Determine the version source from the repository's release convention, manifests, tags, and published GitHub releases. Reconcile conflicting sources before proceeding; do not pick a convenient value silently. Preserve the existing tag prefix and map the release version to platform-specific numeric versions using existing conventions. Do not invent a fourth version component or silently change a prerelease into a stable release.

Check that the proposed version is newer than the applicable published stable version and that its tag/release does not already exist. On a rerun, inspect existing tags, workflow runs, drafts, and uploaded assets before acting. Never overwrite an existing published release, move a tag, or republish the same version without explicit authorization.

## 3. Prepare one reproducible release revision

- Apply the chosen version consistently to required manifests, lockfiles, embedded application metadata, installer metadata, and changelog using existing version tooling where available.
- Restore dependencies with the project's package manager and lockfile. Do not perform unrelated dependency upgrades.
- Prepare an immutable release commit/ref containing the intended source and version changes, following repository commit and approval rules. Record the full SHA. All tests, builds, installer packaging, and release assets must correspond to this exact revision, not a moving branch or mixed working tree.
- If tests reveal a defect requiring source changes, fix only release-relevant issues within scope, create a new final revision, and repeat affected gates. Never reuse stale artifacts from the earlier revision.

## 4. Run the release test pass

- Run the repository's required automated tests and release checks, including configured lint/type/build checks and integration tests required by its release policy. Use real commands and inspect their exit status and results.
- Tests must finish successfully before proceeding to release builds. Never disable, skip, weaken, or rewrite a failing test merely to release.
- If no meaningful automated tests exist, report the missing gate and stop publication until the user explicitly approves a concrete validation alternative. A missing command is not a successful test pass.
- Report blockers accurately, including unavailable credentials, external test services, signing keys, runner access, or dependencies. Do not replace failures with success-shaped fallbacks.

## 5. Build all three Windows targets

Build production/release artifacts for **x86 (32-bit), x64 (AMD64), and ARM64** from the same recorded revision and version. ARM means ARM64 in this skill; ARM32 is not an implicit additional target.

- Use stack-appropriate target identifiers and supported compilers/runtimes. Include each target's native dependencies and required runtime payloads.
- Cross-compilation is acceptable when supported, but verify the actual executable architecture with PE headers or equivalent binary inspection. File names, build arguments, and an AnyCPU label alone are not architecture evidence.
- Run architecture-relevant tests and application smoke checks on compatible Windows runners or supported emulation, especially where native dependencies differ. Cross-compiling alone does not demonstrate that a binary starts successfully.
- Keep target outputs distinct and reject missing, stale, empty, wrong-version, or wrong-architecture artifacts. Record artifact names, sizes, and SHA-256 checksums.
- If a required target cannot be built or its required execution checks cannot be performed, stop before publication and identify what support is missing. Do not silently drop a target, relabel an x64 build as ARM64, or substitute one portable/AnyCPU binary for three verified builds.

## 6. Package and verify one universal Windows installer

Produce **one downloadable Windows installer** that detects the native operating-system CPU architecture and installs the matching x86, x64, or ARM64 application. Three separate installers or a ZIP containing them do not satisfy this requirement.

- Reuse a supported installer/bootstrapper technology already in the project where possible. If none exists, explain the proposed compatible approach and obtain the user's choice before adding a new installer system.
- The bootstrapper must itself run on all three supported Windows targets. Do not choose an x64-only bootstrapper for a universal installer.
- Detect the native OS architecture, not merely the bootstrapper process architecture or a process-level environment variable. Prefer native ARM64 on ARM64 Windows and native x64 on x64 Windows; select x86 on 32-bit Windows.
- Prefer embedding the three verified payloads in the single installer. If the project's established design downloads payloads instead, pin them to this exact release, authenticate/check their hashes, retain required payload assets, and disclose the network requirement. Do not introduce download dependencies without approval.
- Preserve existing install scope, upgrade behavior, user data handling, runtime prerequisites, and signing policy. Never embed credentials or private keys. Do not claim unsigned artifacts are signed.
- Test install, launch, upgrade from the prior supported version when available, and uninstall in disposable compatible Windows environments for all three architectures. Do not install/uninstall on the user's working machine without explicit approval.
- Verify that each architecture receives its native payload and the selected version, and that failures are surfaced rather than reported as success.
- If suitable test environments or installer capabilities are unavailable, report the precise blocker and do not publish a purportedly verified universal installer.

## 7. Publish only after all gates pass

The release gate requires successful tests, all three verified production builds, and a verified universal installer for the exact final revision.

- Generate release notes from the actual changes since the previous applicable release. State the version, supported Windows targets, installer behavior, material known limitations, and network requirements if any.
- Include the universal installer, SHA-256 checksum file, and the project's standard accompanying release assets. Include architecture-specific payloads when the bootstrapper requires them or the project convention calls for them.
- Publish with the existing trusted workflow or GitHub CLI using an explicit repository. Ensure the release tag resolves to the recorded full SHA; never rely on GitHub's default branch when creating a tag/release.
- Stage uploads in a draft when the release system supports it. Verify the complete asset set before changing it to a published release. Honor repository rules for stable/latest versus prerelease status.
- If a workflow automatically publishes, confirm its gate ordering before triggering it, then wait for the exact run to finish and inspect its artifacts and outcome. Dispatching a workflow is not release completion.
- Check the published GitHub release through the API: correct repository, version, tag SHA, published state, expected assets, and nonzero sizes. Download the installer and checksum asset through the authenticated release download path and verify that the downloaded installer's SHA-256 matches the locally verified artifact and published checksum.
- Do not blindly retry after an uncertain publish/upload result. Inspect the remote state first. If publication partially succeeds, report the exact state and recover without deleting releases, moving tags, or replacing public assets without authorization.

## Completion

Return the published release link, version, and universal installer name concisely. Distinguish built targets from execution-tested targets. Report missing gates or partial publication plainly; never call a draft, running workflow, failed test pass, or incomplete architecture matrix a finished release.

This is an on-demand skill, not a scheduled automation. Creating or invoking it without an identified project is not authorization to release every repository.
