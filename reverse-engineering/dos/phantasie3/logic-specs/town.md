# Phantasie III — town: bank, Trade / Distribute, saving (autosave), Mystic, Drop

Phase 09 T4 3c.6. Static unless marked live. Source of truth: the III manual (Bank PDF 5 / pr.5, Town Menu:
Other Options PDF 6 / pr.6–7, Save Game PDF 7 / pr.8, Starting and Ending PDF 13 / pr.21, Mystic PDF 6 / pr.7). Code:
DOS `MAIN.EXE` (addresses `../FORMAT.md` section 1; functions `../FUNCTIONS.md`). Tags: `[C]` code / data bytes, `[~]`
probable, `[?]` not decoded. Conflicts go to `DIFFERENCES-III.md`; not decided here.

## 1. Menus `[C]`

DOS III uses highlight-bar menus (DS `0x2c1e…0x2dfe`):

- **Town:** Guild, Bank, Armor(y), Mystic, Inn, Options, Exit.
- **Guild:** Learn Spells, Train Member, Add Member, New Member, Drop Member, Rename, Inspect, Purge.
- **Options** (root `town_other_options` `0x8348`): Cast Spell, Use Item, Show Party, Distribute, Load Game, Save Game,
  Quit Game, Sound, About.

There is **no Trade entry** and no Autosave entry anywhere (see section 3, section 4).

## 2. Bank `[C]` (ovl2 `0x297a`)

The screen shows the party treasury (`FAR:0x9de`, u32) and the sum of the members' accounts (`+0xfe`, u32). Two
options (strings 109 / 110):

```
[original text]:
    party_gold += sum of every member's account; every account = 0
[original text]:
    "How much:" — digits only; re-asked until 0 < amount <= party_gold
    party_gold −= amount
    r = amount mod party_size;  amount −= r
    repeat r times: a random living member (root 0x1124) gets 1 gold
    every member gets amount / party_size
```

- **No fee**: the deposit puts the whole amount into the accounts. The manual: "A small banking fee will be charged
  at every deposit" (PDF 5 / pr.5) — **D3-025**.
- **Equal shares**: the manual's "Each adventurer will get either 1, 2, or 3 shares of the party's gold and the value of
  each share will be displayed" (PDF 5 / pr.5) has no counterpart; the split is even (remainder 1 gold at a time to
  random members) and no share value is shown — also **D3-025**.
- **Withdraw is all-or-nothing**: there is no per-character or partial withdrawal (manual: "allows each adventurer to
  withdraw gold from his account") — part of D3-025's side effects, not a separate entry.
- **No 65,000 cap**: gold fields are 32-bit; the bank and the found-gold, armory, training, inn, Drop and transfer
  paths read add or subtract without a ceiling, and the constant 65000 does not occur in the program `[C]`. The manual: "A party can carry up to 65,000 Gold Pieces … An adventurer's bank account can hold a
  maximum of 65,000" (PDF 5 / pr.5) — **D3-026**. (The ST card's 1,000,000,000 shared purse is a different design.)
- The account display on entering the bank is the party's total, not per member.

**Drop Member** (ovl2 `0x3c92`) `[C]`: the dropped character takes `party_gold / party_size` into his own account
(party gold reduced by the same); dropping the elemental just clears the elemental flag. The record goes back to its
roster slot (`+0x7e`). The divisor is the character count (`FAR:0xb614`, the elemental not counted). A loaded
elemental stays while a character is left (`elementals.md` section 2, built).

```
drop(i):                                         # ovl2 0x3d09…0x3d8e
    record[i].in_party (+0x24) = 0
    share = party_gold (FAR:0x9de, s32) / characters (FAR:0xb614)    # MS C long divide root 0x3b2:0x2300
    if share < 0: share = 0
    record[i].account (+0xfe) += share
    party_gold -= share;  if party_gold < 0: party_gold = 0
    copy record i back to its roster slot; close the party gap; filled_slots −1; characters −1   # 0x3e06: after the share
```

- The count still includes the dropped character (it goes down at `0x3e06`), so dropping the last one moves all the
  gold; the remainder `party_gold mod characters` stays with the party. No status test: a Dead character gets a share.
- **Amiga** `PhantasieIII` flat `0xd448` is the same routine (race 16 branch, `0x25d42 / 0x240e0` through `jsr 0x211d4`,
  clamp at 0, account `+0xfe`, party gold − share) `[C]`. **Apple II** Drop (town lines 3500–3520) copies the record
  back and clears the slot; it moves no gold `[C]`. The manual's Drop From Party (PDF 5) is silent on gold: not a
  conflict.
- **Built:** `drop_gold_share` in III's `rules.json` (`RulesProfile.DropGoldShare`), `GuildHall.DropGoldShare` inside
  `TryDropFromParty`; the remaster keeps III's found gold in the sack beside the carried gold, so the share is taken on
  both (found gold first), as DOS's single treasury. Under the manual's 65,000 account cap (D3-026) only what fits leaves the purse (no gold is
  lost; DOS has no cap, so the case never arises there).

## 3. Trade Items and Distribute `[C]`

- **No Trade in DOS.** The strings "[original text]", "[original text]", "This character can't carry
  anymore." (master strings 453–455) are in the table but nothing references them (no table access, no message-helper
  call with their index, checked over the root and all four overlays), and no menu offers Trade. The Amiga program has
  it ("G) Trade Item", "[original text]") `[C]` strings. The manual describes Trade Items, selling by trading to
  "adventurer 7" (PDF 6 / pr.7) and the tip "while in town adventurers may trade items without having to redistribute
  them" (PDF 14 / pr.23) — **D3-027**.
- **Distribute** (Options ▸ Distribute, "[original text]", then ovl2 `0x0000` "[original text]"
  and the disburse / sell screen ovl2 `0x061f` "[original text]" / "Player: Class: SH AR BW WP") is the only way
  to move an item from one character to another or to sell it in DOS. It needs an assembled party and the party not
  dead. Item usability uses the attribute sums of `../FORMAT.md` section 4.1.
- **Sale price** (ovl2 `0x9a1…0xa1b`) `[C]`: `price = ⌊⌊value[id] · price_index[town] / 100⌋ · 75 / 100⌋`, at least 1
  (MS C long multiply / divide, root `0x3b2:0x23a6` / `0x2300`; value `DS:0xf92`, index `DS:0x10fc`). The first factor is
  the town's buying price (root `0xf22`), so a sale pays **75 % of what the item costs in this town**, rounded down twice.
  The picker sells when the choice is the row after the members **or Esc** (`== party size || == −1`, ovl2 `0xa7f…0xa89`)
  `[C]` branch: Esc in the "Disburse or Sell" picker sells the item, unless the menu (`DS:0x542`) blocks Esc `[~]` (not
  run). The sold item goes into this town's stock (section 7).
- **Trade sale price** (D3-027; the remaster's `p3.trade` sell path): DOS has no Trade, so Distribute's price above is
  the DOS figure. Amiga: its Distribute sell (`PhantasieIII` flat `0xca1a…0xca74`) is the same formula (value ·
  index / 100 · 75 / 100, minimum 1) `[~]`; its Trade routine (below) has no sale path and no price
  maths `[C]`.
- **The Amiga Trade routine `[C]` static** (`0xf2c0…0xf684`, called per giver by the G key, `0xb996…0xba14`; refused when
  the party is empty, the defeat flag is set or the giver's item count is 0). In order:
  1. the giver's carried list is sorted, larger id first (`0xd08c`), and listed; cursor keys / click / Return pick the
     item, Esc or Cancel leaves;
  2. "[original text]" (picker `0x127ce(0x41)`: the characters, never the elemental, **the giver included**);
  3. the receiver's count (`+0x26`) ≥ 9 → "[original text]" and nothing moves (also when the giver
     with 9 items picks himself);
  4. the giver's list closes up over the item, the last slot is cleared, count − 1; the item goes to the end of the
     receiver's list, count + 1;
  5. **ready-best `0xce7c` runs for the giver, then for the receiver** (`0xf66e`, `0xf67a`).
  **No worn slot is ever cleared.** `0xce7c` is DOS's `0x37f1`: it only replaces a worn id by a carried usable item
  with at least as many points, returns at once with 0 items carried, and never empties a slot. So a member who trades away the
  item he wears **keeps its id in the worn slot**, with its points, until a usable carried item of at least the same points
  replaces it, or Distribute (which clears the slots) runs. That is the program's oversight, but it is what it does. Giving
  to oneself moves the item to the end of the list. The routine ends after one item; the menu then asks for a giver again.
  **Built:** `P3Town.Give` under `p3.trade` = `give-only` (the Amiga's Trade). Under `manual` (give and sell) the giver
  still stops wearing an item he no longer has, and can't pick himself; the manual is silent on both.

## 4. Saving `[C]`

- **Save Game** (Options) writes `gamesave.dat` after "Are you sure you want to save this game over your previously
  saved one?" (`save_game` root `0x8176`, format `../FORMAT.md` section 8). **Load Game** reads it back (root `0x7f8b`).
- `save_game` has exactly two callers: Options ▸ Save Game (root `0x844c`) and the end of the I → III transfer (ovl1
  `0x5b5`). **Leaving town does not save**: `leave_town` (ovl3 `0x88`) only clears the in-town flag and sets
  `FAR:0x487c`; no other code opens `gamesave.dat` (its name occurs only in `load_game` / `save_game`). The only other
  disk writes are the dungeon saves (`DNP?` / `DNG?`, ovl4 `0x62d`, on leaving a dungeon by choice).
- The rulebook: "Every time the party leaves a town the game is saved automatically" (PDF 7 / pr.8; PDF 13 / pr.21
  "Every time you leave town the game is automatically saved. If you stop the game while outside a town you can
  continue it again from the last town the party was in."). The IBM card (III-AU PDF 18) says only "load a saved game
  via Options menu → Load Game" and "All other rules are as stated in the rulebook"; the ST and Amiga cards say "To
  save the game, click on the Save Option … This is the only time a game will be saved." — **D3-028**.
- One save slot per data disk (load: "There is not a saved game on this data disk to load").
- **The questions `[C]` (static).** `town_other_options` asks before Distribute, Load, Save and Quit, and the Guild
  before a Purge, each through root `0x1820`(text, 2), the two-item Yes / No menu with **"No" lit** (Return on "No", `N`
  or Esc = no; `Y` or Return on "Yes" = yes; `dungeon-events.md` 2.2): Distribute (root `0x83a0`: refused with S405 when
  the party is empty (`FAR:0xb614` = 0) or the defeat flag `FAR:0xfc9a` is set, then "Are you sure you want to
  redistribute?" `DS:0x58e2` at `0x83c1`, then `0x83d4` the hand-out); Load (S447 at `0x83f1`, then `load_game`
  `0x7f8b`); Save (S390 at `0x8440`, then `save_game` `0x8176`); Quit (S389 at `0x8465`); Purge (guild_menu: S406 / S448
  refusals first, then S407 at `0xb075`, then root `0x864a`). The Amiga asks the same lines in window 1 (FORMAT.md 8.4).
  The manual names none of these questions (its Purge says "Use with caution"): not a conflict. **Built** (user
  ruling: under every III layout): `P3ConfirmQuestion` / `Game1.P3Confirm.cs`, window 1 under the Amiga look, this menu
  otherwise; the remaster's game menu / F5 / F9 Save and Load ask too while the party is in a town or the Guild (DOS III's
  only Load / Save are the town's), not outside a town; leaving town with Auto save never asks.
- **Sound before the questions `[C]` static.** DOS's question routine root `0x1820` calls the sound routine `0x33b5` with
  **36** (`0x1858`), after the box is drawn and before the menu reads a key (the Amiga's `0xaae2` plays 36 before
  drawing). But DOS's sound routine has **no effect for 36**: it acts only on 3, 6, 9 (`0x3480`), 12 and 42 (`0x355a`), 15
  (`0x34c6`), 18 (`0x34fc`), 21 (`0x34a3`), 39 (`0x35f1`), 48 (`0x351f`) and 100–102 (`0x3588`, `0x363a`, `0x365d`); every
  other number returns silently, and all are silent with sound off (`FAR:0x489e` = 0). So the DOS PC speaker is silent at the questions, though
  the program asks for the same sound the Amiga plays. The remaster plays the game's sound numbers with the Amiga pack's
  effects, so sound 36 before the DOS-look questions follows the call: no change needed.
- **Distribute's refusal on the defeat flag `[C]` static: unreachable.** Root `0x83ac…0x83b6` shows S405 when
  `FAR:0xfc9a` ≠ 0. The flag's non-zero writers are the wiped party (root `0x25df` damage, `0xdb39` fight, ovl3 `0x12b` leaving
  town with nobody alive), the Astral Plane's return (2, root `0x23fd`) and the endgame (3, ovl4 `0x379`): all outside the town
  menu. Every town arrival `0xa911` clears it (`0xa971`) before the town menu runs, and Load does not set it (it is not
  in the save). So in a town it is always 0 and this test, like Use Item's (`0x8ce4`), Cast's (`0x8da9`) and the Guild's (`0xac53`, `0xacd8`),
  never fires there. The Amiga's `0x2411c` is the same (cleared at `0x796c`). **Nothing to build.**
- **Options › Distribute, the pooling `[C]` static** (ovl2 `0x0000`(2), `0x302…0x45a`; the Amiga's `0xbc7c`(2),
  `0xbfe4…0xc1b8`, is the same):

  ```
  for each character (FAR:0xb614, never the elemental): worn shield, armour, bow, weapon = 0
  found count = 0; all 60 found slots = 0                 # found items not yet handed out are LOST
  for each character with count > 0, in party order, slots 0..8:
      if 0 < id < 180: append id to the found list         # id 180 (the Wand of Nikademus) is NOT pooled: LOST
  found count = appended; sort it, larger id first
  every character: nine slots = 0, count = 0
  the hand-out screen (ovl2 0x061f)
  ```

  Quest bit 2 ("has the wand") stays. In play the found list is already empty in a town, because the entry payout hands
  everything out or sells it (the originals have no "back into the sack" row), and DOS characters carry a wand only when two were found
  (the entry drops one). **Built:** `ItemDistribution.Begin` with `Phantasie3Campaign.DistributeLoss`: 
  carried ids 180 are left out, except as many as characters a D3-001 transfer brought with a wand (D3-080). What the player
  stored through the remaster's SACK row is pooled: the originals never have anything there to clear. The manual (III PDF 6) says nothing of either loss.

## 5. Mystic `[C]` (ovl2 `0x2ca2`)

Recomputes every member's score (root `0x9884`, `endgame.md` section 2) and takes the party's highest score `S`:

| S | Text (string) |
|---|---|
| < 30 | "[original text]" (425) |
| 30–59 | "[original text]" (426) |
| 60–89 | "[original text]" (427) |
| ≥ 90 | "[original text]" (428) |

plus, when any member has the flag: "[original text]" (Phantasie I score `+0x5c` ≠ 0), "[original text]"
(`+0x18` ≠ 0, the Phantasie II flag; DOS's transfer never sets it), and for the highest social class above Noble: 4 →
"[original text]", 5 → "[original text]" The manual's "overall score … how far they have
proceeded on the quest and a rating of how experienced" (PDF 6 / pr.7) agrees.

## 6. Elementals in the Guild

See `elementals.md`.

## 7. Armory stock `[C]` (s88)

- The stock is one byte per town and item id: `INITARMS.DAT` rows (18 × 181 B, `../FORMAT.md` section 9.3), read once at
  start-up (ovl1 `0x5e0`; ovl1 `0x96c` is the only reference to "initarms.dat") into `0x27f3:0000` and saved / loaded
  with `gamesave.dat`.
- **Buy** (armory ovl2 `0x2f2a`): price `⌊value · index / 100⌋` (root `0xf22`); stock −1 (ovl2 `0x313e`); at 0 the kind
  leaves the list and row byte 0 (kinds) −1 (ovl2 `0x31fc`). "[original text]" at 9 items.
- **Refusal order** (`[C]` static, ovl2 `0x307d…0x30b4`): the picked row's price (list column 2) is compared with the
  party's u32 gold (`FAR:0x9de`) first: above it, "[original text]" (`DS:0x5f3d`, at `0x3221`); only then
  the shopping copy's count (`FAR:0x9e0e` = `+0x26`) ≥ 9 gives "[original text]" (`DS:0x5f0b`). So a shopper
  with 9 items and too little gold hears "cannot afford", as on the Amiga (`0x10fa2`). **Seen live s208** (DOSBox-X,
  9 items poked into fighto's pack): 0 gold → "[original text]" (red, over the gold line), 5000 gold → "He
  cannot carry anymore!" (`../screens-s208/s208_armory_9items_*.png`) `[C] live`. The picked row is always in stock
  (sold-out kinds leave the list). I's DOS Armory checks the pack first (OV1 `0x1c16`). Remaster: III checks the gold first
  (`ICampaign.ArmoryChecksGoldFirst`, `TownMenus.Buy`'s `goldBeforePack`) and gives both refusals in DOS III's words
  (`core.armory.not_enough_gold` / `core.armory.ninth_item`); I and II keep I's order and lines ("Not enough gold." /
  "[original text]").
- **What the buy wears** (`[C]` static, live s208): the Armory shops on a copy of the shopper's record
  (`FAR:0x9de8`, copied in at `0x2f37`; the buy adds to the copy's count `+0x26` and items `+0x96`). On Exit
  (`0x3282…0x32ba`) it calls ready-best `0x37f1` on the record itself, then copies the shopping copy back over the
  record. So the bought items arrive carried and the worn slots stay as they were on entering the Armory: buying wears
  nothing (the next ready-best is the town-entry payout or a hand-out give). **Seen live s208:** a Fighter (STR 14) wearing
  Robes (id 22, 2 points) bought Leather (id 23, 3 points, requirement 6) and a Healing Potion 5 and left; the record then
  held items [4, 22, 41, 64, 23, 105] with armour still 22 (save-state read) `[C] live`. The buy itself never calls the gate
  `0x39b5`; the list routine `0x32c8` does (`0x3319`). Remaster: no auto-wear for III (`ICampaign.AfterArmoryBuy`); its
  after-buy UNUSABLE line uses III's gate.
- **The list rows** (ovl2 `0x32c8`, `[C]` static, not seen live): the price list (root `0xf22`, 5 columns of
  `0x16a` B from `-0x2180`: id, price, stock, points `DS:0x113c[id]`, requirement `DS:0x11a2[id]`; both 0 for ids > 100)
  gives each row a 30-space line: the name (`S150 + id`) at column 0, the **Pt Val** text at column 18 (`+0x12`), the
  price at column 23 (`+0x17`), cut at 28; header "Item:       Pt Val: Cost:" (`DS:0x5ee7`). The Pt Val text is
  - **"N/A"** (`DS:0x5f7a`) when the requirement is 0: every potion, scroll and treasure, and also the three
    requirement-0 items **31 Cloth +1, 32 Robes +1 and 41 Self Bow** (the only zeros of `DS:0x11a2` for ids 1–100;
    points 2, 3, 1), which anyone can use;
  - **"N/A"** (`DS:0x5f7e`) when the requirement is above the shopper's sum (`0x39b5(STR +0x0a, DEX +0x0e, id)` of the
    shopping copy `FAR:0x9de8`, signed `jg`), i.e. the item is unusable;
  - else the points (`itoa`, base 10).
  The manual: the list shows "the Item Number …, the Item Name, the Cost …, and the Point Value of Weapons and
  Equipment. If the buyer does not have the necessary minimum attributes to use an item, the Item will be listed as
  Unusable" (III PDF 6, Armory). Apple II III (disk 1 side A, line 1220) prints `"  UNUSABLE"` in the points column and
  the points of every usable item, requirement 0 included, so the manual follows the Apple II. **DOS differs in the
  word (N/A) and shows no points for the three requirement-0 items: D3-073, decided for the manual.** Remaster: each
  row shows, for the picked shopper, the item's points or UNUSABLE (empty for potions, scrolls, treasure)
  between the name and the stock (`GameSession.ArmoryPointsText`).
- **The hand-out** (`0x061f`, `[C]` static): the "who can use" column is `0x39b5(STR, DEX, id)` ≥ the table
  requirement for ids < 101 (`0x0788`); each item given to a character is appended to its list and ready-best `0x37f1`
  runs for that character at once (`0x0b25`). The screen never clears a worn slot.
- **The hand-out's member rows** (`[C]` static): header "[original text]" (`DS:0x5ade`, drawn at
  x 4, y 11). Each row (`0x0c25`, 36 characters): the party number at column 0, the name at 2, the class (`S103 +
  class`) at 10, the status (`S135 + status`) at 30; then `0x0de6` writes, with 9 items carried (`+0x26` ≥ 9), "has 9
  items." at column 18, else the **table points** (`DS:0x113c`) of the worn **shield** (`+0x68`) at 18, **armour**
  (`+0x6a`) at 21, **bow** (`+0x86`) at 24 and **weapon** (`+0x6c`) at 27. The item rows below are not I's format (a
  `Y` / `N` per member, `*` on the current item, `0x06f5…0x08e3`; not read further `[?]`). Remaster: III's member
  rows show SH AR BW WP (`ICampaign.HandOutWornColumns` = III's `rules.json` slot order, points by
  `GameSession.ItemPoints`), header `distribute.name_class_sh_ar_bw_wp`; I, II and IV keep WPN ARM SHL (the hook defaults to null). Built: with the
  original screens on (`GameSettings.OriginalScreens`, the default) III's hand-out is DOS's screen: status, "has 9
  items.", "Esc = Sell Item", no SACK row and no item count (`DistributeDialog.OriginalRows`); with the switch off the
  remaster's rows (SELL, SACK, the count) show.
  **Seen live** (s143, `../screens-s143/s143_entry_item_handout.png`, `…_second.png`): "Player: Class:  SH AR BW WP
  Status", a new Fighter's row "4 2 1 4 Okay", WP 13 after the Sword +4 was given, and the menu's last row "Esc = Sell
  Item" `[C] live`.
- **The hand-out's item rows** (`[C]` static, ovl2 `0x061f…0x0bf7`; the s143 shots agree). Text calls are
  `0x284:0x7a1(text, x, y, colour)` (CGA colours: 1 green, 2 red, 3 yellow) and `0x284:0xaee(number, x, y, colour)`:
  - header "[original text]" (`DS:0x5aaa`) at (3, 3); the party numbers 1…n at (26 + 2(i − 1), 4)
    (`0x06be`), one column per character (`FAR:0xb614`; no elemental);
  - **row 5, the current item** (`0x0b4e…0x0bf7`): its name (`S150 + id`) at (4, 5) in colour 3; at (22, 5) its table
    points (`DS:0x113c[id]`, colour 3) for ids < 101, or `*` (`DS:0x5b1b`) for ids ≥ 101 (potion, scroll, treasure);
    then per character i at (26 + 2i, 5) **`Y` (colour 1) or `N` (colour 2)**: ids ≥ 101 are `Y` for all; else `N`
    when `0x39b5(STR +0x0a, DEX +0x0e, id)` < the requirement `DS:0x11a2[id]`, else `Y` (`0x0768…0x07ae`). No class or
    status test. The `*` is the Pts column's mark for an item without points, not a cursor;
  - **rows 6…9, the items after it** (`0x07b0…0x099e`): `min(found − idx − 1, 4)` of them, same columns, the name and
    points in colour 2 (the current item is the only yellow row); a shorter list blanks the row below (`0x07de`);
  - "[original text]" (`DS:0x5ac9`) at (12, 20) and the sale price (section 3) at (33, 20), redrawn when it changes;
  - the menu (`DS:0x542`: x 2, y 12, 7 rows; item count = characters + 1, set at `0x0c4f`): one row per character
    (`0x0c25`), then "  Esc = Sell Item" (`DS:0x5b76`). The "Sell" label at (4, 18) (`DS:0x5b01`) is drawn before the
    menu clears its rows and is never seen;
  - a pick on a character with 9 items does nothing (`0x0b09…0x0b37`: the index steps back, the same item is asked
    again; the row already reads "has 9 items."). Otherwise the item is appended (`+0x96 + 2·count`, count + 1),
    ready-best `0x37f1` runs for that character and its row is redrawn (`0x0de6`). Sell or Esc sells (section 3).
  - After the last item: found count `0x9d8` = 0, the window closes, prices are rebuilt (root `0xf22`).
  **Seen live s208** (`../screens-s208/s208_handout_*.png`, Options ▸ Distribute): Healing Potion 5 with `*` and `Y Y`
  in yellow, the next four rows in red; with wizzo's STR poked to 2, Leather / Robes read `Y` (green) for the Fighter
  and `N` (red) for him `[C] live`.
  Remaster: III's hand-out shows these item rows (`ICampaign.HandOutUsableRows`, `ItemDistribution.UsableLine`):
  header "Distributing: Pts: Usable?" with the member numbers, each item's name, points or `*`, and a `Y` / `N` per
  member; I and II keep I's line (points, kind letter, member digits). With the original
  screens on, the current item (yellow) and the next four (red) show, as DOS; with them off, the whole remaining list with
  `<====` on the current item.
- **The describe line for a bow**: DOS III has no item-description screen (I's U)SE line is the remaster's, D-061),
  so the label is the remaster's own wording: items of kind `bow` (`items.json`, III 41–60, the manual's "Bows" table, III PDF 11)
  print `core.item.bow_damage_x` "BOW: DAMAGE n POINTS" where I's id range 41–100 prints "WEAPON:" (`ItemRules.Describe`).
  I's and II's catalogs have no bow kind, so they are unchanged; IV's catalog has bows (64–75) and gets the same label.
- **Sell** (Distribute, section 3): stock of the current town +1 (ovl2 `0xab3`); a kind at 0 first raises byte 0 (ovl2 `0xa8f`).
  No cap: a potion row at 200+ would wrap past 255 `[~]`.
- **Entering a town** (root `0xa911`): ages the party (ovl3 `0x65a`, `planes.md` section 3a), then rebuilds the price list from
  the live stock (root `0xf22`), then (`[C]` static and live) **pays out**: with the XP
  pool or the found count above 0 it calls ovl2 `0x0000`(1), over the characters only (`FAR:0xb614`, never the
  elemental): each one's best equipment readied (ovl2 `0x37f1`: usable carried item with points ≥ the worn one's, ties to
  the later item, a slot never emptied), the last wand (item 180) dropped from the found list for good (`0x5a9`, one per
  entry, no quest bit), the found items' disburse / sell screen (ovl2 `0x061f`), then "Shares for <name> :" per
  character, the dead too (living 1–3, pre-filled with `+0x54`; dead 0–3, pre-filled 0); `r = pool mod total shares`
  points go one by one to `rnd(characters)` (any status), then each gets shares × ((pool − r) ÷ total), so nothing is
  lost. A wiped party's arrival empties the pool and found list instead;
  the endgame's arrival (`0xfc9a` = 3) keeps them. D3-071; `../capture_s143_town_entry.md`. Nothing regenerates or
  randomises stock: the `· 0xb5` row writes in the whole program are the four above. So DOS stock changes only by the party's own buying and selling.
- The manual: "the stocks of scrolls and other treasures in the armory remain for future visits. However, the stocks of
  weapons and potions can change each time the party enters" (PDF 6 / pr.6) — **D3-033** (user ruling, built: Apple
  II's churn minus the Light Key and the Burnt Gem by default, this DOS behaviour as `p3.armory-restock` = `dos`).

## 8. Transportation (#54) `[C]` (s88)

`cast_spell_noncombat` (root `0x8e50`) for spell 54 (`0x36`):

```
if not in_town (FAR:0xe596 == 0): "[original text]" (pointer DS:0x19d0); no cost
t = menu("Transport to which town?", DS:0x560: 14 rows) + 1     # string 435
if t == current town: "[original text]" (string 436); no cost
if t < 1 or t > 14: nothing, no cost (Esc)
else: FAR:0xcc4 = 0, FAR:0x9e6 = −1, current town = t, redraw, "[original text]"; MP −= cost
```

So the destinations are the **14 Scandor towns** (1 Pendragon … 14 Sciattica). It can be cast in any town, the plane
towns 15–17 included, but cannot take the party to them. The manual: "transport the party interdimensionally from one
town to another" (PDF 11 / pr.17) — **D3-035** (NOT A CONFLICT, user ruling; the remaster offers 1–14 as DOS).

**Built:** the picker lists all 14, the current town too, and refuses that pick with string 436 at no cost.

**Remaster option** (QoL, not DOS): `p3.transport-planes` = `visited` (off in every preset) also lists each plane town
15–17 a member of the party has entered (a remaster-only per-character flag), after the 14; the pick runs the normal
town entry. The elemental is not counted: town entry unloads it before the visit is recorded, a newcomer joining in a
plane town marks only the characters, and a flag the elemental carries (loaded or summoned) does not offer a town
(`P3TransportPlanesTests.Visited_TheElementalDoesNotCount`). D3-035 has the details.
