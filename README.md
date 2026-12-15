# Relic Ledger

A local Slay the Spire 2 mod built against **public beta v0.115.0** (the installed December 10, 2026 build). Press **F8**, or click **Relic stats**, to compare each relic's current fight, previous fights, and whole-run totals.

## Install

1. Close Slay the Spire 2.
2. Extract `RelicLedger-v0.1.0.zip`.
3. Copy the extracted `RelicLedger` folder into your game's `mods` folder. It must contain `RelicLedger.dll` and `mod_manifest.json` directly.
4. Launch the game, enable **Relic Ledger** in the Modding screen, and restart if prompted.
5. Start or continue a run and press **F8**.

On this computer the destination is:

```text
D:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2\mods\RelicLedger\
```

Alternatively, double-click `Install.cmd`. The installer discovers Steam libraries and copies only this mod's DLL and manifest. From PowerShell, run `.\Install.ps1 -GamePath "...\Slay the Spire 2"` for a custom location. No BaseLib, Godot editor, asset pack, or network connection is required to use the compiled release.

## What it shows

| Metric | Meaning |
| --- | --- |
| Damage | Enemy HP actually removed by direct relic effects; overkill and enemy block are excluded. |
| Bonus dmg | Allocated extra HP damage from relic modifiers and relic-granted additive powers, including Strength. Damage is credited in game hook order; later owned multipliers receive their new marginal damage. Mixed additive power stacks are split proportionally. Rounding, caps and overkill scale the allocation. |
| Draw | Cards actually returned by the game's draw command. Extra opening/turn draw is capped by how many cards were drawn beyond the surviving base draw. Multiple relic draw bonuses share any shortfall proportionally. |
| Heal | HP actually restored, excluding overhealing. Victory healing remains in the fight that earned it. |
| Block | Block actually gained from direct relic effects and observed relic/power block modifiers. |
| HP saved | Relic-attributed block consumed by damage. Block is consumed in the order it was gained; card block participates as an unattributed source. Expired or removed block earns no credit. |
| Reduced | HP-loss reduction at observed relic modifier stages. Only the final applied damage calculation counts. This is separate from block absorbed. |
| Energy | Energy actually gained directly from relic effects. |
| Triggers | Relic flashes. A flash can occur without a measurable benefit. |
| Powers | Positive power stacks granted by a relic. |

Every owned relic has a row, including relics with no measured effect. Choose **Whole run** or a specific fight, filter by player in co-op, or search by relic name. Whole-run totals also include observed effects between fights. Duplicate copies of the same relic type are grouped for each owner.

## Attribution limits

These are observational statistics, not a simulation of the run without a relic. HP saved uses an explicit FIFO block allocation; it is not an exact counterfactual survival calculation. Bonus damage is an ordered allocation of interacting modifiers. Columns represent different views of contribution and should not all be added into one score.

Relic-created powers can deal delayed damage when the entire power instance has one known relic source. Mixed-source delayed power damage is left unassigned; additive Strength/Dexterity contributions can still be split by stack share. Energy capacity, card-cost discounts, card upgrades, extra potion slots, shop savings, RNG changes, future value of cards drawn, orb attribution, and other indirect effects are not converted into guessed damage or HP saved. Unsupported effects remain unmeasured. Only effectful callbacks found in the installed game's assembly receive source scopes; other mods' custom callbacks are not automatically covered.

Enabling the mod halfway through a run cannot reconstruct earlier effects. This version displays the current/last run in its own panel; archived runs are saved as JSON and are not integrated into the game's Run History screen.

## Saves and reports

The mod writes separate files under:

```text
%APPDATA%\SlayTheSpire2\mod_configs\RelicLedger\
  reports\<run-id>.json       live totals and every fight
  checkpoints\<run-id>.json   statistics matching a successful game save
  metadata.json
```

The actual root follows Godot's `user://` directory. Reports are saved at turn/room/fight/run boundaries and by **Save report**. Continuing a run restores its checkpoint, so retrying a fight after quitting does not keep statistics from the abandoned attempt. A saved finished-combat reward screen closes the fight in the checkpoint. The mod does not alter the game's save schema or combat results.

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

Validation includes core accounting/persistence tests, source propagation through async callbacks, all selected Harmony patch targets against the installed beta, and managed game-method smoke checks. A live graphical playthrough has not been performed. Future beta updates may require changes; only v0.115.0 is targeted here.

Reference interfaces were checked against the local game assembly, [Alchyr's StS2 template](https://github.com/Alchyr/ModTemplate-StS2), [Stat The Relics](https://github.com/Lei-Tin/StatTheRelics), and [Damage Charts](https://github.com/brian-gates/sts2-damage-charts). This project is independently implemented.
