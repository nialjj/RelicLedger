# 55 Relic Ledger edge cases

Each row gives the expected result and links to its test. All 55 expectations passed in v0.1.1 on the installed v0.115.0 beta libraries. The managed tests use controlled inputs. They exercise the accounting and game hooks without playing a graphical run.

- **C** covers fight totals, inventory, block and snapshot rules.
- **A** covers attribution precision, including 18,755 power-stack states.
- **M** exercises patched game methods and asynchronous source tracking.
- **E** exercises effect observers with controlled draw results and damage inputs. The named relic cases inject their modifier changes, so they check the arithmetic independently of obtaining and playing those relics.
- **S** simulates saving and continuing in a temporary directory.

## Damage and modifiers

| # | Case | Expected result | Test |
| ---: | --- | --- | --- |
| 1 | Overkill | A 100-damage hit on a 20-HP enemy earns 20 direct damage. | [M](Tests/IntegrationSmoke.cs) |
| 2 | Preview or dry run | Previewing a hit changes neither HP nor relic totals. | [M](Tests/IntegrationSmoke.cs) |
| 3 | Fully blocked attack | A hit absorbed in full earns zero bonus HP damage. | [E](Tests/EffectCases.cs) |
| 4 | Two hits on the same target | A blocked first hit does not consume the second hit’s credit. | [E](Tests/EffectCases.cs) |
| 5 | Redirects to the same enemy | Two 3-damage portions against 4 HP share a single 4-HP ceiling. | [E](Tests/EffectCases.cs) |
| 6 | Out-of-order targets | Resolving an ally hit before an earlier enemy hit keeps both calculations separate. | [E](Tests/EffectCases.cs) |
| 7 | Self-damage | Losing allied HP earns no enemy damage. | [E](Tests/EffectCases.cs) |
| 8 | Strength and a relic multiplier | A 6-point attack with +1 then ×2 credits 1 and 7 to the two relics. | [C](Tests/Program.cs) |
| 9 | An unrelated multiplier | An outside ×2 scales a known +3 bonus to 6. | [C](Tests/Program.cs) |
| 10 | Damage drops to zero | Old bonus shares disappear even when another bonus is added afterward. | [A](Tests/AttributionCases.cs) |
| 11 | Four fractional shares | A 1:1:1:10 split capped at 11 cannot exceed 11 when added back together. | [A](Tests/AttributionCases.cs) |
| 12 | The Boot’s minimum damage | Raising 2 damage to 5 against 4 remaining HP earns 2 extra. Applying the same result twice adds nothing more. | [E](Tests/EffectCases.cs) |
| 13 | Paper Phrog and Vulnerable | Raising the multiplier from 1.50 to 1.75 on 12 damage earns 3. | [E](Tests/EffectCases.cs) |
| 14 | Paper Krane and Weak | Lowering the multiplier from 0.75 to 0.60 on 20 damage earns 3 reduced. | [E](Tests/EffectCases.cs) |

## Block, healing and energy

| # | Case | Expected result | Test |
| ---: | --- | --- | --- |
| 15 | Incoming damage multiplier | A relic halving 10 incoming damage earns 5 reduced, separately from absorbed block. | [E](Tests/EffectCases.cs) |
| 16 | Repeated HP-loss calculations | Two calculations followed by one applied result earn one reduction. | [M](Tests/IntegrationSmoke.cs) |
| 17 | Card block before relic block | With 5 card block and 8 relic block, a 3-point hit earns zero HP saved. | [C](Tests/Program.cs) |
| 18 | A hit crosses block sources | The next 6-point hit spends 2 remaining card block and credits 4 saved. | [C](Tests/Program.cs) |
| 19 | Dexterity on one block grant | For 7 base + 1 bonus, the eighth point absorbed is the one credited to the relic. | [M](Tests/IntegrationSmoke.cs) |
| 20 | Block expires | Unused block stays in Block gained and earns zero HP saved. | [C](Tests/Program.cs) |
| 21 | Partial removal | Block stripped without a hit earns no credit and cannot absorb a later hit. | [C](Tests/Program.cs) |
| 22 | Unobserved block on resume | Reconciliation fills the gap once and leaves those extra points unassigned. | [C](Tests/Program.cs) |
| 23 | Two owners shield the same ally | A hit spending 5 from consecutive grants of 3 and 4 credits the owners 3 and 2. | [C](Tests/Program.cs) |
| 24 | Different targets | Block on one creature cannot absorb a hit on another. | [C](Tests/Program.cs) |
| 25 | Overhealing | A heal of 100 at 5/10 HP records 5. | [M](Tests/IntegrationSmoke.cs) |
| 26 | Full health or enemy healing | Neither healing an already full ally nor healing an enemy increases Heal. | [E](Tests/EffectCases.cs) |
| 27 | Energy cap | With room for 1 energy, two grants of 4 earn just 1 total. | [E](Tests/EffectCases.cs) |

## Draw and hand limits

| # | Case | Expected result | Test |
| ---: | --- | --- | --- |
| 28 | Innate opening cards | Six eligible Innates establish a baseline of six. Drawing seven credits one extra. | [E](Tests/EffectCases.cs) |
| 29 | Later hands | The same draw on turn two uses the ordinary baseline of five and credits two. | [E](Tests/EffectCases.cs) |
| 30 | A power fills the last slot | Five base cards plus one non-relic bonus leave zero relic credit if only six arrive. | [E](Tests/EffectCases.cs) |
| 31 | Partial hand room | With that same baseline, drawing seven credits one of two requested relic cards. | [E](Tests/EffectCases.cs) |
| 32 | Two relics compete for one slot | Bonuses of +2 and +1 split the single extra card two-thirds and one-third. | [E](Tests/EffectCases.cs) |
| 33 | Repeated draw command | The next draw cannot reuse the previous hand’s bonus allocation. | [E](Tests/EffectCases.cs) |
| 34 | Draw prevention | A draw returning no cards earns zero. | [E](Tests/EffectCases.cs) |
| 35 | Draw penalty | A −2 penalty reduces five base draws to three, so two relic draws can still earn credit. | [E](Tests/EffectCases.cs) |
| 36 | Direct draw falls short | Only the number of cards actually returned counts. | [E](Tests/EffectCases.cs) |
| 37 | Faulted or canceled draw | The original error or cancellation reaches the game and no draw credit is awarded. | [E](Tests/EffectCases.cs) |
| 38 | A draw finishes after reload | A pending draw cannot post to a replacement ledger, even with the same fight ID. | [E](Tests/EffectCases.cs) |

## Powers and relic ownership

| # | Case | Expected result | Test |
| ---: | --- | --- | --- |
| 39 | Delayed effect | An exclusively relic-owned power retains its source across an asynchronous wait. | [M](Tests/IntegrationSmoke.cs) |
| 40 | Mixed delayed damage | An outside stack prevents assigning the entire delayed effect to one relic. | [M](Tests/IntegrationSmoke.cs) |
| 41 | Mixed additive stacks | Two known stacks out of eight earn 3 of a 12-point benefit. Unknown stacks keep their share. | [C](Tests/Program.cs) |
| 42 | A power decays from three stacks to one | Rounding preserves sole ownership through successive removals. | [A](Tests/AttributionCases.cs) |
| 43 | A removed power returns | Dropping to zero clears the old source before reapplication. | [C](Tests/Program.cs) |
| 44 | A debuff crosses zero | Only stacks above zero can count as a new positive grant. | [C](Tests/Program.cs) |
| 45 | Two players own the same relic | The two owners keep separate fight and run rows. | [C](Tests/Program.cs) |
| 46 | Duplicate registration or translated name | A stable owner and relic ID preserve one row and the original totals. | [C](Tests/Program.cs) |
| 47 | A relic leaves the inventory | Its history remains in the run, while later fights omit the removed relic. | [C](Tests/Program.cs) |

## Fights, checkpoints and recovery

| # | Case | Expected result | Test |
| ---: | --- | --- | --- |
| 48 | Repeated encounters | Identical encounter names on different floors stay separate. Duplicate starts are ignored. | [C](Tests/Program.cs) |
| 49 | Late combat-end notification | A previous room’s event cannot close the current fight. | [S](Tests/CheckpointCases.cs) |
| 50 | Mid-fight reload | Remaining block, earlier HP saved and cards drawn survive one save and restore without duplication. | [C](Tests/Program.cs) |
| 51 | Victory and reward screen | Victory healing stays with the fight. Reward-screen effects count toward the run only. | [C](Tests/Program.cs) |
| 52 | Retry in the same game process | The reload-counter write cannot capture an abandoned attempt. The previous checkpoint wins. | [S](Tests/CheckpointCases.cs) |
| 53 | Pending, failed or canceled save | Only a successful write advances the checkpoint, using the statistics at the start of the save. | [S](Tests/CheckpointCases.cs) |
| 54 | Wrong run or replay | Verify start time, seed and player IDs independent of roster order. Replay statistics stay separate. | [S](Tests/CheckpointCases.cs) |
| 55 | Corrupted checkpoint | Malformed JSON, duplicate IDs, missing owners and invalid block sources cannot replace live statistics with invalid data. | [C](Tests/Program.cs), [S](Tests/CheckpointCases.cs) |

## What remains to check in the game

The [in-game tests](VALIDATION.md) cover a 1280×720 viewport and single-player search, combat, totals and retries. Other resolutions, co-op player selection and interactions with other mods remain unverified. Co-op guests depend on the host for game saves. A guest reconnect may lose earlier live totals.

See [build and test instructions](README.md#build-and-verify) and [validation notes](VALIDATION.md).
