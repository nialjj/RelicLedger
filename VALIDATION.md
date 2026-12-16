# Validation

Target: installed Slay the Spire 2 public beta **v0.115.0**, commit `5b7e59a8`, Steam build `27301894`.

- Compilation against the installed game, GodotSharp and bundled Harmony: passed.
- Core tests passed **130 assertions across 10 scenarios**. The [55-case checklist](EDGE_CASES.md) maps expected behavior to the test files.
- The power attribution sweep checked 18,755 combinations of stack sources and remaining amounts. The additional randomized checks covered 50,000 block operations and 300,000 damage modifier states in separate development runs.
- Managed integration using the game's .NET 9 runtime: passed. **291 relic scopes, 304 power scopes and 88 event boundaries** installed.
- Real managed creature damage, healing and block methods retained their results. Dry-run mutations, overkill, overhealing and original exceptions behaved correctly.
- Relic/power ownership survived async awaits; nested boundaries and mixed power sources did not inherit an unrelated relic.
- Preview damage produced no statistics. Bonus damage was capped to remaining enemy HP. Relic-granted additive power block was attributed.
- Two real HP-loss calculations followed by one applied result counted a damage reducer once. Recommitting that result added no duplicate reduction.
- Completed-combat save normalization closed only the checkpoint fight, preserving live victory-effect accounting.
- Draw tests passed for opening Innates, capped hands, unrelated draw bonuses, split credit, failures, cancellation and a draw completing after a reload.
- The managed tests verify nested multiplier deltas and late HP increases with synthetic inputs. An energy gain above the cap credited only the actual change.
- Checkpoint tests passed for retries, stale room events, reordered players, rejected saves, replay isolation and malformed JSON. The harness deliberately logs a JSON parse error during the corruption test.
- The installed v0.1.1 DLL and manifest matched the tested build by SHA-256.

The installer writes only the mod DLL and manifest. The test harness uses temporary files, test doubles and process-local patches. It does not open user saves. The native Godot panel and a full graphical combat playthrough have **not** been tested on v0.1.1.

Build/retest commands are in README.md. Integration tests and their source are included in the source package.
