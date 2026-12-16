# Shared Apple application resources

The iPhone and Mac projects import `SharedClientResources.props` here. It owns common bundle resources, font registration, engine references and the packed-graphics target. Platform entry points, icons and app-specific manifests remain with each app; presentation code lives in `../presentation`.

Bundle link names remain stable (`Assets/`, `Fonts/`, `WorldAssets/`), independent of the source directory. Downloaded fonts, game assets and graphics caches remain under the repository’s ignored `.local/` directory. See [setup](../../docs/setup.md) for required local inputs and [asset provenance](Assets/README.md) for artwork sources.
