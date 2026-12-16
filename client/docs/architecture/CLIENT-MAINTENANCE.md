# Native client maintenance boundaries

## Status rendering

`HudStatusBars` owns live values and accessibility. `PhoneStatusMeter` owns native
geometry and image lifetimes. `PhoneHudArtwork` owns source-art extraction only;
shared world/protocol code must not depend on UIKit.

Repeated layout at the same bounds reuses meter paths. Value changes update only
the clipped fill; bounds changes rebuild geometry. Experience updates are gated
on normalized fraction, description and availability, so accessibility changes
still publish when the numeric fraction remains equal. iPhone does not decode
unused desktop meter sheets. Artwork remains identical to the accepted design.

The native HUD-cap probe checks zero additional geometry builds across twenty
unchanged layout requests per meter, plus empty/half/full fill geometry.

## Pitched PCM audio

`PcmWavePitch` owns pure WAV header validation and sample-rate adjustment.
`SceneSoundPlayer` owns file loading, native decoding and playback. Invalid,
truncated, unsupported or overflowing headers return false without changing input;
a malformed pitch must not escape the worker and disable later sound cues.
No sample bytes are resampled or rewritten. The helper recognizes padded chunks
and validates the declared RIFF extent before writing sample/byte rates.

Run `client/scripts/test.sh --suite pcm-pitch,performance-pipeline` for focused
offline regressions. Native builds and component previews do not establish device
playback or lifecycle acceptance; those remain in the platform backlog.

## One-shot sound ownership

`SceneSoundPlayer` releases each native player on `FinishedPlaying`, detaching
the handler before stopping/disposal. Completion, eviction, disabled banks,
failed playback and Stop share this release path. The last player releases its
audio-session lease immediately rather than waiting for another cue. Music and
ambient loops keep their independently owned leases. Playback notifications run
outside the player lock.

The bounded Mac-hosted `--sound-lifetime-check` uses a generated silent WAV and
checks completion, three consecutive replays, Stop and repeated Dispose. It does
not connect to a game server, change audio preferences or launch a simulator.
