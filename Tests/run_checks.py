"""Exercise release binaries in a separate, disposable game and save profile."""
from pathlib import Path
import json
import os
import shutil
import subprocess
import sys
import tempfile

PROJECT = Path(__file__).resolve().parents[1]
ROOT = PROJECT.parents[1]
sys.path.insert(0, str(PROJECT.parent / "CompanionParty/Tests"))
from run_smoke import copy_tree


def main():
    modes = ("solo", "loader", "party")
    selected = os.environ.get("RPG_COMBAT_TEST_MODE")
    if selected and selected not in modes:
        raise ValueError("RPG_COMBAT_TEST_MODE must be solo, loader or party")
    isolation = PROJECT.parent / "QuitToMainMenu/Tests/Isolation"
    for proj in (isolation / "Isolation.csproj", PROJECT / "Tests/Checks.csproj"):
        subprocess.run(["dotnet", "build", str(proj), "-c", "Release", "--nologo", "-m:1",
                        "-p:UseSharedCompilation=false", "-p:NuGetAudit=false"], check=True)
    artifacts = ROOT / "artifacts"
    artifacts.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="RpgCombatQA-", dir=artifacts) as folder:
        game = Path(folder)
        for name in ("Silverpine.exe", "UnityPlayer.dll", "winhttp.dll", "doorstop_config.ini"):
            shutil.copy2(ROOT / name, game)
        for name in ("MonoBleedingEdge", "BepInEx/core", "Silverpine_Data/Managed", "Silverpine_Data/Plugins", "Silverpine_Data/Resources"):
            copy_tree(ROOT / name, game / name)
        for path in (ROOT / "Silverpine_Data").iterdir():
            if path.is_file():
                try:
                    os.link(path, game / "Silverpine_Data" / path.name)
                except OSError:
                    shutil.copy2(path, game / "Silverpine_Data")
        (game / "quit-to-menu-test.instance").touch()
        patchers = game / "BepInEx/patchers"
        patchers.mkdir()
        shutil.copy2(isolation / "bin/Release/netstandard2.1/QuitToMenuTestIsolation.dll", patchers)
        plugins = game / "BepInEx/plugins"
        copy_tree(ROOT / "BepInEx/plugins/ModdingTools", plugins / "ModdingTools")
        shutil.copy2(PROJECT / "bin/Release/netstandard2.1/SilverpineRpgCombat.dll", plugins)
        shutil.copy2(PROJECT / "Tests/bin/Release/netstandard2.1/SilverpineRpgCombat.Checks.dll", plugins)
        definitions = game / "BepInEx/config/CustomItemLoader/RpgChecks"
        definitions.mkdir(parents=True)
        coat = {"id": "coat", "name": "RPG Check Coat", "clone": "Leather Chest Armor", "useCloneVisuals": True,
                "value": 15, "category": "Clothing", "attributeModifiers": {"maxHealth": 12, "normalArmor": 2}}
        blade = {"id": "polearm", "name": "RPG Check Pike", "clone": "Iron Sword", "useCloneVisuals": True,
                 "value": 15, "category": "Weapon", "rpgCombat": {"stance": "Spear", "attackSound": "sound_combat_attack_bigpunch"},
                 "componentOverrides": {"meleeWeapon": {"minimumDamage": 20, "maximumDamage": 20, "energyCost": 3,
                                                         "criticalChance": 0, "parryChance": 0}}}
        for mode in ((selected,) if selected else modes):
            if mode != "solo":
                shutil.copy2(ROOT / "BepInEx/plugins/CustomItemLoader/CustomItemLoader.dll", plugins)
            if mode == "party":
                shutil.copy2(ROOT / "BepInEx/plugins/AttributeExpansion/AttributeExpansion.dll", plugins)
                coat["attributeModifiers"].update({"criticalStrikeChance": 1, "parryChance": 1, "reflectionChance": 1,
                     "potionPotencyMultiplier": .5, "durabilityPreservationChance": 1,
                     "healthRegenerationPerTurn": 3, "speedBonus": 1})
            if mode != "solo":
                (definitions / "items.json").write_text(json.dumps({"packId": "rpg.test", "items": [coat, blade]}))
            if mode == "party":
                shutil.copy2(PROJECT.parent / "CompanionParty/bin/Release/netstandard2.1/CompanionParty.dll", plugins)
                shutil.copy2(ROOT / "BepInEx/plugins/MonsterDialogue/MonsterDialogue.dll", plugins)
                shutil.copy2(ROOT / "BepInEx/plugins/ArcaneWands.dll", plugins)
                shutil.copy2(ROOT / "BepInEx/plugins/CustomEnemyLoader/CustomEnemyLoader.dll", plugins)
            (game / "rpg-test").write_text(mode)
            result = game / "rpg-results"
            result.unlink(missing_ok=True)
            args = [str(game / "Silverpine.exe"), "-batchmode", "-screen-width", "1280", "-screen-height", "720",
                    "-screen-fullscreen", "0", "-logfile", str(game / "unity.log")]
            proc = subprocess.run(args, cwd=game, timeout=240, creationflags=subprocess.CREATE_NO_WINDOW)
            log_text = (game / "unity.log").read_text(encoding="utf-8-sig", errors="replace")
            report = result.read_text(encoding="utf-8-sig") if result.exists() else ""
            for message in ("Failed to unregister", "No such key in VersionSafeStorage: silverpine.rpgcombat",
                            "Type ArcaneWands.ItemComponent_MagicWand no longer exists"):
                if message in log_text:
                    raise RuntimeError(mode + " logged " + next(line for line in log_text.splitlines() if message in line) + "\n" + report[-1200:])
            if proc.returncode or not report.strip().endswith("PASS"):
                log = game / "BepInEx/LogOutput.log"
                print(log.read_text(encoding="utf-8-sig", errors="replace")[-8000:] if log.exists() else "")
                print((game / "unity.log").read_text(encoding="utf-8-sig", errors="replace")[-7500:])
                raise RuntimeError(mode + "\n" + report)
            print(f"{mode}: {len(report.splitlines()) - 2} checks\n{report}", flush=True)


if __name__ == "__main__":
    main()
