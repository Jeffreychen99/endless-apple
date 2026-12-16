# Shared Apple session host

Both app projects compile these session controllers, offline previews and diagnostic
adapters through `SharedHost.projitems`. This directory composes the shared engine
and presentation; it does not define a second connection or packet implementation.

`../platform/apple` owns UIKit lifecycle/bootstrap and device-only Keychain storage.
App-specific manifests, icons, SDK configuration and packaged source assets remain
in `iphone` and `mac`. The historic namespace is retained for API stability.

Offline previews, verification fixtures and diagnostic adapters are grouped under
`diagnostics/`; `SharedHost.projitems` imports them explicitly. Existing DEBUG and
FRAME_PROFILE guards remain authoritative: moving files does not enable diagnostic
entry points in ordinary Release builds or introduce a new assembly.

Display/network profiling is opt-in. `WorldPipelineProfile` owns the private,
payload-free export; `VitalsPresentationProfiler` owns display-callback sampling.
`NativeWorldImage.Verification` is a DEBUG-only partial containing pixel/lifetime
fixtures. Runtime image creation stays in
presentation; diagnostic export and synthetic session composition stay here.
