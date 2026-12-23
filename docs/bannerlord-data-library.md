# Loadout data and tactical roles

## Current requirements

Formation Manager 0.7.2 requires Troop Classifier 0.4.0 or later.
Neither module requires Bannerlord Data Library (BDL) today.

## Proposed design

The December 2026 design separates read-only equipment facts in BDL from
tactical interpretation in Troop Classifier. The proposed 1.0.0 contracts
below describe future integration. Keep the libraries independently versioned
and retain Troop Classifier's existing module identity and Nexus listing.

The diagram shows planned dependencies. A consumer that calls BDL directly
would also declare it in its manifest.

```mermaid
graph TD
    FM[Formation Manager] --> TC[Troop Classifier]
    PM[Party Manager] --> TC
    TC --> BDL[Bannerlord Data Library]
    EM[Equipment Manager] --> BDL
    BDL --> BL[Bannerlord]
```

| Module | Owns | Example |
| --- | --- | --- |
| BDL | Game data, normalized equipment facts and their source | Two ordinary javelin stacks, a shield and a mace |
| Troop Classifier | Role definitions, precedence, category membership and representative role selection | Two javelin stacks qualify this foot soldier as a skirmisher |
| Formation Manager | Deployment classes, slots, profile rules and reactions to battle events | Send skirmishers to the player's chosen formation |
| Party Manager | Recruitment filters and prisoner priorities | Prefer mounted roles when retaining prisoners |
| Equipment Manager | Comparisons, scoring, restrictions and upgrade decisions | Decide whether a replacement fits the hero's build |

If reasonable consumers could disagree about an interpretation, expose the
underlying observations in BDL and put the decision in the relevant consumer.

### Why slingers matter

In the installed v1.5.7 single-player XML, all eight templates with sling
battle equipment declare `default_group="Infantry"`. Hidden Pawn and Hidden
Soldati each have slings in both battle kits. Looters carry them in only
four of fourteen. Counting non-civilian rosters in SandBoxCore's
`spnpccharacters.xml`, `spnpccharactertemplates.xml` and SandBox's
`bandits.xml` gives 32 sling kits across the eight templates.

For a looter who rolls a sling, BDL reports native Infantry and the equipped
sling. Troop Classifier assigns Slinger under Foot Ranged. Formation Manager
owns the choice of deployment class and slot. Its current defaults are
Infantry and slot 1 for foot slingers. Treat any change to those defaults as
a separate gameplay decision. [Role mapping](../FormationManager/Data/TroopRoleCatalog.cs)
and [settings](../FormationManager/Settings.cs).

## Proposed BDL 1.0.0 contract

The proposed entry points produce typed snapshots. Names below illustrate
the contract to validate against the game assemblies before release.

| Entry point | Information |
| --- | --- |
| `CharacterInfo.From(character)` | ID, level, tier, culture, hero status, native formation class and battle loadouts |
| `EquipmentInfo.From(equipment)` | Equipped items, shield and mount presence, weapon families, throwing stacks, compatible ammunition, armour and damage sets |
| `WeaponInfo.From(item)` | Primary usage and all usages, weapon class, handedness, attack modes, damage, reach, handling, speed and usage restrictions |
| `ArmorInfo.From(element)` | Armour contributions by body region, distinguishing base item values from modified values |
| `MountInfo.From(item)` | Mount type and available mount statistics |
| `AgentInfo.From(agent)` | Character, spawn equipment and a point-in-time reading of current equipment, mount and ammunition |

Preserve each battle variant, including kits sharing a role. A query for
shield **and** blunt melee must match both in the same kit. Report variant
coverage as a count or fraction. Spawn probabilities require verified weights
and mission selection rules. Keep the rolled spawn kit distinct from current
state. Refresh live observations after dismounts, weapon changes and ammo use.

Centralize alternate usages, generated item fallbacks, ordinary javelin versus
throwable polearm identification, and launcher/ammunition matching. Count
stacks once per equipped item even when it exposes several usages. Keep
inferred identifications distinguishable from known game values.

### Damage queries

Expose `MeleeDamageTypes` and `RangedDamageTypes` per loadout with combinable
Cut, Pierce and Blunt flags. Their union gives all known damage types.
Track completeness independently for each set.

- Include every supported damaging attack, including secondary weapons.
  A sword can contribute Cut on swing and Pierce on thrust.
- Evaluate throwing and melee usages independently. Resolve launcher damage
  with compatible ammunition in the same kit. A bow alone establishes bow
  possession. An unresolved projectile type makes the ranged result incomplete.
- Require a complete, nonempty set for an exclusive match. A known mace and
  an unidentified melee weapon establish some blunt damage, while a blunt-only
  filter must reject that kit.

Equipment Manager can inspect individual weapon usages. Formation rules can
query damage directly on the loadout without choosing a slot or predicting
which attack the AI will use.

## Troop Classifier 1.0.0 and migration

Replace the enum-only API in one coordinated migration. Return a classification
per loadout with a stable primary role ID and typed membership queries such as
`Is(Categories.Mounted)`. Start with the existing 15 roles. Maintain parent
membership as specializations appear. Unknown identifiers return false.
For campaign views preserve the existing majority vote and priority tie-break.
Keep the full variant list available for possible and guaranteed matches.

1. Extract shared inspection from Troop Classifier's `Inspect` and Equipment
   Manager's `EquipmentComparison.ToWeaponStats` and `ToArmorStats`. Check
   primary-usage comparisons and all-usage classification against existing
   results. Keep weapon scoring and tactical thresholds in their owners.
2. Migrate Formation Manager and Party Manager with the classifier release.
   Preserve saved role keys and explicit recruitment settings. Replace the
   prisoner scorer's six-role mounted check with category membership.
3. Verify a new mounted ranged specialization matches existing broad queries,
   same-role kits differ on blunt damage, and dismounting changes current
   state while the original kit remains available. Test mixed attack types,
   incompatible ammunition, unknown data and the sling-equipped looter.
4. For a later BDL minor release, review Settlement Automation Core's
   `TroopHelper.GetLeafTroops` for lazy, cycle-safe upgrade traversal. BDL can
   expose descendants and maximum tier. Troop Classifier can query reachable
   roles without introducing a dependency from BDL back to the classifier.

Use minor releases for additive queries, traits and compatible specializations.
Use patches for fixes that restore documented behavior. Removing public IDs,
changing established meanings or breaking existing callers requires a major
release. Apply these rules independently to each library.

## Existing alternatives

A December 2026 search of public Nexus Mods, GitHub and package documentation
found partial overlap. None of the reviewed projects documented a reusable
in-game API combining character variants, weapon usages, damage aggregation
and spawn versus current agent equipment.

| Project | Documented scope |
| --- | --- |
| [TaleWorlds WeaponComponentData](https://apidoc.bannerlord.com/v/1.4.8/class_tale_worlds_1_1_core_1_1_weapon_component_data.html) | Native per-usage data including swing and thrust damage types. Use as an input and verify against the installed version. |
| [ButterLib](https://butterlib.butr.link/index.html) | Shared mod infrastructure including dependency injection and save-system helpers. |
| [Expanded Template](https://github.com/JoeFwd/Bannerlord.ExpandedTemplate/blob/dev/docs/expanded-equipment-api.md) | XML equipment pools, randomization and mission-specific kits. Relevant when evaluating which variants can spawn. |
| [Bannerlord Data Tools](https://www.nexusmods.com/mountandblade2bannerlord/mods/4220) | Unity Editor tools for importing and editing module XML and linked assets. |
| [Equipment in Encyclopedia](https://www.nexusmods.com/mountandblade2bannerlord/mods/1815) | Displays troop and hero equipment and statistics in the encyclopedia. |

Build BDL around native game data. Reconsider reuse if a maintained runtime
library covers these queries and publishes compatible versioning guarantees.
