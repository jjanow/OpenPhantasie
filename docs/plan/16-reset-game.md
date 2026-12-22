# Phase 16: Reset the game (P3 QoL command)

**Asked for (user s203, decided s204):** a per-game command (I–IV) that returns the world to a new game's state, with a
choice whether the characters stay. Purge = the original's own command; Keep = the remaster's addition.

Tags: `[C]` checked in the code, `[~]` probable, `[?]` unknown.

## 1. What the originals do

- **DOS I** (Utility → Reset the game, OV1 `0x4885`, `save-file-format.md` "Other writers") `[C]`: "CAUTION !!! / ALL DATA
  ON YOUR GAME DISK WILL BE RESET / Press R for reset or X to exit". It erases every character (`@92` / `@218` = 0 on
  roster records 0..24), sets the town to Pelnor, re-fogs OUT2–4, 6–16, 18, 19 and turns spent x8 fight cells back to x7,
  and zeroes SACK.DAT / DNG.SAV / DNGX.SAV. OUT1 / OUT5 (shipped unfogged, no fights) are not touched. TWNS.DAT is
  rewritten from TWNS.INT's shipped towns by `0x4a4b`'s write-back (s231 `[C]`, `save-file-format.md`).
- **The manual** (p. 19, BACKING UP CHARACTERS, key 5 "Starts a new game, from scratch"): "STARTING NEW GAME WILL ERASE
  OLD CHARACTERS OKAY? (Y/N)": Y erases the characters and resets the dungeons, "just as if you had bought a new game".
  The manual and DOS agree on characters and dungeons. Towns: DOS restores the shipped TWNS.DAT (s231 `[C]`), as the
  manual says and the remaster does. No `DIFFERENCES.md` entry.
  II's manual (Apple section, BACKING UP CHARACTERS, key 5) has the same lines; the ST section only lists "• Start a new
  game from scratch" and says to follow the instructions on the screen.
- **II, Atari ST** (BACKUP UTILITY "START NEW GAME FROM SCRATCH", `UTILIT2.PRG`; image addresses, ST `FORMAT.md` 9.1)
  `[C]` static, s78 live: at start-up the utility loads `MAPS.INT` (8840 B) and `TWNS.INT` from disk 1 (`0x146`..`0x16c`).
  The menu (tree 0) dispatches through the table at `0x305a`; START NEW GAME (object 6) is `0x19e`, with **no
  are-you-sure step** (the transfers have one, `0xd06`). It calls `0xb2c(2)`:
  - "INSERT PHANTASIE 2 DATA DISK INTO DISK DRIVE" until `final2.pic` opens (`0x61c(1)`);
  - for each of the 17 regions (1, 2, 3, 5, 6, 7, 8, 11, 12, 17, 18, 22, 26, 27, 28, 30, 31): read `OUTn.DAT` (3000 B),
    copy the region's next 520-B block of `MAPS.INT` over bytes 0–519 (`0xcae`), write the 3000 B back. So **every grid
    goes back to the shipped one**: OUT1 / OUT2 all open, the other 15 all fogged (what `MAPS.INT` holds `[C]`). The
    played ST copies differ from `MAPS.INT` in fog only (FORMAT 9.1), and so do the Apple's (`OUTTn`, Apple FORMAT 3.6);
  - GEMDOS Fdelete (65) on `TWNS.DAT`, `GUILD.DAT`, `DNG.SAV`, `DNGX.SAV`, `SACK.DAT`. With no `TWNS.DAT` / `GUILD.DAT`
    the game takes `TWNS.INT`'s templates: stock as shipped, and a Guild with only the three template elementals (s78
    live). No dungeon save, an empty sack;
  - then back to the game (`0x1858` with `start.prg`, `[~]` AES `shel_write`).
  Characters, towns, dungeons, sack and fog are all reset, which is the manual's "just as if you had bought a new game".
  **The ST's I ↔ II transfers run the same reset** (`0xe38` I → II calls `0xb2c(2)` first, then writes `TWNS.DAT` from
  `TWNS.INT` + 2446, a zeroed 120-B `SACK.DAT` and the converted `GUILD.DAT`; `0xd38` II → I does it on I's disk with
  mode 1): a transfer is a world reset plus a new roster. The remaster's transfers already run on a just-started game
  (`GameSession.TransferFromPhantasieI` / `…II`), so they match. This is also original evidence for Keep's sack and town
  reset below.
- **II, Apple II** (`BACKUP` 46–49, 500–550; Apple `FORMAT.md` 3.5) `[C]`: "STARTING NEW GAME WILL ERASE OLD CHARACTERS
  OKAY? (Y/N)", then `CHAR2` zeroed (8225..14514) and the ten towns rewritten from `TF2`. `OUTTn` (fog) is **not**
  restored, and `DNGSAV` / `DNGCHK` are not touched (whether that leaves a dungeon unreset is `[?]`: `DNGSAV`'s role is
  not traced). That differs from the manual and the ST (`D2-052`); the remaster follows the manual and the ST.
- **III, Amiga** `[C]` static: the start menu (`0x1fe52`, list `0x22a14`) is "Continue a previously saved game" / "Start this turn in
  Pendragon" / **"Start an entirely new game"** / "Transfer Phantasie I characters". No are-you-sure step and no manual entry of its own.
  - *Entirely new game* (`0x20164`, then `0x76ac…0x76c0`): the party is emptied, all 25 roster records are zeroed, the count is 3 and the
    three elementals are made (`0x8aa4` → `0x8ce4`); found items, XP pool, party gold and travel time are 0 (`0x90de`); speed "=";
    position (24, 37), town 1; the armory stock is `inititem.dat`'s, read at every start (`0x1f9ee`). **Only memory changes:** the old `gamesave.dat` stands until
    the first Save, and the dungeon saves `D/DNP?` / `D/DNG?` are never deleted.
  - *Start this turn in Pendragon* (`0x200dc`): loads the save, sets position (24, 37) and town 1, and dissolves the party (`0x8a1a`: party
    words and every in-party flag 0) unless the first party record's town (`+0x5e`) is already 1. Roster, gold and stock stay.
- **III, DOS** `[C]` static: no command. **Every start is a new game** in memory (ovl1 `0x979` → root `0xa7f0`: roster zeroed,
  count 3, elementals; `0xa861`: party, found items, XP, gold, time 0; stock from `initarms.dat`), and Options › Load Game in Pendragon brings the save
  back. Saving over the old game is the reset. Dungeon saves are not deleted.
- The remaster's Purge does what "Start an entirely new game" does, and also drops the dungeon saves (the manual's "just as if you had
  bought a new game"); nothing to change.
- **IV**: a new game is a choice of the start menu only (`_disk(0)`, IV `FORMAT.md` 6.1, s231); it rewrites no file on disk 2.

## 2. Decisions (user s204)

| Question | Decision |
|---|---|
| Where | A RESET GAME row in each game's Options tab (I–IV), from the main menu only (as IMPORT GAMES: a running game may use the save) |
| What it acts on | One save: SAVE SLOTS off = the game's single save; on (and IV always) = a slot the player picks. Other slots and games untouched |
| Keep / Purge | Asked every time, in every game and preset (a command, not a rule) |
| Keep keeps | Everything on the characters: level, XP, HP / MP, spells, items, gold and bank. Parties are dissolved; everyone stands in the starting town's Guild |
| IV's Hall | Left alone in both modes (IV's descendant counts and III imports stay) |
| Played DOS I import | DOS's own rule re-fogs the regions and re-arms spent fights |
| Confirmation | The original's warning lines, then Keep / Purge, then YES / NO |

## 3. What a reset does

The save is read, a new game is built from GameData under **the save's own locked rules** (as F9 after a new game), and
the result is written back over the same file. A save that can't be read is refused; an empty slot offers nothing.

- **Purge:** the new game as is: an empty Guild, the start town, nothing else.
- **Keep (I–III):** the save's trip gold is settled, then its roster comes over slot for slot (Guild
  numbers kept) by the transfers' path (`GameSession.ReplaceRoster`): everyone out of the party, parked parties (D-069)
  and the elemental gone, `CurrentTown` = the game's start town (I Pelnor, II / III `StartTownId`).
  - No gold is lost. Trip gold (purse + sack gold), treasury off: each party's (the active one's and D-069's parked
    ones') goes into its own members' bank accounts in even shares, the odd coins one each to the first members; what an
    account's cap refuses goes to the others (`ExactShares`). No original has a Keep, so the Bank's rule of dropping the
    remainder has no place here.
  - With the treasury on, the treasury comes over as it is, balance and ledger, and every party's trip gold joins it
    (logged as a trip's). It is not shared out: only transfers to another game do that.
  - The pending XP pool (`Sack.Experience`, paid on town entry) goes to the same takers the same way. A party with no
    members shares its gold and XP over every roster character.
  - The loot sack / stash (I–III's `Sack`) resets: DOS I and II's ST zero SACK.DAT, III's Amiga new game sets its
    found items to 0 (`0x90de`); carried and worn items stay.
  - Character-bound state stays with the character (I's magical-pool product `@90`, III's plane-town visits, aging) `[~]`.
- **Keep (IV):** the new game's roster is the save's roster with each party member's record written back to its Guild slot
  (members are copies); every record's town = Pendragon (`NewGameTown`). The purse, the experience
  pool and the treasury follow the I–III rules above (65,000 per account under the manual's cap; 9,999,999 XP). The pack (`_par`+20) comes over:
  it is party storage (Distribute / Trade put items back with **P**, `towns.md`). Story flags reset, so a story item
  kept in the pack or on a member outlives its flags `[~]`.
- **Both:** the Hall (IV's `HallDescendants` / `HallImports`) is copied over unchanged.
- **II's world:** the new game is built from GameData, whose II grids are `MAPS.INT`'s (the ST importer reads
  the grids from `MAPS.INT`, never from the played `OUTn.DAT`; `P2StSource.Region`). So a reset gives exactly UTILIT2's
  result: every region as shipped (OUT1 / OUT2 open, the rest fogged), towns from the template, no dungeon save, an empty
  sack (test `II_Reset_RestoresTheShippedWorld`, Purge and Keep). No II fog rule is needed in Core.
  - **An Apple-only import of a played Apple copy** (the 4am dump: 15 `OUTTn` stored back with fog lifted; imported as
    is, s158): its GameData grids carry the play, so a new game *and* a reset would keep the lifted fog. **User s209
    (D2-052): way (a).** The importer's "restore the maps?" choice (`ImportRunner.CanRestoreMaps`) covers II's Apple
    pipeline too: RESTORE THE MAPS gives the imported grids the shipped
    start fog, a per-region open / fogged list in `apple2-import.json` (`start_fog`: OUT1 / OUT2 open, the other 15
    fogged in every cell). The list is the ST's `MAPS.INT` pattern, which the Memorial Set's unplayed Apple disk equals
    cell for cell (s167); `tools/scripts/derive_a2_p2_start_fog.py` derives it from both and `--check`s the file. So a new
    game and a reset of such an import start fogged (test `P2Apple2PlayedMapsTests`: the restored 4am import equals the
    Memorial import, and its reset is MAPS.INT's pattern; the kept one's is not). KEEP THEM AS PLAYED stays as before.
- **I with DOS-sourced regions** (any data whose `overworld.json` is not the Amiga's own grids): after the build, DOS's
  rule is run on OUT2–4, 6–16, 18, 19: `b -= 120` if `b ≥ 120`; `b -= 1` if `b % 10 == 8`; `b += 120`. On pristine data
  this changes nothing (every such cell is fogged, no x8 ships). Amiga-only grids are from `maps.int` (never written) and
  hold the Amiga's own x8 cells (OUT9's 68s, OUT16 (4, 15) 88), so the rule is not run on them.

## 4. The screens

- **Options:** each game tab, after the presentation rows, has RESET GAME `...` (`options.reset_game`), from the main menu
  only. Picking it closes Options.
- **Which save:** with SAVE SLOTS on (IV: always) the slot picker opens in its Reset mode ("RESET GAME / WHICH I
  SAVE?"), every slot as Load lists them, an empty or unreadable slot refused. With it off the game's one save is taken;
  no save gives "THIS GAME HAS NO SAVE TO RESET."
- **Confirmation** (`ResetGameScreen`): "CAUTION !!!" and "ALL DATA IN SAVE n WILL BE RESET" (DOS I's lines), then KEEP
  THE CHARACTERS / ERASE THE CHARACTERS (K / E), then "RESET THE WORLD AND … THE CHARACTERS?" with NO first, YES (Y / N).
  Esc steps back: YES / NO → Keep / Erase → the slot picker when it came first, else the main menu. The outcome
  line stays until a key; then the main menu.
- Keys, mouse (hover / click a row) and pad (D-pad, A choose, B back).

## 5. Built (s204)

Code: `GameSession.Reset.cs` (Core: `AdoptResetRoster`, `KeptRoster`, `ApplyDosResetFog`, `DosResetCells`),
`GameReset.cs` (Data: one save in, the reset game out to the same file; IV's side; `DosFogFor`, `AmigaOnlyP1Tables`),
`GameDataLocator.TablesVersion`, `ResetGameScreen.cs`, `Game1.Reset.cs`, `SaveSlotMode.Reset`, the Options row. Strings
`reset.*`, `options.reset_game*` (four lines that match DOS text have reworded fallbacks in I's `fallback.en.json`).
Tests: `GameResetTests` (Core: the cell rule, pristine data unchanged and OUT1 left alone, Purge, Keep with the treasury
off / on, the XP pool, no party, II / III Keep round trip and load, the file rewrite, IV Keep / Purge / file reload, II's
world as UTILIT2 leaves it, Purge and Keep), `ResetGameScreenTests` (Client: the steps, keys, pad, clicks, fit, the
Options row from the main menu only, the picker's Reset mode), `SaveSlotRoutingTests` (Client: the RESET GAME row's
route: the picker, "no save", the old / unreadable refusals, the one save's confirmation).

Live: I Keep on Xvfb (s204); II, III and IV Keep / Erase (s205, `parity/s205-reset-live.md`), the picker's Reset mode (IV), the no-save
line (III); Esc on Keep / Erase steps back to the picker. Left: see `PLAN.md` P3 "Reset the game".
