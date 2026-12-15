# Validation

Target: installed Slay the Spire 2 public beta **v0.115.0**, commit `5b7e59a8`, Steam build `27301894`.

- Compilation against the installed game, GodotSharp and bundled Harmony: passed.
- Core tests: **85 assertions across 7 scenarios** passed. Covers fight/run accounting, outside-combat totals, FIFO block, expired block, JSON persistence, reload identity, merged power stacks, capped bonuses, enchantments and multiplier interactions.
- Managed integration using the game's .NET 9 runtime: passed. **291 relic scopes, 304 power scopes and 88 event boundaries** installed.
- Real managed creature damage, healing and block methods retained their results. Dry-run mutations, overkill, overhealing and original exceptions behaved correctly.
- Relic/power ownership survived async awaits; nested boundaries and mixed power sources did not inherit an unrelated relic.
- Preview damage produced no statistics. Bonus damage was capped to remaining enemy HP. Relic-granted additive power block was attributed.
- Two real HP-loss calculations followed by one applied result counted a damage reducer once. Recommitting that result added no duplicate reduction.
- Completed-combat save normalization closed only the checkpoint fight, preserving live victory-effect accounting.
- Installer PowerShell syntax: valid.

No game installation files or user saves were modified. The native Godot panel and a full graphical combat playthrough have **not** been tested. The managed harness substitutes logging and combat-availability checks only within its test process.

Build/retest commands are in README.md. Integration tests and their source are included in the source package.
