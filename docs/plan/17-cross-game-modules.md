# III's combat rules as options in I and II (T5)

Scope: `09-trilogy.md` T5 "Cross-game modules". Each part of Phantasie III's combat is one feature module, off in every
preset, saved with the game's rules and locked for that save. III plays them in its own combat (`p3.combat-actions`), and IV
has its own injury, aim and battle rows, so the modules are offered in I and II only. With a module off the fight is I's / II's
as before, roll for roll (`CombatTraceGoldenTests`).

## 1. Rules for all of them

- III's decoded rule and data are used unchanged: `reverse-engineering/dos/phantasie3/logic-specs/`
  (`combat-actions-and-ranks.md`, `body-areas.md`, `bows.md`). Where III has a decided manual / DOS difference (D3-nnn), the
  manual side is used; the modules have no switches of their own.
- III's chances are percentages. I / II's party melee chance is one too (`roll < chance`). A monster's chance is DOS's metric,
  `roll * 6 < metric`, so 1 % is 6 units of it.
- I / II's own turn order, swings, damage and specials stay.

## 2. Party ranks (`p3.party-ranks`)

- A member's rank is Back 0, Middle 1 or Front 2; new and transferred characters start Front.
- `30 * (own rank - average rank)` percent (average = integer sum / party size, all members) is added to the member's melee
  chance and to a monster's melee chance against the member. Not to spells, breath or thrown rocks (III: "Being at the back
  does not affect spells or bows").
- CHANGE RANK is added to the order menu. As in III it is not an order: the member then picks one. The rank stays with the
  character and shows beside the order.

## 3. Body-part injury (`p3.body-part-injury`)

III's rules (`body-areas.md`) on I's / II's fights. Data: `GameData/shared/injury.json` (III's hit-location rows, tall and
limbless monsters of I and II). A character or monster gets a body with its first injury (`Character.BodyCondition`,
`Monster.Body`); without the module both stay null, and every rule below reads "no body" as I / II.

| Part | Rule | From |
|---|---|---|
| Which hits | melee both ways, a special's touch (ids 34 / 35) included; spells, breath, traps, scripts, swimming, lava: HP only | III section 2 "no injury" flag; III's dungeon damage has no injury step |
| Injury | size of the hit against the HP left (Gone / Broken / Injured), area by III's melee row, areas only get worse | III section 2 |
| Tall monsters | the first group's monster decides, row 4 for every hit on a monster | III section 1; who is tall: `09-trilogy.md` T5 |
| Status | Head / Torso Gone = dead at any HP, by the game's own death step (I's CON loss); Broken = Out; a leg Broken or Gone = Down | III section 3 |
| Order of lines | "takes n damage", the injury, "dies" | III's death step |
| Out | no turn, no order, no wake roll; SLEEP does not take, a stunning touch does | `combat-round.md` sections 3, 4 |
| Down | acts and casts, in a fight and outside one (III `0xdaef`, `0x8de1`); 40 % off its melee; monsters: the group's first living one decides, for the whole group | III `0xc03b`, `0xb64e` |
| Hitting an Out or Down target | double the chance, at most 95 % (D3-019 manual), after the rank term. A sleeping target keeps I's / II's chance | III section 3 |
| Right arm Broken or Gone | every order becomes PARRY (I's / II's roll); a blow or rock already ordered is lost, a cast goes ahead | III `0xb550`, `0xc03b`, `0xce66` |
| Casting outside a fight | not while Out or with the right arm Broken or Gone; any member's potion can still be drunk | III `0x8d8a`, manual; `0x8cc6` |
| Waking, fight start and end | status from the body | III `0x107b` |
| Healing I-IV, Healing Potion 1-10 | 1 / 2 / 3 / 6 cure points, most vital first (D3-014, D3-031 manual) | III section 4 |
| Town and wilderness inn | 1 Break or 2 Injuries (D3-015 manual); not for the dead | III section 4 |
| Raised (RESURRECTION, the Apple's #60, a defeat's fates) | whole body; HP, CON and chance stay I's / II's | III `0x18b6` |
| Out in town | can't train or learn spells | III `training.md` section 1 |
| Transfer to another game | whole body, status OK | III creates transferred characters whole |

Where III has no rule, Out and Down count as OK (`Character.BaseStatus`): loot shares, the Mystic, trap avoidance, script
status tests, a DOS / ST save's status word, victory. A Down member may disarm a trap (III bars Dead and Out only).

Screens: injury lines in the fight log, OUT / DOWN in the reports and on the sheet (fight health letters O and L, as D is
DEAD), hurt areas under the sheet's rows, III's letters (K S D U) on the rank list. Wording is the remaster's.

**Open (user):** may a thrown rock (II's Toss Rock) injure, and by which odds row? III has no thrown weapon, so rocks take HP
only `[?]`.

## 4. Aim (`p3.aim`)

- AIM is added to the order menu: always the first rank, no rank question (III, a Thief too). It needs an attack percentage
  (`@250`) of 150 or more, the user's value for the manual's "high enough" (D3-013), else the member THRUSTs.
- One swing with the chance and the damage of one ATTACK swing: half the attack percentage (D3-013), and ATTACK's damage
  term, because III gives Aim and Attack the same damage modifier (0; Thrust +1, Slash -1) and I's / II's formula spaces its
  orders the same way (`action * 100 / 67`, in tenths). Rank and injury terms are added as for any blow.
- The hit location comes from III's Aim row (head 40 %, torso 17 %); a tall monster keeps row 4, as in III.
- Only the location sets Aim apart, so it needs injury: switching Aim on switches injury on, switching injury off switches
  Aim off, and a save that has Aim without injury loads without it.
