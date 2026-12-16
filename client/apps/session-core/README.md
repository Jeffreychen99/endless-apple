# Shared session coordination

Platform-independent navigation intents, frame scheduling and render ownership used by
both Apple hosts. This library depends on the world engine and has no UIKit, asset
packaging or transport-host dependency. Runtime implementations are unchanged from
the former presentation sources; the historical namespace is retained.

The apps and protocol tests reference the compiled library instead of compiling
linked copies. Internal types are visible only to those three consumers. Native
views and feature bindings remain in `../presentation`; session hosting and offline
previews remain in `../host`.
