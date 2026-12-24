# Reproducible randomizer seeds

Updated 2026-11-29. This is the seed contract and offline preview utility for the future level randomizer. The preview itself does not change Pitfall or make an unverified route executable.

The current packaged Desktop candidate is tracked in [candidate build notes](../artifacts/candidate-builds/CURRENT.md). It includes the Game → Randomizer seed and profile preview controls described here. The UI and manifest workflow are implemented in source; this build has not been accepted in an app or gameplay run.

## Generate or replay a seed

The CLI accepts an optional seed. Omitting it creates a new `G86-` hexadecimal seed and includes it in the JSON result. Pass that exact seed again to reproduce the same order from the same world-model data:

```powershell
& ".\artifacts\publish\Cli\win-x64\Gizmo86.Cli.exe" randomizer preview ".\docs\data\pc-randomizer-world-model.json"
& ".\artifacts\publish\Cli\win-x64\Gizmo86.Cli.exe" randomizer preview ".\docs\data\pc-randomizer-world-model.json" G86-0123456789ABCDEF
& ".\artifacts\publish\Cli\win-x64\Gizmo86.Cli.exe" randomizer preview ".\docs\data\pc-randomizer-world-model.json" G86-0123456789ABCDEF --mode modded --items no-items
& ".\artifacts\publish\Cli\win-x64\Gizmo86.Cli.exe" randomizer preview ".\docs\data\pc-randomizer-world-model.json" G86-0123456789ABCDEF --mode vanilla --items grant --out ".\randomizer-runs\G86-0123456789ABCDEF-vanilla-grant.json"
```

The output is a JSON level-order preview with the normalized seed, algorithm version, source-model SHA-256, and a fingerprint of the selected ruleset profile. The default profile is `vanilla` plus `grant` items. Select `--mode vanilla|modded` and `--items grant|no-items`; the options can appear before or after the seed. Seeds are case-insensitive, trimmed, and limited to 1–64 ASCII letters, digits, hyphens, or underscores. The seed is a replay key; it is not a security credential.

Use `--out <new-file.json>` to save the exact JSON run manifest as well as printing it to standard output. The command creates parent directories and refuses to overwrite an existing file or the source world model. The manifest includes the seed, profile fields/fingerprint, stream name, algorithm version, source-model fingerprint, and candidate order needed to identify and reproduce this preview.

The Desktop app exposes the same preview under **Game → Randomizer**. It uses the world-model snapshot embedded in the build, lets the user enter a seed or click **Randomize seed** to create a replayable `G86-` seed, choose Vanilla/Modded and Grant Items/No Items, view the ordered candidate list, and save the JSON manifest. Generating a seed alone does not build or apply a preview. The displayed source-model hash identifies the bundled snapshot. CLI and Desktop call the same Core preview builder; neither applies the profile to gameplay.

## Determinism contract

- Algorithm version 1 derives a domain-separated SHA-256 counter stream from the normalized seed and stream name, then performs a Fisher–Yates shuffle with rejection sampling to avoid modulo bias.
- Input candidates are first sorted by a stable, unique identifier using ordinal comparison. Candidate ordering in a JSON file or dictionary therefore does not change the result.
- The `level-order-preview` stream name is independent of future `item-pool` or `logic` streams. The same seed may safely drive each category without consuming one shared sequence.
- A complete future run identity is the seed, algorithm version, exact candidate-pool fingerprint, and ruleset-profile fingerprint. The profile is versioned and canonically fingerprints `game-mode` and `item-policy` so vanilla/modded and grant/no-items runs cannot be mistaken for the same configuration.
- The offline preview includes the profile fingerprint in its stream namespace. Reusing the same seed, profile, and source model reproduces the same order; another profile uses an independent deterministic stream. This changes only preview ordering: it does not filter the candidate pool, implement level-mode route rules, or change item/game behavior. Later rule implementations must preserve the profile-scoped streams and record additional rule toggles in a new profile version.

## Scope and safety

The command shuffles the 62 human-named PC level candidates in the current 90-entry archive model for planning only. The model currently records zero runtime-eligible routes and marks loadability unverified. The result is not a playable transition route, does not patch the executable, does not write game memory, and does not change a save. **The offline preview** does not apply Vanilla/Modded route rules, item rewards, No Items suppression, level-entry requirement grants, progression checks, or item placements. Separately, the live Randomizer page can apply the seeded core-item shuffle and the selected Grant Items/No Items policy. In Grant Items mode, a session-only service checks mapped requirements after an observed level entry and grants missing supported items or Rising/Smash Strike; it accounts for earlier planned grants while choosing later requirement branches. In No Items mode, recognized inventory rewards are suppressed. These live behaviors are source-implemented but not accepted in gameplay here, and the underlying requirement data remains community-derived and unverified for PC. The live feature is not a solvability proof or a playable level-order shuffle. A progression-safe mode still needs reviewed PC-verified routes, entrance requirements, and completion rules.

## Planned profile growth

The initial profile contains the user-requested Vanilla/Modded choice and Grant/No Items policy. Live source applies the item policy and supports the level-entry requirement assist described above; Vanilla/Modded route behavior is not yet applied to the offline candidate list, and neither profile makes the current route model playable. Future versioned profile fields can cover starting level, spot shuffle, ability or story gates, idol/explorer rewards, and challenge restrictions. Each new choice must be named and serialized explicitly so two runs with the same seed but different rules cannot be confused. Do not infer these future options from the current CLI labels.

## Provenance

Candidate names, CRCs, and route records come from the local PC crosswalk and the provenance-preserving [PC randomizer world model](data/pc-randomizer-world-model.json). Its input lineage, including installed QuickData links, user-reported connections, and archived DaveUltra/ptle transition candidates, is documented in [level-select research](RANDOMIZER-LEVEL-SELECT-RESEARCH.md) and [source attribution](SOURCE-ATTRIBUTION.md). Avasam/ptle-tools and the archived DaveUltra/ptle source are credited there. No community randomizer code or rule data is copied into this seed implementation.
