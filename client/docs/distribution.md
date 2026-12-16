# Local distribution preparation

This records local evidence, not legal clearance or an Apple approval. Outstanding
release work is tracked only in [the client backlog](../TODO.md).

## Build and package checks

No paid membership is needed for an unsigned simulator Release build:

```sh
client/scripts/build-ios.sh -c Release -m:1 --nologo -v quiet
python3 client/scripts/check-release-package.py client/apps/iphone/bin/Release/net10.0-ios/iossimulator-arm64/Endless.iOS.app
```

The checker validates packaged attribution, required-reason privacy declarations,
version fields and obvious private-key/diagnostic-file extensions, and reports
uncompressed bundle size/largest files. It is not a comprehensive secret scanner.
It does not validate signatures, device AOT, entitlements, export compliance,
App Review acceptance or rights. A simulator app cannot be installed on an iPhone.

The privacy manifest declares app-scoped UserDefaults (CA92.1), runtime/app file
access (C617.1), monotonic timing (35F9.1), and the .NET runtime disk-space category
(E174.1). No advertising/tracking SDK was found in the current app project graph.
Data-collection declarations and store labels require a separate review of the EO
service; omission of collected-data entries is not a claim that the service
collects no data. References:
[Microsoft runtime guidance](https://learn.microsoft.com/en-us/dotnet/maui/ios/privacy-manifest?view=net-maui-10.0),
[Apple manifests](https://developer.apple.com/documentation/bundleresources/privacy-manifest-files).

## Bundled content provenance

| Content | Evidence / distribution status |
| --- | --- |
| Retained Ethan Moffat source/font inputs | MIT notice in `licenses/LICENSE`; bundled as Acknowledgments/EndlessClient-MIT.txt. Font origin is documented in engine/source-assets/README.md; check whether original game glyph rights require separate permission. |
| eo-protocol inputs | Preserved MIT notice in licenses/third-party; bundled as Acknowledgments/eo-protocol-MIT.txt. |
| GeneralUser GS v2.0.3 | SoundFont and full license bundled under Assets/Audio. License permits software-project use, but explicitly notes uncertainty about historical sample origins. |
| Carter One | OFL notice bundled with font under Fonts. |
| Official/current and classic EGF, EPF, maps, MIDI, sounds, textures and derived crops | Separate proprietary game inputs. Source-code MIT notices do not grant redistribution rights. Written authorization has not been established in this repository. |
| App icon and locally generated UI artwork | Require source/ownership review alongside the asset inventory; generation alone does not clear embedded game artwork. |
| Inherited GPL-3.0 text | No applicable component established; retain original text and resolve provenance before distribution. Do not assume the entire app is GPL or that the file is irrelevant. |

SharedClientResources.props and PackedGraphics.targets are the build's resource
manifests. The local package checker reports actual largest packaged resources;
client/scripts/audit-assets.py inventories supplied game files without reading
account configuration. Do not attach proprietary bundles or authenticated captures
to public issues or store review notes without authorization.

## Privacy facts for a policy draft

Verified in current source:

- Login credentials are submitted to the configured game service to sign in.
- Registration sends the account name/password, real name, location, email, device name and installation identifier to the game service, with an email PIN when required.
- Optional remembered credentials use WhenUnlockedThisDeviceOnly Keychain storage.
- Audio options, quick-cast assignments and a random installation identifier use
  app preferences. The installation identifier is sent during server initialization.
- Gameplay/chat necessarily exchanges character and message data with the service.
- The Mac has an optional local chat transcript, disabled by default. It can
  include whispers while enabled and stays on the device. Turning it off leaves
  earlier lines in the file.
- App session timeout/conversation diagnostics can be emitted to the system console.
- No external analytics/crash-upload service is configured by the current app
  projects. Apple beta distribution can supply TestFlight diagnostics separately.

A public policy must identify the actual publisher/contact, service recipients,
retention/deletion process, and any operator collection practices. Do not publish a
blanket "no data collected" declaration based solely on local storage. Do not invent
an EO retention policy or assume deleting the app removes all Keychain/server data.
A privacy manifest does not replace the public policy or App Store privacy labels.

## Paid-account boundary

All work above is local and does not purchase membership, accept new agreements,
register devices, create/revoke signing assets, upload builds, publish a policy,
contact game operators, or log into the game. Paid-account actions and owner-supplied
identity/contact/permissions are separate from local engineering preparation.


## In-app information and owner metadata

The `AppInformation` view defines **Privacy & licenses**, with local storage/network facts and
the complete bundled MIT, OFL and SoundFont notices. The same shared view is compiled
by the iPhone and native Mac hosts. On iPhone, More → Privacy & licenses opens
the panel. This local explanation is not a public service
privacy policy. When `EOPrivacyPolicyURL` is a configured absolute HTTPS URL without
embedded credentials, the panel exposes a **Privacy policy** button; it does not
invent a URL for development builds.

Supply owner-approved `EOPublisherName`, `EOSupportEmail` and `EOPrivacyPolicyURL`
strings in a private partial Info.plist, passed as an absolute
`-p:DistributionMetadataFile=/absolute/path/to/distribution.plist` build property.
The common resource manifest imports that file for both Apple apps. Do not store
signing secrets or account credentials in this public app metadata.

Run `check-release-package.py APP --require-distribution-metadata` to require those
three fields in addition to the ordinary package checks. Ordinary local package
inspection still works without publisher metadata. The stricter mode validates
presence and format only; it does not establish ownership, policy accuracy, external
URL availability, permission to redistribute EO assets, or Apple approval.

The inherited GPL text first appears alongside the MIT license in the initial local
commit85e73a2. The currently retained desktop font/rule inputs cite MIT provenance in
`engine/source-assets/README.md`; no GPL source header was found in the Apple C# or
project inputs during this review. That is a source inventory observation, not a
legal determination about the inherited text or proprietary game inputs.

## November 12 release assessment

The iPhone now exposes account/character creation and core convenience, combat-information and NPC-service panels. Local builds and protocol fixtures do not establish native acceptance or App Review readiness. The prioritized release work is in the [iPhone backlog](../apps/iphone/TODO.md#publishing-next).

Apple requires apps supporting account creation to let users initiate account deletion in-app; a local logout or Keychain deletion is not server-account deletion. The EO operator must supply/approve the actual deletion route. See [Apple account-deletion guidance](https://developer.apple.com/support/offering-account-deletion-in-your-app/).

Chat also requires a release assessment of reporting, blocking, moderation and contact information under section 1.2. Broader social/guild features can remain deferred; these safeguards cannot simply be treated as optional polish. Policy links, data disclosures, service/asset authorization and review access are covered by [Apple’s review guidelines](https://developer.apple.com/app-store/review/guidelines/). No App Store upload or publication has been performed.

November12 local check: iPhone Debug/Release simulator builds and Mac Debug build pass. Six core protocol suites pass 272 checks. The unsigned simulator Release package is 148,480,945 bytes (version0.1.0, build1). Package inspection reports only missing publisher name, support email and public HTTPS privacy-policy metadata; this is not a signed-device/TestFlight or rights approval. Evidence is retained in ignored `.local/artifacts/phone-core-20261112/`. The bounded native preview booted but installation hit its time/load limit; automatic shutdown succeeded, so fresh screenshot acceptance remains open.
