# Original Endless Online item and hunt icons

Offline exporter reuses `Endless.World` ItemCatalog, EgfArchive and PNG encoding. Source: local official client `gfx/gfx026.egf`, resource `InventoryGraphic * 2`, with the same black transparency key as `client/apps/presentation/InventoryItemArt.cs`. No substitute art or in-game login is used. Preserve original pixels; CSS contains each icon in32px without distorting it. Generated proprietary artwork stays local/ignored.

Rebuild from the Home Hub root:

```sh
python3 theme/item-icons/build.py
```

`item-icons.mjs` serves only numeric PNG names. `adapter.mjs` serves the local files without publishing them. Rebuild after changing the official item publication or graphics archive. Rows without an available graphic retain readable names.

Hunt sprites use NpcCatalog and the original standing frame from `gfx/gfx024.egf`, resource `(Graphic - 1) * 40 + 1`, matching the native quest portrait. The build reads primary monster IDs from the sibling `playthrough/scripts/hunts.json`, exports21 unique sprites into ignored `public/eo-npc-icons`, removes only transparent padding, and preserves original pixels. The numeric PNG route and frontend-only deploy also cover this folder. Missing art retains readable hunt text.
