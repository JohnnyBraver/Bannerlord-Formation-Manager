# Formation profiles

Formation Manager 0.6 introduces named global profiles and requires Troop Classifier 0.3 or newer. The cleanup/profile-management tools remain deferred.

## Party screen

The toolbar above the player's roster shows the working profile, an asterisk for local changes, and **Profiles**, **Save**, and **Save as** controls. Existing troop and role editors edit this campaign's configuration. Pending row-editor drafts survive closing the screen and restarting the game; saving a complete profile includes them.

A new campaign starts **Blank** with no saved troop assignments or splits. Editing those creates an unnamed campaign profile, which must receive a name when saved to the library.

Loading another profile reviews uncovered troop types and unavailable/invalid rules. Troops handled by an explicit plan or an applicable custom weapon/role rule do not produce missing-assignment warnings. Troops that are merely absent from the party are not a conflict.

Replacing a modified configuration shows changes relative to the profile snapshot last loaded, including pending drafts. Save and load, Discard and load, and Cancel are separate actions. Save as is available when saving back to a named profile.

Overwriting a named profile updates the global library. Clean campaigns using it automatically adopt the newest revision on their next activation or deployment; campaigns with local edits retain those edits and show **Updated profile available**. The overwrite confirmation has a **Don't show again** option matched by **Show save warnings** in MCM. This preference never disables the unsaved-configuration replacement review.

Party profiles contain troop assignments and splits, role splits, and saved inactive plans. Edit campaign-wide formation rules under **Mod Options**. Use MCM presets to switch between sets of rules. Older Party profiles with embedded rules offer a **Formation rules from …** preset in MCM. Interface preferences, advanced-editor autosave, managed-slider locks, the master enable switch, and overwrite-warning preferences are global.

Profile dialogs use a separate input-focus layer and suppress the Party screen's shortcut polling while open. Escape closes the dialog without closing the Party screen. Informational rows are not selectable. The toolbar has its own space below the composition statistics, and long names have a full-name tooltip.

Load previews separate blocking errors from inactive rules, unavailable troop definitions, and troops using default placement. Only blocking errors disable loading. Saved-rule summaries remain visible with an empty party. Identical saves do not create new revisions or ask for overwrite confirmation; Save as with a new name still creates a separate profile.

## Deployment and reinforcements

The OOB **Profiles** control applies assignments and splits to the current battle and its reinforcements only. The battle uses the current campaign's formation rules. **Undo** restores the actual previous deployment, including troop membership and formation orders where the native API supports restoration.

When Bannerlord gives the player native full general/OOB command, the mod can manage regular troops across the commanded army, regardless of clan. When the player is an army follower or sergeant, deployment, reinforcement routing, and mid-battle reassignment remain native. The mod never grants ownership or changes the player's command role. The previous allied-class opt-in settings are retired.

Native OOB sliders can still move arbitrary troops. At battle start, the mod observes the resulting distribution: changed troop/role groups use those proportions for incoming reinforcements, while untouched groups retain their profile's targets and weights. These observations are temporary and are not converted into saved profile rules.

## Persistence and migration

The library and campaign working copies live in `Documents\Mount and Blade II Bannerlord\Configs\FormationManager\profiles-v1.json`, with atomic replacement and a `.bak` backup. No custom data is added to game saves. Working edits are coalesced between campaign ticks and flushed when leaving the party screen, saving, or ending the campaign.

Campaigns use Bannerlord's persisted campaign ID, so succession does not require saving a profile again. Legacy placeholder IDs use external save-slot aliases; successful saves carry the association to newly observed save slots. Loading an older game save uses the campaign's latest external formation configuration, not a historical snapshot.

Existing per-character JSON files are imported once as **Imported …** profiles using the current formation settings where older files lack them. Originals are retained, and profiles are not automatically assigned to campaigns. Invalid libraries are reported and preserved instead of being reset or overwritten.

## Verification status

Automated tests exercise persistence, shared revisions, dirty baselines, drafts, migration, validation, coverage reports, and temporary reinforcement proportions. `scripts/check-profile-ui.ps1 -ExerciseWorkflow` checks the new bindings against the compiled view models, insertion targets against the installed native prefabs, and save/load dialog transitions using isolated fixture storage.

In-game acceptance remains necessary: inspect the toolbar and dialogs at different UI scales; verify Save/Discard/Cancel and overwrite preferences; apply and undo profiles in mixed formations; test incoming reinforcements; and compare follower/sergeant allocation against native behavior in mixed-clan armies. Offline binding checks do not establish rendered layout or native battle behavior.

For modal input acceptance, type letters associated with Party shortcuts in the profile-name field and verify that troop counts, filters, selection, and roster order do not change. Test Enter, Escape, mouse blocking, repeated open/close, and shortcut restoration after closing. Check the focused caret, long names, compact empty dialogs, and lists both shorter and longer than the available height.
