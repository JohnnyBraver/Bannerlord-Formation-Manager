# Profile UI/UX ideas

This note collects the issues and design directions discussed for the Party
Profiles flow and its load preview. The attached blank and imported-profile
screenshots are examples of the current UI, not requirements. The fixed dialog
size is acceptable for this PC-only mod; the main opportunity is to use its
content area more effectively.

## Issues observed

### Preview readability and hierarchy

- Preview text looks small and is separated by large vertical gaps. The content
  uses little of the available width.
- Center alignment works for a title, but makes grouped plan information hard
  to scan and prevents useful indentation or aligned values.
- The summary, section labels, import note, warnings, and troop details look
  like equivalent lines. In the current implementation, preview rows share a
  common text treatment and fixed row height.
- The Blank preview says there are no saved plans, then shows roster troops
  under default placement. It needs to distinguish an empty profile from
  roster entries that will rely on defaults.
- Imported-profile context is mixed in with plan content instead of being
  visually secondary.

### Meaning and effect of loading

- Loading Blank replaces the current profile-owned assignments and splits
  with an empty configuration. It is not additive. Pending plan and role drafts
  are also cleared by the load operation.
- The preview must make the clearing effect explicit. Suggested copy:
  “This Blank profile has no saved assignments or splits. Loading it clears
  your current profile assignments and splits.”
- Campaign Mod Options are outside the scope of the profile preview. Avoid
  describing unrelated settings as preserved; focus the preview on what the
  profile contains and what applying it changes.
- The Blank entry is built in and should not be deletable.

### Navigation and action placement

- The library, management, preview, and confirmation steps share a generic
  dialog/footer pattern even though their primary actions differ.
- Selecting a profile and then choosing Review is not self-explanatory unless
  the selected state and next action are clear.
- Copy, delete, and import live behind a separate Manage step. This adds
  navigation depth for management tasks.
- Back, Cancel, and the primary action need distinct, stable meanings. Back
  returns to the previous dialog step, Cancel closes the dialog, and the
  primary action reviews, loads, or applies according to the current step.
- Campaign and battle toolbars place and size Profiles differently. Their
  contexts differ, but the action should remain recognizable and predictable.

## Design directions

### Preview structure

Keep the dialog dimensions, left-align the preview content within a consistent
inset, and use spacing to separate groups instead of separating every row.
Give section headings, explanatory notes, warnings, and detail rows distinct
styles. Use a second aligned column for troop counts where useful.

Possible structure:

```text
Load “Blank”

OVERVIEW
No saved assignments or splits
Loading this profile clears your current assignments and splits.

DEFAULT PLACEMENT
Battania Skirmisher             100 troops
Imperial Elite Cataphract        100 troops
Imperial Trained Archer          240 troops
Sturgian Soldier                 160 troops

[Back]                         [Cancel] [Load profile]
```

For a non-blank profile, keep the same hierarchy: overview, any important
notices, then grouped saved assignments/splits and default-placement details.
Show imported-profile context as a quieter note. The profile list could also
show a short plan summary under each profile name, with revision information
visually secondary.

### Footer and navigation

Use a consistent footer order and placement: Back on the left, Cancel as the
dialog exit, and the highlighted primary action on the right. Use labels that
describe the step, such as Review, Load profile, or Apply to battle. Keep the
list-to-preview flow, but make the selection state and Review action obvious.

For management, consider a clear action area or menu for the selected named
profile. Keep copy-share-code, delete, and import there for now; do not expose
Delete for Blank. Any row-level actions should remain navigable with keyboard
and controller input.

Keep the Profiles toolbar action recognizable across Party and battle screens,
while respecting their different screen layouts.

## Future idea: partial profile loading

Add checkboxes in the preview so a player can choose which profile sections to
load, for example troop assignments/plans and role rules. This is an appealing
feature but should be a separate, deliberate piece of work because it needs
clear merge semantics and a trustworthy before/after preview.

An initial, easy-to-explain model would make each checked section a
replacement: checked sections take the profile's contents, including clearing
that section if the profile has none; unchecked sections stay as they are.
“Add only” merging is another possible model, but differs when IDs overlap or
the profile section is empty. Decide and label the behavior before building the
checkbox UI. This idea is also recorded in the [roadmap](roadmap.md#partial-profile-loading).

## Related discussion

The [Check NPC troop control chat](thread://01a23fc2-5d58-7e12-96e1-35a8a131fc5a?hostId=local)
also discussed protecting Blank from deletion and moving Back to the left,
with the main action on the right. See that conversation for its implementation
and verification details.
