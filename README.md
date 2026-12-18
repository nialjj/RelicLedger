# Relic Ledger

Relic Ledger **v0.8.0** tracks relic effects in Slay the Spire 2 **public beta v0.115.0**. Hover for highlights, click for details or press **F8** for sortable statistics, shop payback and a post-run report.

[Download v0.8.0](https://github.com/nialjj/RelicLedger/raw/refs/heads/main/RelicLedger-v0.8.0.zip) · [55 tested edge cases](EDGE_CASES.md) · [In-game results](VALIDATION.md)

## Reading the ledger

Press **F8** to open the ledger and **Esc** or **F8** to close it. Choose **Whole run** or an encounter. The list shows only relics that contributed in that selection. For example, Gorget shows HP saved and block granted. Icon flashes, generic stack counts and empty cells stay out of the table. You can still inspect an owned relic in the game for the full counters.

- **Relics** shows the main effect first. Click a relic name with a small arrow to see its additional effects.
- **All effects** lists the total of each measured outcome for the current selection. Choose one to rank just its contributors. Click **Highest first** to reverse the order.
- **By fight** appears once you have multiple fights. Each bar shows that row's main effect in one encounter, oldest first. Each row uses its own scale. Hover to see the number or click a bar to open the fight. Values earned between fights stay in the run total.
- **Efficiency & shop** shows block and healing use, prices paid and progress toward breaking even where applicable.

## Character mechanics

Open **F8 → Mechanics** to see which relics contributed to your character's abilities. Pick a fight or **Whole run**. The tab appears when a relic contributes a tracked effect. The numbers count contributions over time. For example, a Data Disk that grants 1 Focus in each of two fights shows 2 for the run.

| Character | Relic contributions |
| --- | --- |
| Defect | Focus gained and lost, orb slots, channels by type, passive triggers, evocations, orb damage, block and energy |
| Fool | Aim gained and spent, Stretch and arrow dislodges that triggered Twine |
| Regent | Stars gained and Forge added to the Sovereign Blade |
| Necrobinder | HP from relic summons of Osty and Doom applied |
| Silent | Shivs created and Poison applied |
| Ironclad and shared effects | Strength, Dexterity, Vigor, Plating, Thorns, Weak, Vulnerable, Artifact and Intangible |

The ledger follows the relic, even when another character acquires it. A Lightning orb keeps its source when it triggers later. Cracked Core gets its ordinary passive and evoke. Gold-Plated Cables gets only the extra passive, and Emotion Chip gets the passive it forces. Orb damage, block and energy are already included in the **Relics** totals. Focus is recorded separately. The ledger doesn't guess how much extra damage came from Focus or Infused Core.

Song Bow shows Aim even before you fire. Only Aim consumed by an eligible attack counts as spent. When a card and a relic grant Aim together, the relic receives its share of the expenditure. Unused Aim at the end of combat earns no spending credit. Twine's block and HP saved remain in the regular stats.

Old reports still open. Character totals begin with effects observed on v0.7.0 or later.

## Post-run report

When a run ends, click **Run report** or press **F8**. You can also open the report during a run. Each row pairs the total with the leading relic and the fight where that effect mattered most. Select a fight name to open its breakdown. Only completed fights with a positive result qualify. Ties go to the earliest encounter.

Use the run picker to revisit the 12 most recent results, including after a restart. Switch to **Relics**, **Mechanics** or **Efficiency & shop** to inspect that run or a single fight. Use the player filter to see just one player's contributions.

### Efficiency and shop payback

- **Block used** divides the block actually consumed by the block granted. During combat, unused block can still absorb damage.
- **Shared Plating** splits each grant by stack ownership. If Gorget supplied half the Plating, it earns half of the resulting block and half of the damage absorbed by that grant. This can produce fractional HP saved.
- **Regal Pillow** counts only the extra healing from a rest. If resting normally heals 24 HP and you are missing 30, Regal Pillow gets credit for 6 HP and records 9 overheal.
- **Healing used** divides actual healing by the amount offered before the HP cap. If Burning Blood offers 6 HP and restores 2, it shows 4 overheal and 33.3% used. The report uses totals across all offers, so small and large heals have the right weights.
- **Price paid** is the checkout amount after any discounts. **Paid back** compares a purchased gold-producing relic's net gold with its price. **After cost** subtracts that price. A Membership Card bought for 189 gold that saves 121 has paid back 64% and still needs 68 to break even. Relics with no measured gold return mechanic show only the price.

Purchase prices are separate from the existing net gold metric. Multiple copies of a relic share the owner's totals, including any earnings from earlier copies. The report cannot assign a gold value to combat benefits.

## Reading relic stats

**Hover over an owned relic** for one or two live stats below the original description. Anchor shows HP saved and block gained. Vajra shows bonus damage, Bronze Scales shows damage, and Bag of Preparation shows cards drawn. A flash or power count appears on hover only if there is no more useful outcome to show.

**Click the relic** to open the game's inspection menu. The panel on the left lists all the effects recorded for that relic, including flashes and applied power stacks where available. Use the arrows to switch relics. The original description and keyword tips stay visible.

**Fight** and **Run** compare the current encounter with the whole run. Between encounters the first column changes to **Last fight**. Relics acquired afterward have no column for that fight. **No tracked effects yet** means the ledger has no measurements for that relic. All views use the same per-player records and retain the previous save format.

## Install

1. Close Slay the Spire 2.
2. Extract `RelicLedger-v0.8.0.zip`.
3. Double-click `Install.cmd` in the extracted folder. For a manual install, copy `RelicLedger.dll` and `mod_manifest.json` into `Slay the Spire 2\mods\RelicLedger\`.
4. Launch the game, enable **Relic Ledger** in the Modding screen, and restart if prompted.
5. Start or continue a run. Hover over an owned relic, click it, or press **F8**. Press **Esc** to close the ledger.

The installer discovers Steam libraries and copies only this mod's DLL and manifest. From PowerShell, run `.\Install.ps1 -GamePath "...\Slay the Spire 2"` for a custom location. No BaseLib, Godot editor, asset pack, or network connection is required to use the compiled release.

## What it shows

| Metric | Meaning |
| --- | --- |
| Damage | Enemy HP actually removed by direct relic effects; overkill and enemy block are excluded. |
| Bonus dmg | Allocated extra HP damage from relic modifiers and relic-granted additive powers, including Strength. Damage is credited in game hook order; later owned multipliers receive their new marginal damage. Mixed additive power stacks are split proportionally. Rounding, caps and overkill scale the allocation. |
| Draw | Cards actually returned by the game's draw command. The baseline includes non-relic bonuses, draw penalties and the opening Innate minimum. Relics share any remaining extra draws in proportion to their bonuses. |
| Heal | HP actually restored, excluding overhealing. Victory healing remains in the fight that earned it. |
| Block | Block actually gained from direct relic effects and observed relic/power block modifiers. |
| HP saved | Relic block consumed by damage, in gain order. Base block is spent before bonus block from the same grant. Expired or removed block earns no credit. |
| Reduced | Incoming damage removed by observed multipliers and HP-loss modifiers. Only applied results count. This can include damage that would have been blocked. |
| Energy | Energy actually gained directly from relic effects. |
| Flashes | Number of times the relic flashed. Some relics apply their effects silently. |
| Powers | Positive power stacks granted by a relic. |
| Gold gained | Actual relic payouts and extra coins awarded by Bowler Hat. |
| Gold saved | Shop discounts on completed purchases, measured from the price after any ordinary sale. |
| Gold lost | Costs such as Seal of Gold and Silken Tress, plus income denied by Ectoplasm. |
| Net gold | Gold gained + gold saved − gold lost. This measures relic benefit and can be negative. |

Every owned relic has a row, including relics with no measured effect. Choose **Whole run** or a specific fight, filter by player in co-op, or search by relic name. Whole-run totals also include observed effects between fights. Duplicate copies of the same relic type are grouped for each owner.

## Gold accounting

Hover over Membership Card or The Courier to see the gold it saved. Click to see the net benefit. If both discount a 51-gold potion, Membership Card can bring the price to 25 and The Courier to 20. They earn 26 and 5 gold saved respectively. The game determines the order. Repeat price checks, failed purchases and regular spending add nothing.

Only gold that reaches the wallet counts as gained. When Bowler Hat boosts a relic payout, the original relic gets its base amount and the hat gets the extra coins. If Ectoplasm stops the payment, it shows **Gold blocked** for the amount it rejected at its step in the calculation. This is included in **Gold lost** in F8. The prevented payment earns no gain.

Combat effects count toward the active fight and run. Purchases and rewards collected outside combat affect the run only. Amethyst Aubergine earns credit when you claim its separate reward. A reload that replaces the pending reward object can lose that attribution. Older checkpoints load with zero gold measurements, and tracking starts when this version is enabled.

## Attribution limits

The ledger measures observed effects. HP saved uses first-in, first-out block allocation. It cannot tell whether the player would have died without a relic. Direct damage and bonus damage can describe the same hit. Read the two values separately.

The Boot gets credit for the extra HP removed after block. Paper Phrog and Paper Krane get credit for their change to Vulnerable or Weak. The ordinary power effect stays with its own source.

Relic-created powers can deal delayed damage when the entire power instance has one known relic source. Mixed-source delayed power damage is left unassigned. Additive Strength and Dexterity contributions can still be split by stack share. Energy capacity, card-cost discounts, card upgrades, extra potion slots, RNG changes, future value of cards drawn, and other indirect effects are not converted into guessed damage or HP saved. Unsupported effects remain unmeasured. Only effectful callbacks found in the installed game's assembly receive source scopes. Other mods' custom callbacks are not automatically covered.

Enabling the mod halfway through a run cannot reconstruct earlier effects. Old checkpoints keep their healing totals. Healing efficiency uses only the offers and corresponding restored HP measured since v0.5.0. Earlier purchases and pre-update finished runs cannot be reconstructed. Existing archives retain their original numbers.

## Saves and reports

The mod writes separate files under:

```text
%APPDATA%\SlayTheSpire2\mod_configs\RelicLedger\
  reports\<run-id>.json       live totals and every fight
  checkpoints\<run-id>.json   statistics matching a successful game save
  finished\<run-id>.json      outcome, character, seed and final statistics
  metadata.json
```

The actual root follows Godot's `user://` directory. Reports are saved at turn/room/fight/run boundaries, after changes to relic gold totals and by **Save report**. Continuing a run restores its checkpoint, so retrying a fight after quitting does not keep statistics from the abandoned attempt. A saved finished-combat reward screen closes the fight in the checkpoint. The mod does not alter the game's save schema or combat results.

Replays use separate statistics. In co-op, guests can see live totals, but only the host writes game saves. A guest reconnect may lose earlier statistics.

**Upgrading from v0.1.0** preserves existing measurements. That version could count abandoned attempts when a fight was retried without closing the game. Versions 0.1.1 and later protect new checkpoints. Old totals can still include those attempts because the original reports lack enough detail to subtract them reliably.

Uninstall by closing the game and removing `mods\RelicLedger`. Reports remain available.

## Build and verify

The precompiled release is included. Source is included for updates. On Windows, with a .NET SDK supporting C# 11 installed:

```powershell
.\Build.ps1 -RunTests
# Custom game installation:
.\Build.ps1 -GamePath 'D:\Games\Slay the Spire 2' -RunTests
```

The script compiles against the game's own .NET 9 libraries and bundled Harmony, without downloading packages. Tests run using the game's bundled .NET runtime. It produces `dist\RelicLedger` and the release ZIP. Building does not install or change game files. `RelicLedger.csproj` is also provided for a .NET 9 SDK workflow.

Managed game integration checks can also be repeated without launching the game:

```powershell
.\Tests\IntegrationSmoke.ps1 -GamePath 'D:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2'
```

Validation includes core accounting and persistence tests, managed game-method checks, and controlled combat runs with the actual game and F8 panel. See [the results and remaining limits](VALIDATION.md). Future beta updates may require changes.

Reference interfaces were checked against the local game assembly, [Alchyr's StS2 template](https://github.com/Alchyr/ModTemplate-StS2), [Stat The Relics](https://github.com/Lei-Tin/StatTheRelics), and [Damage Charts](https://github.com/brian-gates/sts2-damage-charts). This project is independently implemented.
