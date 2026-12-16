# Protocol references and attribution

The framing and initialization implementation follows `sorokya/eo-protocol-recharged` (based on `cirras/eo-protocol`); its MIT notice is retained in `eo-protocol-MIT.txt`.

The challenge hash, number-encoding conventions and known hash test vectors follow Ethan Moffat's `eolib-dotnet`. Its package declares MIT licensing and Ethan Moffat as author. The enclosing EndlessClient MIT notice is preserved in the repository's `licenses/LICENSE`. References are pinned in `client/docs/architecture/COMPATIBILITY.md`.

Official game graphics, maps, sounds and data are separate from these source licenses. Locally downloaded files and NuGet-supplied game assets are excluded from source control. The development app bundle is for this local workspace; it is not a redistribution release.

The iPhone MIDI synthesizer bundles unmodified GeneralUser GS v2.0.3 by S. Christian Collins. The full upstream license and pinned source information are in `client/apps/iphone/Assets/Audio/` and the license is included in the app bundle. This instrument bank is separate from the proprietary game compositions.

The offline protocol-reference fixture generator loads pinned pure helpers from `cirras/eolib-python` (Jonah Jeleniewski, MIT); its notice is retained in `eolib-python-MIT.txt`. The application does not import Python or a classic packet SDK. Source revisions, inspected-file hashes and license evidence are in `client/docs/references/upstream-sources.json`.
