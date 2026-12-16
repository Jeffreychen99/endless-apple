# Offline session support

`OfflineSessionPeer` supplies only an in-memory framed transport. `OfflineSessionFixture`
centralizes synthetic identity, handshake and packet builders shared by protocol tests
and native diagnostic previews. These are fixtures, never production defaults or an
alternate live-session implementation. Current-version headers remain independently
transcribed instead of deriving test expectations from the production identifier map.

Native apps compile this directory only in Debug. Protocol tests compile it in all
configurations. Keep it independent of UIKit, asset loading, credentials and sockets.
Both validation reuse fingerprints include these files.

The primary movement regressions are `movement-runtime` in the protocol suite and
`testSessionMovementAndDash` in native UI tests. They exercise the real session with
serialized server service, not just a fixed reply delay. Mocked frame previews remain
for isolated rendering, gestures and presentation-clock checks. Neither proves live
network or physical-device smoothness by itself.
