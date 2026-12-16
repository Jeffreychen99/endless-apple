# Shared Apple presentation

UIKit views, artwork adapters, input controls and presenters compile from this directory for both iPhone and Mac Catalyst through `SharedPresentation.projitems`. Shared engine rules remain in `client/engine`; presentation does not open a connection or own credentials.

`../resources/SharedClientResources.props` owns the common resource and engine-reference manifest, including skills, dialogs, quests, sound and fonts formerly missing from the Mac manifest. Shared images, fonts and resource packaging live in `../resources`; app icons and platform manifests remain host-specific. `../host/SharedHost.projitems` compiles neutral session controllers from `apps/host` and Apple lifecycle/secure-storage adapters from `apps/platform/apple`. Neither host imports controller source from the iPhone app directory. Device-only Keychain behavior is unchanged; shared hosting does not establish full Mac visual parity.

The historical `Endless.Apple.iOS` namespace is preserved to avoid unrelated API churn. Platform-independent session coordination is compiled once in `../session-core` and referenced by both hosts and the protocol tests. Native views stay source-shared because they target the Apple frameworks. This adds no external package, duplicated packet client or graphics backend.

`ClientBundle` resolves resources from the platform resource root (including
Catalyst's `Contents/Resources` layout). Required images fail with the asset path
instead of a later null-image exception. Both hosts share this lookup.

`WorldTransferController` owns shop, bank and travel listing refreshes for both
network updates and immediate actions. The HUD presenter invokes the listing
refresh at its original reconciliation position; the interaction router delegates
to the same feature controller rather than duplicating view argument lists.
