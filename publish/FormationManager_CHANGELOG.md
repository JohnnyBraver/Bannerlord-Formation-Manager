# Changelog - Formation Manager

## [v0.7.2] - 2026-12-23

- Native, SandBoxCore and Sandbox remain required without fixed game version pins. Other dependency minimums are unchanged.
- This GitHub-only maintenance release uses the shared Bannerlord build and packaging tools. No gameplay changes are intended.

## [v0.7.1] - 2026-12-20

### Added

- In Custom Battle, commanders of field armies can now apply saved profiles during deployment without changing campaign assignments. Choose **Blank** to clear profile assignments while keeping Mod Options defaults, or **Undo** to restore the previous deployment.

### Fixed

- Removed a deployment override that could cause Naval Custom Battles to crash during setup. Bannerlord and NavalDLC now handle deployment model selection.
- Fixed a crash during Custom Battle deployment when Formation Manager tried to read the player's campaign party.
- Switching profiles could leave an unassigned commander alone in a formation with a 0/0 troop slider. The commander now joins a formation of the same troop class when one is available. Assigned captains and hero troops keep their existing assignments.
- The profile toolbar now stays hidden in sieges, naval battles, and other unsupported missions. The full-command requirement message appears only in supported battles.

## [v0.7.0] - 2026-12-12

### Added

- Bannerlord localization support for Party, Order of Battle, profile dialogs, and Mod Options. Translators can use the included English strings to build independent language packs that depend on Formation Manager.
- Supports Troop Classifier v0.4.0. Slinger, Mounted Crossbowman, and Mounted Slinger have their own Mod Options formation defaults and Party role plans.

### Changed

- The hero's Party panel shows the active campaign profile and its actions in a dedicated section above role formation plans.
- Party profile and formation editors use matching action buttons and consistent Roman numeral formation selectors.

### Fixed

- Order of Battle shows **Unnamed profile** when a campaign has applied formation edits without a named library profile.
- Order of Battle uses Bannerlord's physical classes for formation cards and counts, including sling-equipped troops.
- Opening an empty formation card preserves the troops in locked formations. Reset reapplies the active battle profile.
- Troop allocation sliders update the selected troop's preview as you drag and defer profile updates until slider input pauses, reducing stutter.

## [v0.6.1] - 2026-12-11

### Added

- **Prefer Lowest-Tier Banner Bearers** is on by default under MCM → Deployment. During deployment, Bannerlord gives the lowest-tier eligible soldier in each formation priority when choosing a banner bearer. Turn the setting off to use Bannerlord's usual selection.

### Fixed

- Foot and mounted archers carrying their formation's banner stay with their formation when they run out of ammo. Automatic mount and dismount reassignment also skips current banner bearers, including troops who pick up their formation's dropped banner.

## [v0.6.0] - 2026-12-05

### Added

- Expand your player hero in the Party screen to manage named formation profiles alongside role plans. Profiles contain troop assignments, simple and advanced splits, and role splits.
- Share profiles with clipboard codes. Import creates a new library entry, and deleting a saved profile preserves the working assignments and drafts of campaigns that used it.
- Review a profile in a scrollable preview before loading. The review shows saved assignments, notices, and troop types using default placement. The library also offers a read-only view of the current campaign.
- Apply a profile in Order of Battle for the current battle and its reinforcements. Applying a profile respects the managed-slider lock setting. Undo restores the previous deployment and slider locks. Manual deployment changes guide where matching reinforcements arrive.
- The profile library lives outside game saves. Older per-character assignments appear as imported profiles and can be reviewed before loading.
- **Lancers** are available in Party role plans and MCM defaults. Mounted melee troops with a couchable polearm can get their own formation. Lancers default to formation III and can be assigned to formations I–VIII.
- Battle logs trace reinforcement arrivals, mounts and dismounts, casualties, and ranged ammo depletion by agent ID.

### Changed

- MCM groups settings under General, Deployment, Mid-Battle Reassignment, Formation Plan Editor, and Profiles. Version 0.6 starts with fresh install-wide MCM settings. Saved troop assignments and formation plans remain available. Older formation rules can still be loaded from **Formation rules from …** MCM presets.
- Formation management requires Bannerlord's full general command in regular field battles. This includes regular allied troops in the army you command. Army followers and sergeants use native formation handling. The allied troop opt-ins have been retired.
- Mount-change and out-of-ammo reassignment have independent switches. Mount changes use equipment-based role defaults by default. The basic horse archer formation also serves as the remount fallback.
- Player-issued Dismount orders keep riders in their formation while the order is active. Mount and ammo reassignment stop for the rest of the battle when the player character goes down. Reinforcements still follow the active battle profile.
- The existing role editor uses native formation highlights and fixed **Save roles**, **Clear**, and **Restore** controls. **Apply Troop and Role Plan Edits Automatically** covers role plans and advanced troop plans.
- The advanced troop editor keeps **Save**, **Clear**, and **Restore** in fixed positions. Save can apply a preview directly. With automatic application off, Clear stages the removal and Restore can recover the active plan. Turning off advanced plans suspends their use until the setting is re-enabled.
- Requires the updated Troop Classifier v0.3.0 build with Lancer support. Profile reviews check all possible equipment roles when individual battle equipment classification is enabled.

### Fixed

- Fixed reinforcement placement and mid-battle reassignment being skipped after Bannerlord removed its deployment handler at the start of combat. The regular field battle whitelist also excludes the derived siege handler.
- Fixed integer overflow when allocating troops proportionally with very large formation targets.

## [v0.5.3] - 2026-10-16

### Added
- **Troop Classifier v0.2.0 Roles**: Formation Manager now recognizes and exposes the Spear Infantry and Mounted Skirmisher roles introduced by the shared classifier.
- **Custom-Plan Reinforcement Target Filling**: Reinforcements now fill the largest remaining target deficit for their troop type before following the plan's weights. The decision uses current active formation counts, so casualties and manual formation moves are reflected.

### Changed
- **Centralized Role Integration**: Role lists, configured formation lookup, OOB card-family mapping, and role-plan refresh notifications now use one consumer-side role catalog.
- **Consistent Assignment Priority**: Advanced per-troop plans take precedence over simple per-troop assignments, which take precedence over role splits and role defaults.
- **Spawned-Kit OOB Classification**: When spawned-equipment classification is enabled, OOB card families and class counts reflect each agent's actual kit while formation placement continues to follow the troop plan.

### Fixed
- **Deployment Selection Stability**: Mid-battle reassignment callbacks are ignored during deployment so empty target formations cannot cancel OOB selection.

## [v0.5.2] - 2026-07-17

### Added
- **Default/Split Role Assignments**: Role defaults can now be switched into split mode and assigned to any selected combination of formations, with troops divided evenly across those formations.
- **Role Plan Save, Clear, and Restore**: Role-based split plans now use the same draft and recovery workflow as advanced formation plans.

### Changed
- **Party Selection Performance**: Selection refreshes now update only the previous and current troop rows, with role-plan bindings refreshed only for the hero row.

## [v0.5.1] - 2026-07-14

### Changed
- **Troop Classifier v0.1.1**: Requires the updated classifier for reliable crafted-javelin skirmishers and sling-equipped archer roles.

## [v0.5.0] - 2026-07-14

### Added
- **Light Infantry Formation**: Configure a separate default slot for unshielded, non-specialist foot melee troops alongside the renamed **Shield Infantry Formation** setting.
- **Spawned Equipment Classification Toggle**: Role defaults use the shared classifier's spawned-equipment result by default. Turn it off to use standard troop equipment-set classification, preserving the pre-v0.5 behaviour.
- **Troop Classifier Dependency**: Formation Manager now uses the shared **Troop Classifier** module, establishing one role vocabulary and one set of weapon rules for compatible mods.

### Changed
- **Settings Reorganization**: Settings now follow the battle setup flow: general controls, role defaults, multi-formation splits, mid-battle reassignment, then allied troop control. Out-of-ammo backline reassignment is now enabled by default.

## [v0.4.1] - 2026-07-14

### Added
- **Managed OOB Slider Lock**: Optionally lock Bannerlord's native OOB weight sliders for cards seeded by Formation Manager. Enabled by default; turn it off to rebalance those cards manually.
- **Opt-In Allied Troop Control**: Allied infantry, ranged troops, cavalry, and horse archers are no longer placed in your formations by default. Each class can be enabled separately in the new **Allied Troop Control (Opt-In)** MCM section.

### Changed
- **Clear Pre-Battle and Mid-Battle Boundaries**: OOB uses a complete deployment plan for exact troop placement, while the optional mid-battle system remains limited to mount-state and out-of-ammo reactions. Both respect the same regular-troop eligibility rules.
- **Hero Boundaries**: Formation Manager no longer shows assignment controls for heroes or changes their formation. Bannerlord keeps manual captain and elite-formation placement intact.

### Fixed
- **Correct OOB Card Classes**: An OOB card class determined from the actual agents assigned to it is no longer overwritten by a broader roster fallback. This prevents modded infantry formations from being changed into cavalry cards.
- **Target-Only Surplus Splits**: Advanced plans with targets but no weights now use their target ratio for surplus troops instead of silently favouring a fallback formation.
- **Clean Empty OOB Cards**: Empty Formation Manager slots are cleared again after Bannerlord's native deployment pass, so they cannot retain or recreate stale native card types.

## [v0.4.0] - 2026-07-11

### Added
- **Advanced Formation Plans**: Create a saved per-troop plan across all eight formations, with direct **Target** counts and **Weight** values for surplus troops.
- **Expanded Party Editor**: Open a troop row to view its eight OOB-style formation cards, predicted assignment, target, and weight. Inactive formations can be added directly from the editor.
- **Draft, Save, Restore, and Autosave Controls**: Advanced changes remain a draft until saved by default. Clear and Restore are staged actions, and optional autosave commits every advanced edit immediately.
- **Advanced Plan Toggle**: Disable advanced plans from MCM to hide their editor and place active plans in a recoverable archive.
- **Native Mixed OOB Cards**: Supports Bannerlord's compatible infantry+ranged and cavalry+horse-archer formation cards.

### Changed
- **Precise OOB Placement**: Saved formation plans reapply exact troop-stack placements after Bannerlord completes its native class-pool setup, preserving configured splits instead of substituting other troops of the same class.
- **Simple-to-Advanced Baseline**: Until an advanced plan is saved, the editor follows the troop's current simple one/two-formation assignment. A saved advanced plan takes ownership and replaces the simple row controls with an `A` indicator.
- **Short-Stack Policy**: Custom plans can prioritize weights in under-strength stacks, or use the default one-per-active-formation distribution before weighted surplus.

## [v0.3.0] - 2026-07-10

### Added
- **Editable Order of Battle Defaults**: Your saved troop and role assignments now seed the OOB screen without locking it. Change card types and use the native weight controls for the battle at hand.
- **Troop Role Defaults**: Configure formation slots for frontline, shock, pike, skirmisher, archer, crossbow, cavalry, and horse-archer roles. The feature is enabled by default and can be turned off in MCM.
- **Two-Formation Stack Splits**: Party-screen troop badges now include an optional second slot, letting one troop stack start split across two formations.

### Changed
- **Clearer Role Settings**: Renamed the MCM section to “Troop Role Defaults” and placed its enable toggle at the top.

### Fixed
- **Balanced Odd Splits**: Multiple odd-numbered stacks assigned to the same pair of formations now share remainder troops between both sides instead of always favouring the first formation.
- **Correct OOB Card Types**: Role-based card typing now ignores the player character, so a mounted main hero cannot turn a shock-infantry formation into a cavalry card.
- **OOB Choice Preservation**: Periodic reassignment no longer pulls troops back to defaults after deployment; it only performs the optional out-of-ammo backline check.

## [v0.2.1] - 2026-07-05

### Changed
- **Regular Battle Whitelist**: Limited Formation Manager's custom assignment logic to regular battle missions with the vanilla battle deployment handler. Siege, naval, and unknown mission types now stay on vanilla formation behavior.

### Fixed
- **DLC-Safe Mission Guard**: Removed direct naval mission property checks so the mod does not require DLC-only mission APIs while deciding whether to run custom formation logic.

## [v0.2.0] - 2026-07-04

### Added
- **Mid-Battle Reassignment Controls**: Added a master MCM toggle plus configurable Infantry, Archer, Cavalry, Backline, and Mounted Backline formation slots. The default layout keeps infantry in I, archers in II, cavalry in III, and reserves VIII for optional backline use.
- **Mounted Archer State Handling**: Mounted archers now resolve across mounted/foot and ammo/no-ammo states. With ammo they route to cavalry while mounted and archers while dismounted; out-of-ammo backline routing is available as an explicit opt-in.
- **Bannerlord API Inspection Tools**: Added local build and Bannerlord API inspection wrappers so mission hooks and game symbols can be verified without relying on constrained PowerShell reflection.

### Changed
- **Mission Reassignment Model**: Replaced the narrow mount/dismount patch with a mission behavior that reacts immediately to mount-state changes and periodically audits active player troops for state drift.
- **Out-of-Ammo Backline Default**: Backline movement is disabled by default. Players who want depleted ranged troops pulled out of combat can enable the separate backline toggle.

### Fixed
- **Naval Battle Safety**: Formation Manager now detects naval and naval raid missions and leaves mission formation behavior to vanilla systems, avoiding custom assignment logic in battles the mod cannot safely validate locally.
- **Build Scratch Hygiene**: Added repository ignore rules and wrappers to keep local dotnet/MSBuild scratch files out of the working tree.
