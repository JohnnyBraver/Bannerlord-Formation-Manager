# Testing and inspection

From this checkout, the parent environment builds Troop Classifier and
Formation Manager in Release. Restore runs by default. Pass `-NoRestore`
for subsequent runs. Only the deployment command installs files. Preview
the installation in PowerShell 7.3+ and omit `-WhatIf` to install both modules.

```powershell
../scripts/build.ps1 -Repository .
../scripts/test.ps1 -Repository .
../scripts/deploy.ps1 -Repository . -WhatIf
```

For a standalone build, keep Bannerlord-Troop-Classifier beside this checkout.
Set `$env:BannerlordGameRoot` to the installation directory, then run the following.

```powershell
dotnet build FormationManager/FormationManager.csproj -c Release
dotnet test tests/FormationManager.Tests/FormationManager.Tests.csproj -c Release
```

## Release tooling

From this repository in PowerShell 7.3+, run the shared
[environment scripts](https://github.com/JohnnyBraver/Bannerlord-Dev-Environment#check-tag-and-package-a-module).
Packaging builds the classifier dependency and Formation Manager without deploying.

```powershell
../scripts/check-version-bump.ps1 -Repository . -BaseRef origin/main
../scripts/package.ps1 -Repository . -OutputDirectory ../.tmp/packages
```

## Profile tests and UI contracts

Run the automated allocator and profile reliability suite with `../scripts/test.ps1 -Repository .`. The .NET test host requires local process communication; run outside a restrictive sandbox if it cannot connect.

After building, run `& .\scripts\check-profile-ui.ps1 -ExerciseWorkflow` to check compiled view-model bindings, the two native screen insertion targets, the shared dialog, and the classifier coverage API. It also exercises the real compiled dialog's dirty review, Cancel, Discard/load, Save as, overwrite warning, warning toggle, and Save/load continuation against isolated fixture storage under `.tmp`. Omit the switch for structural checks only. See [profiles.md](profiles.md) for behavior and the remaining in-game acceptance checklist.

The UI check also rewrites the installed native Party screen's method instructions in memory and verifies every shortcut input read is guarded, without patching or running the game. It checks the modal-only dialog placement, actual inner scrollbar target, distinct informational/selection rows, roster-offset targets, and no-op save continuation. It does not verify native focus behavior or rendered layout; those require the in-game modal-input checklist in `profiles.md`.

## Inspect Bannerlord APIs

Run these commands from the workspace root, one directory above this repository. The [environment template](https://github.com/JohnnyBraver/Bannerlord-Dev-Environment) provides the scripts. The shared inspector is optional for standalone Formation Manager builds and tests.

```powershell
.\scripts\inspect-bannerlord.ps1 -Type TaleWorlds.MountAndBlade.Mission -Member OnAgentDismount
.\scripts\inspect-bannerlord.ps1 -Type TaleWorlds.Core.FormationClass -List
.\scripts\inspect-bannerlord.ps1 -Type TaleWorlds.MountAndBlade.Formation -Member RidingOrder
```

Set `BANNERLORD_GAME_BIN` to point at another install if needed.

## Party-screen UI performance

### 2026-07-17 role-plan editor A/B test

The original role-plan editor was injected into every `PartyTroopTuple`, even
though only the player hero could reveal it. `IsVisible="false"` hides a
Gauntlet widget but does not stop its construction. The static editor therefore
created 84 buttons, 104 text widgets, and 238 bindings for *every* troop row.

In the July A/B build, the `PartyTroopTupleRolePlanEditor` prefab patch was
compiled out with `ROLE_PLAN_EDITOR` undefined, and role-plan binding refreshes
were disabled. In a party with 23 live row mixins, the in-mod selection handler
recorded 24 samples with a 15.69–34.33 ms range and an 18.85 ms average. The
player reported the corresponding UI response as nearly instant.

The timer writes lines such as the following to
`Documents\Mount and Blade II Bannerlord\Configs\FormationManager\log.txt`:

```text
[PartySelectionTiming] row=main_hero mixins=23 roleEditorEnabled=False handlerMs=16.29
```

The timer measures Formation Manager's handler only, not Bannerlord's complete
frame time. The A/B result still establishes that the hidden role-editor widget
tree was the dominant perceived cost.

The second half of the A/B test re-enabled the same prefab and binding refresh
path. With the same 23 live row mixins, 12 samples measured 1016.16–1040.61 ms
with a 1023.71 ms average. This is roughly 54 times the disabled-panel handler
average and matches the player-visible one-second stall. The problem is not
role allocation logic: it is the static widget tree and the binding notifications
sent to that tree for every troop row.

The current editor is visible on the selected hero row, and selection changes
refresh the previous and current rows. The shared troop-row prefab still contains
the role widgets. The historical measurements above do not establish current
roster performance.


## Mid-battle event logs

Open `Documents\Mount and Blade II Bannerlord\Configs\FormationManager\log.txt` and search for `[BattleEvent]`. Agent and mount IDs are local to the current mission. Use them to match a reinforcement or a dismount to later events for the same troop. Move entries include the same troop agent ID and use the formation numbers shown in game.

- **Reinforcement** records the troop's arrival before Formation Manager chooses its slot.
- **Mount** and **Dismount** record the rider and mount. Dismount also records whether the player's Dismount order is active.
- **Mount Killed**, **Troop Killed**, and their **Unconscious** equivalents distinguish the casualty. When the engine provides it, the log includes the attacker and whether the hit was a missile.
- **Player Killed** or **Player Unconscious** marks when automatic mount and ammo checks stop for the rest of the battle. Reinforcement placement can still appear after that entry.
- **Out of ammo** appears once when a tracked ranged troop runs out of usable ranged ammunition. The scan runs every three seconds. Recovering ammunition allows a later depletion to be logged again.
