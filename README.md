# Silverpine RPG Combat 0.3.1

Classic side-view, round-based battles for Silverpine 1.7.3 and BepInEx 5. Silverpine Modding Tools 1.13.0 or later is required.

[Download RPG Combat](https://github.com/Silverpine-Modding/Silverpine-Saelac-RpgCombat/releases/latest) · [Download Modding Tools](https://github.com/Silverpine-Modding/Silverpine-Saelac-Modding-Tools/releases/latest)

## Changes in 0.3.1

- Battle menus reuse their controls, and enemies spend less time choosing actions and searching for reinforcements.
- Hostile encounters respect the game's attack range and cooldowns. Area attacks still hit survivors if the first target falls. **Stalk** hides the user all round and ambushes the first attacker even in a solo fight.
- Bows skip empty quivers. Unarmed attacks preserve unrelated held items. Companion Party bonuses carry into battle, and short-range custom projectiles retain their effects.
- With Arcane Wands installed, Silverpine can restore a wand's spell and the remaining item components when loading saves or copying items.
- Returning to Silverpine after defeat skips NPCs still moving or missing from their map tile. Older enemy records load with full combat resources when those fields are absent.

## Playing

Walk into a creature, select one with a usable bow, or let a hostile reach attack range. The first attack opens the battle. Choose an action and target for each standing ally, then press **Fight**. The arrows beside the character name let you revise orders. Enemy intent shows a target, a row, or the whole party. Guards and interceptions resolve first. Speed breaks ties within a priority group. A failed **Escape** gives enemies a free round.

Open **Inventory → Mods → RPG Combat** for **Professions**, **Defeat settings**, and companion **Battle orders** when Companion Party is installed. **Back** and **Escape** return to the RPG Combat menu. Companion Party keeps its own Mods entry and its **Orders → Battle orders** shortcut for a specific recruit.

The active battle party holds **four people total**. The player has one place and up to three recruited NPCs fill the others. Further recruits enter reserve. To swap companions, open **Battle orders**, choose **Move to reserve** on an active member, then **Add to lineup** on their replacement. On older saves with more than three active companions, the first three by stable character ID keep their places. Reserves keep their profession progress and can defend themselves independently if attacked.

## Professions and health

Each profession has five skills, learned at levels **1, 3, 8, 15 and 25**. The last three are unique to that profession. After using a level-8 or level-15 technique, wait one intervening round to use it again. A level-25 technique takes two intervening rounds. The Skills menu shows the remaining rounds. Full mastery takes 6,000 XP.

The ten base residents have fixed professions. The player and custom residents can switch between all sixteen. Victory awards XP to each participant’s active profession. Each profession keeps its own XP and growth. The profession screen previews the skill list and base stats at the current level and at mastery.

| Profession | Base HP at level 1 | Base HP at level 25 | Level-25 technique |
| --- | ---: | ---: | --- |
| Town Warden | 72 | 252 | Last Bastion |
| Trail Hunter | 55 | 163 | Deadfall |
| Herbalist | 54 | 169 | Second Spring |
| Field Baker | 65 | 209 | Hearth Feast |
| Barkeep | 68 | 224 | Clear the Room |
| Appraiser | 52 | 153 | Liquidation |
| Courier | 53 | 151 | Night Express |
| Steam Tender | 61 | 191 | Boiler Release |
| Cold Plunge Attendant | 62 | 199 | Polar Recovery |
| Forest Spirit | 57 | 170 | Wild Hunt |
| Blacksmith | 69 | 223 | Anvil Chorus |
| Miner | 66 | 215 | Motherlode |
| Fisher | 59 | 181 | Undertow |
| Field Medic | 58 | 185 | Mass Triage |
| Hedge Mage | 48 | 139 | Thermal Shock |
| Minstrel | 54 | 160 | Grand Finale |

Equipment and racial max-HP bonuses apply on top of the profession baseline. A character carries their health percentage between professions and between battle and the world. The native HP pool remains the source for overworld healing and companion knockdowns. A whole-party defeat returns the party to Silverpine by default. **Reload last save** restores the last checkpoint loaded or written during the run. Without a checkpoint the party returns to town.

## Mana, stamina and sleep

Physical techniques spend stamina (SP), spells spend mana (MP), and some skills use both. **Lay Snare** costs 8 SP, **Kindle** costs 5 MP, and **Pick Up the Tempo** costs 4 SP and 3 MP. The Skills menu shows each cost. You can revise an order freely. The character pays when they execute it, once per action even when it affects several targets. **Guard** restores up to 4 MP and 10 SP.

Stamina uses the player's energy meter and each recruit's own energy. Mana carries between battles and through saves. Level-one professions start with 16, 22 or 30 maximum MP. Switching profession preserves the fraction remaining. Characters from earlier saves start with full mana.

Each point of sanity regained restores 1 MP. Each point of hunger relieved restores 1 SP. Eating in battle uses the food's hunger, thirst and sanity values for the person who eats it. Recruits use the food's hunger value to replenish their own stamina.

Sleeping in a bed or on the ground restores HP, mana, stamina, sanity and rest. Every six world turns asleep, you regain 1 HP, 1 MP, 2 SP, 1 sanity and 1 rest, in addition to normal sleep recovery. Mana continues recovering at full sanity. **Until Rested** waits for all five resources to fill, subject to normal sleep interruptions. Sleeping residents and nearby recruits recover their own resources. Hunger and thirst still need food and drink.

## Enemies

Wilderness levels increase by two per world-map tile away from Silverpine, up to level 25. Connected-room distance sets dungeon difficulty. The Flooded Caverns span levels 5–8, the Glacial Fortress 9–14, and the Temple to a Faceless God 17–24. The Avatar is always level 25.

Each enemy rolls HP, attack, armor and speed within limits for its native toughness, family and level. Swift creatures and armored creatures have different growth. The enemy’s native save record carries its roll, wounds, mana and stamina across retreat, map travel and reload. Enemy special moves spend resources. A basic strike restores up to 3 MP and 6 SP.

Enemy turns cycle through their native abilities and introduce a family technique every third round. Bats confuse, cultists strengthen their side with Sermon, frost serpents inflict frost venom, and iron golems send a shockwave through one row. The Avatar’s ritual raises a targetable sanity-draining pedestal and can draw an existing nearby hostile into the fight. Up to two pedestals can stand per Avatar and up to two hostiles can answer its call per battle. Destroy pedestals to stop their drain and weaken the Avatar’s **Faceless Eclipse**.

## Optional integrations

- **Companion Party 0.2.11+** supplies the recruited lineup, real equipment, supplies, downed state and orders. Choose direct commands or standing orders, front or back row, reserve status and automatic supplies. You can override an individual order before committing.
- **Custom Item Loader** weapons, ammunition, armor, healing potions and food use their runtime components and overrides. Pack authors can add an optional `"rpgCombat": {"stance":"Spear","attackSound":"sound_combat_attack_sword"}` item property. Supported stances are `Spear` for Brace and `Shield` for Cover. Sound keys can point to a native SFX clip or a registered Modding Tools clip.
- **Attribute Expansion** applies the wearer’s critical and parry chances on melee weapon exchanges, reflection on incoming enemy damage, potion potency on healing potions, and HP regeneration after a round. Each 10% of equipment speed bonus adds one point of initiative. The actual weapon durability setter or Companion Party’s wear handler applies durability preservation. Shop and relationship attributes keep their world effects.
- **Custom Enemy Loader** supplies an enemy’s configured attacks, projectile effects and attack sounds, including loaded custom OGG clips. **Monster Dialogue** enables surrender. **Arcane Wands** enables equipped wand spells.

Player-facing battles play action sounds through Silverpine’s effects mixer. Sword strikes, bows, elemental attacks, supplies and enemy abilities use different cues. An interrupted action stays silent.

## Installation and verification

Install BepInEx 5 and Modding Tools 1.13.0 or later. With Silverpine closed, extract the RPG Combat release ZIP into the game directory containing `Silverpine.exe`. For a manual install, place the standalone DLL in `BepInEx/plugins/SilverpineRpgCombat/`. Profession data and settings travel with the native save in its Modding Tools companion file.

To build from a standalone checkout, install the .NET SDK and place Companion Party 0.2.11 or later in `BepInEx/plugins/CompanionParty/` for its compile-time API. Companion Party is optional when playing. Run the following command from the checkout, substituting your game directory. [Companion Party releases](https://github.com/Silverpine-Modding/Silverpine-Saelac-CompanionParty/releases/latest)

```powershell
dotnet build SilverpineRpgCombat.csproj -c Release "-p:GameDir=C:/Games/Silverpine"
```

The Windows integration checks use the development layout. Place the project in `Plugin Development/SilverpineRpgCombat` under the game directory, with the CompanionParty and QuitToMainMenu source projects alongside it. Install the optional mods used by the checks and run `python -B Tests/run_checks.py` from this project. The runner exercises solo play, Custom Item Loader alone, and the companion setup in disposable game and save directories.
