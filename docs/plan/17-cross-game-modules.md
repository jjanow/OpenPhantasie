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

**Thrown rocks** (II's Toss Rock) take HP only (user, 2026-12-22: as the originals do): II, which has them, has no injuries, and
III, which has injuries, has no thrown weapon.

## 4. Aim (`p3.aim`)

- AIM is added to the order menu: always the first rank, no rank question (III, a Thief too). It needs an attack percentage
  (`@250`) of 150 or more, the user's value for the manual's "high enough" (D3-013), else the member THRUSTs.
- One swing with the chance and the damage of one ATTACK swing: half the attack percentage (D3-013), and ATTACK's damage
  term, because III gives Aim and Attack the same damage modifier (0; Thrust +1, Slash -1) and I's / II's formula spaces its
  orders the same way (`action * 100 / 67`, in tenths). Rank and injury terms are added as for any blow.
- The hit location comes from III's Aim row (head 40 %, torso 17 %); a tall monster keeps row 4, as in III.
- Only the location sets Aim apart, so it needs injury: switching Aim on switches injury on, switching injury off switches
  Aim off, and a save that has Aim without injury loads without it.

## 5. Bows (`p3.bows`)

III's twenty bows, their slot, the Fire Bow skill and the Fire Bow order (`bows.md`) in I and II. Data:
`GameData/shared/bows.json` (`BowTables`); code: `BowsModule.cs`, `GameSession.Bows.cs`. Off, nothing is drawn, stocked, shown
or saved (`BowsOffGoldenTests`: shops, treasure, creation and training hashed on the commit before the module). User,
2026-12-22: bows drop as random loot, are sold in shops, and the best may be fixed finds. "III" below is III's rule unchanged,
"ours" a rule III has no answer for.

| Part | Rule | From |
|---|---|---|
| Points, requirement | 1–20 points; STR + DEX of at least 2 · points − 2 (0–38) | III |
| Item ids | 201–220 = 200 + points, above the games' 181 and below the byte limit. The item count stays 181, so no shifted treasure turns into a bow | ours |
| Names | our own (TWIG BOW … STAR BOW) | ours |
| Price | value factor of I's / II's first plain weapon with the same points, from 16 points on the first magic one; bought and sold by the games' own formulas | ours |
| Slot | worn beside the hand weapon; best gear, buying, the inventory, Distribute, Use item and the sheet know it | III |
| Start | nobody starts with a bow (III's kit gives one); the first cost 1 GP | ours |
| Order | FIRE BOW: one shot at any rank (the menu asks when there are two), a random living monster there | III; III has two ranks |
| Chance | Fire Bow skill − half the monster's defence, at least 1 %. I's / II's melee takes the whole defence off | III |
| Damage | 1 … 2 · points + 4, no armor taken off | III |
| Party ranks | no effect either way | III |
| Injury | III's bow row for the location (head 69 %, torso 11 %), a tall monster row 4; an Out or Down target as in section 3, a sleeping one gives no bonus | III; sleep as section 3 |
| Can't shoot | no bow, Down, or an arm or leg Broken or Gone: THRUST at rank 1, tested again when the turn comes. A useless right arm is PARRY first (section 3) | III |
| Skill seed | 2 · level + 4 · DEX + STR + 10, Thief + 30, Elf + 15 | III |
| Skill | start: seed − 49; each level gained: now / 2 + seed − 49 with the new level's seed; 1–250 | III's formula |
| When it grows | by itself at every level gained, never down, as I's / II's own skills. In III it is one of the picks | ours |
| Newcomers | someone without the skill (a transfer, an original save) gets the start value at their level | ours |

II's Toss Rock stays beside it. II with every module on has ten orders: the tenth is key 0.

**Armories.** I's and II's restock lists hold weapons up to 15 points (HALBERD, SWORD +6) and none better, so bows of 1–15
points are sold and 16–20 never. A town's first stock: for each weapon it stocks, as many of the bow with the same points
(up to 8 points). On each arrival, after the games' own churn: 2 wipes of a random bow of 1–15, then 2 bows of `1 + i` points
set to 1, `i` drawn up to the party's average level as I draws its list position. I makes 18 wipes over 120 ids and 4 draws of
which 40 % are weapons, so a bow comes and goes about as often as a weapon. The draw is on points, not on the list itself:
at level 15, the last a member can train to, I's draw only gets about 15 entries deep, whose best weapon has 8 points
(11 in 1 of 4,096 draws), and the bows of 9–15 points would in practice never be sold. PHANTASIA, whose list is all zeros,
sells none. The stock is `TownState.BowStock`, beside the original's 181 slots.

**Monster treasure.** When a monster's treasure, after its shift roll, is a melee weapon of at most 18 points, it is the bow
with the same points in 2 of 37 cases (5.4 %): of the 37 weapons in III's monster treasure lists two are bows (43 and 46;
III has no shift roll). Nothing else is replaced, script finds neither. God weapons do drop in I (Zeus carries the GOD MACE),
but nothing above 18 points is replaced, so the two best bows are never random loot.

**Fixed finds.** The two best bows each lie once in I and once in II beside an item that a dungeon script gives (op 6), asked
right after it with the same KEEP IT?. The original finds are unchanged.

| Game | Bow | Where | Beside |
|---|---|---|---|
| I | TITAN BOW (19) | DNG8 (25,25), event `0xf2`, "a nice suit of magical armor" | RING ML+2 |
| I | STAR BOW (20) | DNG9, the Black Knights' fortress, (30,23), event `0xdf`, "many gems", TAKE THEM | DIAMOND C |
| II | TITAN BOW (19) | DNG6 (5,19), event `0xea`, the large barrel | RUBY |
| II | STAR BOW (20) | DNG7 (13,24), event `0xe7`, the scroll with a gem | DIAMOND |

II's last dungeon, DNG8, gives no items. "Once per save": a bow that was kept is not offered again, by any party of the save
(`takenBowFinds`); one refused, or lost to a full sack, still lies there when the dungeon gives its items again. Reset the
game starts the world over, and with it these finds.

**Saves and other games.** Remaster saves keep the bows, the skill, the Armories' bows and the finds taken. The export to an
original save (only I has one, DOS's) leaves bows and skill out and says so in its notes. I ↔ II: the originals drop every item and start
the character over at level 0; the worn bow, not carried spares, comes along when the target save has the module, with the
skill, as the other skills do. Without the module both go. Into III: III's own kit and skill.

**Balance.** Average damage per round, computed from the formulas above and I's own (`combat-resolution.md`), against a hand
weapon of the same points. Thief STR 12 DEX 17, Fighter STR 17 DEX 12, human; monsters are the averages of I's table by level
(defence / armor −30 / 2, −2 / 2, −3 / 3, 34 / 5). Blows: the best of THRUST, ATTACK and SLASH; overkill is not counted.

| Class | Level | Points | Attack skill | Fire Bow | Bow hits | Hand weapon | Bow | Bow / weapon |
|---|---|---|---|---|---|---|---|---|
| Thief | 1 | 4 | 40 | 73 | 88 % | 2.3 | 5.7 | 2.5 |
| Thief | 5 | 8 | 92 | 153 | 100 % | 6.0 | 10.5 | 1.8 |
| Thief | 10 | 13 | 119 | 177 | 100 % | 10.4 | 15.5 | 1.5 |
| Thief | 15 | 18 | 144 | 197 | 100 % | 11.4 | 20.5 | 1.8 |
| Fighter | 1 | 4 | 65 | 28 | 43 % | 3.1 | 2.8 | 0.9 |
| Fighter | 5 | 8 | 160 | 66 | 67 % | 8.4 | 7.0 | 0.8 |
| Fighter | 10 | 13 | 219 | 87 | 88 % | 14.5 | 13.6 | 0.9 |
| Fighter | 15 | 18 | 255 | 107 | 90 % | 15.7 | 18.4 | 1.2 |

For a Fighter a bow is a sidegrade that reaches every rank. For a Thief it is clearly the better weapon, 1.5 to 2.5 times the
blade, and a Thief with a bow does 7–31 % more than a Fighter's best blows from level 5 on (1.8 times at level 1). III's
numbers are kept: that is a strong archer, not a broken one, but it makes Thieves the best damage dealers of a party without
spells.
