# Validation

Tested on Slay the Spire 2 public beta **v0.115.0**, commit `5b7e59a8`, Steam build `27301894`.

## In-game results

### Ledger and Escape in v0.8.0

In an isolated beta client at 1280×720, the saved nine-fight Defect report from v0.7.0 opened without conversion. The main view showed four contributing relics. Lost Coffer had no measured effect and was omitted. Cracked Core showed 134 orb damage and 47 passives. Expanding it revealed 9 Lightning orbs. The fifth chart bar selected fight 5. The best damage link opened fight 9 on floor 17 with 33 damage for that fight and 134 for the run. We also checked the shop view, effect selector, a matching search, and an empty search.

In live combat, Escape closed the ledger with and without search focus. The encounter dropdown and the ledger closed together on Escape. The next Escape opened the game's pause menu. Opening the ledger from the pause menu and closing it with Escape left the game paused. These checks used keyboard and mouse. Controller navigation was not tested.

### Character mechanics in v0.7.0

A standard solo Defect run at Ascension 0 on seed `SPIRE512` ended in defeat on floor 17. A separate offline test mod picked legal paths and played from the hand at normal energy costs with accelerated animations. It never granted relics or removed enemies. The following measurements came from the game's channel and passive signals and direct enemy HP changes. We matched them against the individual fights, the cumulative F8 totals after each victory and the final report. Three finishing hits had no corresponding damage-history entry. The enemy HP events still recorded the actual losses.

| Floor | Encounter | Cracked Core passives | Enemy HP removed | Strength granted | Plating granted |
| ---: | --- | ---: | ---: | ---: | ---: |
| 2 | Seapunk | 5 | 14 | 0 | 0 |
| 3 | Toadpoles | 4 | 10 | 0 | 0 |
| 4 | Sludge Spinner | 3 | 9 | 0 | 0 |
| 7 | Haunted Ship | 6 | 18 | 1 | 0 |
| 8 | Punch Construct | 4 | 10 | 1 | 0 |
| 12 | Skulking Colony | 5 | 15 | 1 | 4 |
| 14 | Many Corpse Slugs | 5 | 15 | 1 | 4 |
| 15 | Fossil Stalker | 4 | 10 | 1 | 4 |
| 17 | Lagavulin Matriarch | 11 | 33 | 1 | 4 |
| | **Run** | **47** | **134** | **6** | **16** |

Cracked Core channeled one Lightning per fight. The highest damage and passive count both came from the boss fight. Vajra accounted for 36.17 extra damage across 40 HP losses while owned. Gorget supplied 40 block and saved 22 HP. Bag of Preparation added 6 draws. The ledger recorded 150 gold spent on Vajra.

#### Controlled character checks

Separate offline fixtures used the real beta client, starting relics, scripted relic grants and controlled encounters. Each ended by abandonment to check the saved result. Only the Defect campaign above used ordinary progression in this version.

| Character | Observed result |
| --- | --- |
| Defect | Each of two fights produced 13 damage from Cracked Core, 13 from Symbiotic Virus and 4 from the Gold-Plated Cables repeat. Data Disk gave 1 Focus and Runic Capacitor gave 3 slots each fight. A separately channeled Frost orb gave 6 block without crediting a relic. |
| Fool | In both fights a Strike left all 6 Aim intact. Foolish Shot consumed all 6. Song Bow's totals were 12 Aim granted, 12 spent and 12 bonus damage. Exercise Mat gave 12 Stretch. Twine triggered on two dislodges for 8 block. |
| Regent | Divine Right granted 3 Stars. Fencing Manual forged 10 on the Sovereign Blade. |
| Necrobinder | Bound Phylactery gave Osty 1 HP. The ledger recorded no player healing. |
| Silent | Ninja Scroll created 3 Shivs. Bag of Marbles applied 1 Vulnerable. Ring of the Snake added 2 draws. |
| Ironclad | Vajra gave 1 Strength and Gorget gave 4 Plating. |

We checked inventory hover and inspection for Cracked Core and Song Bow, followed the report's best-fight links, and reopened the Fool and Regent reports after restarting. One early five-character fixture crashed in the game's input settings code while rebuilding the main menu. We repeated the tests in shorter sessions. The cause of that crash is unconfirmed. These cases do not establish coverage of every relic combination or multiplayer setup.

### A complete run on v0.6.0

On December 18, 2026, the Ironclad played a standard solo run at Ascension 0 on seed `SPIRE512`. The run ended in defeat against the Knowledge Demon on floor 33. A separate offline test mod chose legal destinations on the generated map, played cards from the hand at their actual energy cost, chose rewards and used the game's normal enemy turns. It sped up animations. No test commands granted relics, removed enemies or chose the outcome.

The game recorded 16 fights over 97 turns. A separate observer recorded native HP and block changes, power stacks, actual draws, wallet changes and relic flashes. We compared those observations with each fight, the cumulative F8 table after every victory, the final tables and the post-run summary. Reopening the archive and selecting the best bonus damage fight led to the Knowledge Demon.

| Floor | Encounter | Bonus damage | Relic block | HP saved | HP healed | Extra cards |
| ---: | --- | ---: | ---: | ---: | ---: | ---: |
| 2 | Seapunk | 0 | 0 | 0 | 1 | 0 |
| 3 | Toadpoles | 0 | 0 | 0 | 4 | 0 |
| 4 | Sludge Spinner | 0 | 0 | 0 | 6 | 0 |
| 7 | Haunted Ship | 6.61 | 0 | 0 | 3 | 0 |
| 8 | Punch Construct | 5.62 | 0 | 0 | 5 | 0 |
| 12 | Skulking Colony | 6.99 | 10 | 6 | 6 | 0 |
| 14 | Many Corpse Slugs | 5.77 | 7 | 0 | 6 | 2 |
| 15 | Fossil Stalker | 3.95 | 7 | 0 | 0 | 2 |
| 17 | Lagavulin Matriarch | 11.58 | 10 | 6 | 6 | 2 |
| 19 | Exoskeletons | 7.6 | 10 | 4 | 1 | 2 |
| 20 | Bowlbugs | 6.15 | 7 | 7 | 6 | 2 |
| 21 | Ovicopter | 9.59 | 13 | 8.5 | 6 | 2 |
| 25 | An Automaton Pair | 11.36 | 12.8 | 4.13 | 6 | 2 |
| 30 | Bowlbug Swarm | 9.85 | 10 | 3 | 6 | 2 |
| 31 | Spiny Toad | 8.2 | 11.71 | 3 | 6 | 2 |
| 33 | Knowledge Demon | 18.31 | 14.14 | 3.93 | 0 | 2 |
| | **All fights** | **111.58** | **112.66** | **45.56** | **68** | **20** |
| | **Whole run** | **111.58** | **112.66** | **45.56** | **83** | **20** |

Totals use unrounded values. Rounding each fight first can change the displayed sum by a hundredth.

- **Gorget and Stone Armor.** Four fights exposed lost credit in v0.5.0 when both sources supplied Plating. We verified v0.6.0 by reconstructing each grant with the relic's share of the active stacks and spending block in gain order. Gorget accounted for 45.56 HP saved out of 112.66 block. Expired block received no HP credit.
- **Regal Pillow.** On floor 32, resting healed 39 HP, from 28 to 67. The rest site supplied 24 and the relic supplied 15. Those 15 belong only to the whole run. Burning Blood restored the other 68. The report showed 83 of 105 potential HP restored and 22 overheal.
- **Vajra.** The game charged 150 gold. The observer calculated bonus damage from actual enemy HP loss and the relic's share of each attack, including weak, vulnerable and lethal hits. No profit was assigned to combat benefits.
- **Validation scope.** The initial map driver skipped the Act 2 Ancient. That trial is excluded. The corrected run checked all 32 selected destinations against the map's travelable points, included both Ancients and matched the game's history. All 2,148 native event checks and 154 history checks passed. We also checked 5,272 individual table values, including zeros and totals.

### Earlier test setup

On December 17, 2026, an offline test profile ran the actual Windows game with a 1280×720 viewport. The test loaded a copy of the installed v0.1.1 DLL and then the v0.1.2 release candidate. A separate test mod drove the game commands, read game state directly and captured the F8 table. The test mod is excluded from the release.

### Run reports and efficiency in v0.5.0

An isolated Windows client ran the Ironclad with seed `LEDGER42`. The test drove the game's victory, defeat and abandonment paths in separate sessions. It triggered the endings deliberately to check the report without playing a full campaign.

| Measurement | Two fights, victory | Three fights, defeat |
| --- | ---: | ---: |
| Anchor block absorbed | 17 of 20 (85%) | 17 of 30 (56.7%) |
| Unused block | 3 | 13 |
| Burning Blood healing | 5 of 12 (41.7%) | 5 of 12 (41.7%) |
| Overhealing | 7 | 7 |
| Bag of Preparation draws | 4 | 6 |
| Bronze Scales damage | 9 | 9 |
| Vajra bonus damage | 3 | 3 |
| Net gold | 483 | 480 |

The last fight counted in the defeat report. Membership Card cost 189 at checkout and saved 121 across three later purchases. Its inspection panel and the report showed 64% paid back and a balance of −68. The test switched the sort order of **Paid back** twice and followed the damage highlight to the Fuzzy Wurm Crawler on floor 3, where Bronze Scales dealt 6.

The client reopened a previous victory from the defeat screen after a restart. Abandoning a run created a distinct **Abandoned** result. Ordinary checkpoints and replays did not create reports. The release DLL and manifest matched the tested files and Steam installation by SHA-256.

### Gold in v0.4.0

Two controlled offline sessions exercised real wallet changes, a combat, and checkout in the game's merchant room. In the final session all **116 gold values** for 17 run rows and 12 fight rows agreed between the expected results, the live F8 table and the saved JSON report. The first session used Membership Card alone. The second stacked it with The Courier.

| Purchase | Before relics | With Membership Card | Paid with both | Membership Card saved | The Courier saved |
| --- | ---: | ---: | ---: | ---: | ---: |
| Card already on sale | 39 | 19 | 15 | 20 | 4 |
| Potion | 51 | 25 | 20 | 26 | 5 |
| Regular card | 149 | 74 | 59 | 75 | 15 |
| **Total** | **239** | **118** | **94** | **121** | **24** |

The game rejected a fourth purchase with an empty wallet. Neither that attempt nor 25 rounds of price checks earned savings. Hover and the inspection menu showed Membership Card's 121 saved. The Courier showed 24.

- The fight gained 12 gold from Maw Bank and spent 3 on Seal of Gold. Its net stayed at 9 after the shop visit.
- Amethyst Aubergine's reward added 0 when generated and 15 when claimed after combat.
- Signet Ring and Bowler Hat split a wallet increase of 1,110 into 888 and 222. A separate ordinary 20-gold award gave Bowler Hat 5. Ectoplasm blocked a later modified award of 25. Bowler Hat received no extra credit on the blocked award.
- Old Coin and Golden Pearl paid 300 and 150. Silken Tress removed the 106 then in the wallet. The run recorded 1,604 gained, 145 saved and 134 lost for a net benefit of 1,615.

Managed checks also cover canceled and stale transactions, restocking, stacked rounding, price increases, partial debits, theft and recovery, nested wallet changes, zero net gold and loading older checkpoints.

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

These were single-player tests. The completed run ended in Act 2. A natural Act 3 victory, co-op, every relic interaction and compatibility with other mods remain unverified. The sandboxed game logged certificate, task and shutdown resource warnings. An initial fresh-profile trial hit a tutorial error and was excluded. The reported runs used tutorials off and completed without combat exceptions.

## Automated checks

- Compilation against the installed game, GodotSharp and bundled Harmony: passed.
- Core tests passed **401 assertions across 20 scenarios**, including shared Plating, weighted efficiency, purchase payback, report leaders, the two-row hover limit, owner isolation, immutable tooltip reads, new acquisitions and tiny fractional values. The [55-case checklist](EDGE_CASES.md) maps expected behavior to the test files.
- The managed character tests cover Aim mixed with ordinary sources, unspent stacks, orb ownership and rechanneling, extra passives, full-queue evictions, Forge with multiple blades, Stars, generated Shivs and Osty summons. The ledger tests also cover round-tripping all 33 new measurements, missing fields from older reports and fight selection by owner.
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
