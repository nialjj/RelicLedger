# Validation

Tested on Slay the Spire 2 public beta **v0.115.0**, commit `5b7e59a8`, Steam build `27301894`.

## In-game results

On December 17, 2026, an offline test profile ran the actual Windows game with a 1280×720 viewport. The test loaded a copy of the installed v0.1.1 DLL and then the v0.1.2 release candidate. A separate test mod drove the game commands, read game state directly and captured the F8 table. The test mod is excluded from the release.

### Hover and inspection menu in v0.3.0

The beta client passed 13 hover checks and 9 inspection checks across eight relics. The test clicked inventory icons, used both arrows, closed the menu, and reopened it during and after combat. Anchor showed only HP saved and block gained on hover. Clicking revealed triggers as well. The right arrow switched to Vajra with 2 bonus damage this fight, 3 for the run, and separate power and trigger rows. The left arrow returned to Anchor without leaving a duplicate panel.

Burning Blood showed the capped heal under **Last fight** after victory. A newly obtained Happy Flower showed only run values. Membership Card showed the empty state. The test confirmed that each details panel stayed within the viewport and clear of the left arrow, then disappeared after closing. All 180 per-relic values in F8 matched the expected results for the two fights and whole run below. The tested DLL and manifest matched the release ZIP and Steam installation by SHA-256.

### Inventory tooltips in v0.2.0

The same isolated client ran two controlled fights with v0.2.0. Mouse motion over the inventory opened the native tooltips. All 13 checks of the rendered labels passed across eight relics. All 180 values in the F8 rows for six combat relics matched expectations across the two fights and whole run. Here are the main effects.

| Relic | Measurement | Fight 1 | Fight 2 | Run |
| --- | --- | ---: | ---: | ---: |
| Anchor | HP saved | 7 | 10 | 17 |
| Anchor | Block gained | 10 | 10 | 20 |
| Bronze Scales | Damage | 3 | 6 | 9 |
| Bag of Preparation | Cards drawn | 2 | 2 | 4 |
| Vajra | Bonus damage | 1 | 2 | 3 |
| Lantern | Energy | 1 | 1 | 2 |
| Burning Blood | HP healed | 0 | 5 | 5 |

Anchor updated from 0 to 7 HP saved while the pointer stayed still. Bronze Scales opened fight two with 0 fight damage and 3 run damage. Burning Blood showed the capped 5 HP heal under **Last fight** after victory. A newly obtained Happy Flower showed only the run column, and Membership Card showed **No tracked effects yet**. Moving away removed the highlights. The release ZIP contains the same DLL and manifest as the tested client.

### Three fights and a retry

The following results matched on v0.1.1 and v0.1.2. Each row records the completed fight. The final row is the result of selecting **Whole run**. No between-fight effects contributed to these columns in this test.

| Encounter | Direct damage | Bonus damage | Draw | Heal | Block | HP saved | Reduced | Energy | Triggers | Powers |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Shrinker Beetle | 3 | 1 | 0 | 0 | 10 | 7 | 0 | 0 | 4 | 4 |
| Fuzzy Wurm Crawler | 6 | 2 | 2 | 4 | 10 | 10 | 1 | 0 | 5 | 4 |
| Sludge Spinner | 6 | 2 | 2 | 6 | 10 | 10 | 1 | 1 | 6 | 4 |
| **Whole run** | **15** | **5** | **4** | **10** | **30** | **27** | **2** | **1** | **15** | **12** |

The test used Ironclad and seed `LEDGER42`. It selected encounters explicitly and granted Anchor, Vajra, Tungsten Rod, Bronze Scales and Happy Flower alongside Burning Blood. The game resolved incoming hits of 7, then 7 and 8, then 9 and 10. The test played one, two and two starter Strikes respectively, then used the game's kill command to reach each victory. It measured HP changes on both sides, block spent, actual hand size, energy, positive power stacks and Strike damage above base. On v0.1.2 the test also counted the game's relic flash events independently. All 200 values across the 20 per-fight relic rows agreed with these measurements.

- **Retry.** The test first entered fight two and took a 4-point hit. The run showed 11 HP saved. After returning to the menu and reloading in the same process, it showed 7 again. Repeating the fight produced exactly one completed entry.
- **Acquisition.** The test granted Bag of Preparation after reloading. The opening hand grew from five to seven cards. The bag appeared only in fights two and three. Happy Flower granted its one energy on the third retained turn.
- **Presentation and storage.** F8 opened and closed the panel. Live rows, earlier fights revisited after victory, cumulative totals, JSON reports and completed checkpoints agreed. Filtering for Anchor showed only its 30 block and 27 HP saved. Clearing the filter restored all seven rows.
- **Control run.** A separate v0.1.1 run with Lantern and Bag of Preparation from the start, without Tungsten Rod or Happy Flower, recorded six extra cards, three energy, 11 healing and 27 HP saved.

### Five turns with normal enemy moves

In a separate v0.1.2 fight the Shrinker Beetle opened with its non-damaging Shrink move. Anchor's 10 block expired and earned zero HP saved. Orichalcum added 6 block on three later turns and enemy attacks consumed all 18. The enemy lost 9 HP to Bronze Scales and the remaining 31 to Strikes. Burning Blood healed the hero from 71 to 77. Happy Flower supplied 1 energy on turn three. The fight and run panels both showed 28 block gained and 18 HP saved.

### Scope

These were controlled single-player tests. A full campaign, co-op, additional resolutions, every relic interaction and compatibility with other mods remain unverified. The sandboxed game logged certificate, task and shutdown resource warnings. An initial fresh-profile trial hit a tutorial error and was excluded. The reported runs used tutorials off and completed without combat exceptions.

## Automated checks

- Compilation against the installed game, GodotSharp and bundled Harmony: passed.
- Core tests passed **167 assertions across 12 scenarios**, including the two-row hover limit, all ten metrics in the details view, owner isolation, immutable tooltip reads, new acquisitions and tiny fractional values. The [55-case checklist](EDGE_CASES.md) maps expected behavior to the test files.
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

The installer writes only the mod DLL and manifest. The managed smoke tests use temporary files, test doubles and process-local patches. They do not open user saves.

The [build and test commands](README.md#build-and-verify) run the core and managed checks. The separate in-game test setup is described above.
