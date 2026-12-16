# Current map downloads

The connected server can update map assets independently of the client archive. On October 14, 2026, Aeven map 15 required revision 5760/53270 and 36371 bytes; the bundled copy was revision 2123/18628 and 36221 bytes. The downloaded map identifies itself as Aeven Halloween.

## Evidence and flow

Local inspection of the official 0.4.58 executable established:

- Login request: domain 22/30 (wire 19/7), type 1 byte, session short, map short (`0x504c50..0x504d99`).
- Transition request: domain 20/216 (wire 17/40), map short then session short (`0x41909b..0x419156`).
- File envelope: raw `FF FF 06`, embedded action/family, then unencrypted EMF bytes (`0x4f493c..0x4f49fb`). Login embeds wire 61/7; transition embeds 18/40. Do not run this through ordinary session decoding.
- Login file handling at `0x59bafc..0x59bbc1`; transition file handling/save-before-accept at `0x54c37e..0x54c535`.

These are interoperability observations of the official executable, not a claim to its source. Public desktop file-service code informed the lifecycle only.

Shared loading checks a writable cache, then bundled assets, against the server revision and exact length. Missing/invalid data triggers one bounded download; EMF parsing must also succeed before atomic replacement. Failed/cancelled downloads preserve the previous cache. Bundled files are never overwritten. Synchronization and keepalive replies remain serviced during download. The world loop does not start a competing stream read while preparing a destination.

Playtest cache: `<assets>/cache/maps`. iPhone cache: `LocalApplicationData/EndlessApple/maps`, outside the read-only app bundle. The current single-frame implementation accepts map sizes 135–64003 bytes; larger transfers are explicitly unsupported. Requests time out after 60 seconds and have a 2048-packet bound. Reconnect retries failures; there is no automatic reconnect loop.

## Verification

- Offline suite: 6199 assertions passed, including both request layouts/envelopes, wrong-phase/truncated replies, synchronization during download, cache reuse, invalid revision and cancellation preserving old data, and temporary-file cleanup.
- Live login downloaded the current Aeven map and entered the world successfully.
- Live transition to Fairy Soda Pub downloaded map 26 after its bundled copy was temporarily withheld. The 2078-byte download exactly matched the restored original. Movement reached (10,7).
- Cached return to Aeven completed and movement reached (40,57), HP 340/340. The spectator visibly rendered the Halloween map. Session then stopped.
- iPhone simulator build passed with zero warnings/errors.
- Physical-iPhone download/reconnect behavior and interrupted network recovery remain unverified; no device installation was performed.


## Dictionary decompression memory

The existing current16-bit dictionary codec now retains phrase offsets/lengths into its already-decoded output rather than allocating a new array for every dictionary entry. A phrase is the previous output phrase plus the next phrase's first byte; the self-referential next-code case appends that byte explicitly. This preserves the verified codec,65536-entry saturation and16,000,000-byte expansion limit. It changes no network framing or supported download size.

Local synchronous microbenchmarks use identical SHA256 outputs before/after. Literal30,000-byte output:1,586,744→338,064 allocated bytes, median1.6202→0.5967ms. Growing8,006,001-byte output:49,542,000→24,817,944 bytes,7.7054→2.8598ms. Repeated40,001-byte output:1,309,584→333,632 bytes,1.0258→0.5496ms. These are synthetic Mac measurements, not phone FPS or live transition timings. Reproduce with `--map-dictionary-benchmark --benchmark-output PATH`. Independent encoder round trips and focused malformed/saturation/expansion-limit checks use `--map-dictionary-only`.


### Transfer-boundary audit (October19)

The current reader4f4d71..4f4dbe takes a two-byte encoded length, adds the two header bytes and waits for that many buffered bytes. The file branch4f493c..4f49fb recognizes raw FF/FF/06, strips five envelope bytes and delivers the remaining unencrypted file. Inspection has not established an extended length or multi-frame assembly protocol. All465 maps in the inspected0.4.58 bundled snapshot fit the existing transfer cap; the largest is map84 at54,114bytes. This corpus observation does not rule out a larger independently updated server map. Large local/cached-map loading remains separately supported; unverified network assembly stays in [TODO.md](../../TODO.md).
