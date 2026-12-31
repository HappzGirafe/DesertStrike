"""Checks that every skin's own price (the "tokens" in its skin.json, which the game shows to guests, offline players
and before the server has answered) is the server's price (SHOP in online-server/tokens.py), and that every skin the
server sells or puts in a case exists in the game.

An item that comes only from a case (one of its prizes, and in NOT_SOLD: the Ice case's characters, Ice M4A1 and Ice
gloves, 1.22.7; the 1.22.8 boxes' ten: the Knife box's two Crimson knives, the White box's Whiteout skins, Porcelain AK-47
and White gloves, the LS box's Riptide AK-47 and LS gloves) has no price in the game, which shows the case instead (a
skin says so in its skin.json: "fromCase"; a glove in GloveSkins.cs, its third argument). For those it checks that the
case holds them, that SHOP keeps them (an admin can give them) and that they are not sold; and that an odds case's
chances add up to 100. An item the game does not have yet is named with the place it was looked for.

    online-server/.venv/Scripts/python.exe Tools/check_skin_prices.py

Prints each mismatch and exits with 1 when there is one.
"""
import json
import math
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(ROOT, "online-server"))
try:
    from tokens import CASES, CHRISTMAS_SHOTGUN, NOT_SOLD, ODDS_CASES, SHOP, SKIN_CASE_ODDS, TOKEN_PRIZE
except ImportError as e:
    sys.exit(f"Run this with the server's Python (online-server/.venv/Scripts/python.exe): {e}")

# Weapon id -> skin folder (Assets/Resources/Skins/<folder>), as WeaponData names them.
FOLDERS = {"knife": "Knife", "glock": "Glock-18", "usp": "USP", "tec9": "TEC-DC9", "m1911": "M1911", "deagle": "Desert Eagle",
           "uzi": "Uzi", "mp5": "MP5", "shotgun": "Pump Shotgun", "ak47": "AK-47", "m4a1": "M4A1", "awp": "AWP", "rpg": "RPG",
           "svd": "SVD"}
SKINS = os.path.join(ROOT, "Assets", "Resources", "Skins")

problems = []
game = {}
from_case = {}   # (weapon, skin) -> the case its skin.json says it comes from ("fromCase")
for weapon, folder in FOLDERS.items():
    weapon_dir = os.path.join(SKINS, folder)
    if not os.path.isdir(weapon_dir):
        continue
    for skin in sorted(os.listdir(weapon_dir)):
        skin_dir = os.path.join(weapon_dir, skin)
        if not os.path.isdir(skin_dir):
            continue
        price = 0
        info = os.path.join(skin_dir, "skin.json")
        if os.path.exists(info):
            with open(info, encoding="utf-8-sig") as f:
                data = json.load(f)
            price = data.get("tokens", 0)
            if data.get("fromCase"):
                from_case[(weapon, skin)] = data["fromCase"]
        game[(weapon, skin)] = price

scripts = os.path.join(ROOT, "Assets", "Scripts")
with open(os.path.join(scripts, "SeasonalSkins.cs"), encoding="utf-8-sig") as source:
    seasonal = source.read()
name = re.search(r'const string ShotgunSkin = "([^"]+)";', seasonal)[1]
game[("shotgun", name)] = int(re.search(r"const int ShotgunPrice = (\d+);", seasonal)[1])
if CHRISTMAS_SHOTGUN != ("shotgun", name):
    problems.append("The client shotgun and the Advent final reward use different IDs")
with open(os.path.join(scripts, "WeaponStickers.cs"), encoding="utf-8-sig") as source:
    sticker_price = int(re.search(r"const int Price = (\d+);", source.read())[1])
for letter in "ABCDEFGHIJKLMNOPQRSTUVWXYZ":
    if os.path.isfile(os.path.join(ROOT, "Assets", "Resources", "Stickers", letter + ".png")):
        game[("sticker", letter)] = sticker_price

with open(os.path.join(scripts, "CharacterSkins.cs"), encoding="utf-8-sig") as source:
    characters = source.read()
# Since 1.22.7 no character is sold (the Ice case gives them), so the game need not have a price for them any more.
character_price = re.search(r"const int Price = (\d+);", characters)
character_price = int(character_price[1]) if character_price else 0
character_category = re.search(r'const string ShopId = "([^"]+)";', characters)[1]
character_list = re.search(r'string\[\] All\s*=\s*\{([^}]+)\}', characters)[1]
for name in re.findall(r'"([^"]+)"', character_list):
    game[(character_category, name)] = character_price

# The gloves (GloveSkins names them in its code): the game sells none of them (the Ice gloves come from the Ice case).
with open(os.path.join(scripts, "GloveSkins.cs"), encoding="utf-8-sig") as source:
    gloves = source.read()
glove_category = re.search(r'const string ShopId = "([^"]+)";', gloves)
glove_category = glove_category[1] if glove_category else "glove"
# new GloveSkin("ls", "LS", "ls", ...): the id, the name, then the case that gives it (null: none).
for glove, case in re.findall(r'new GloveSkin\(\s*"([^"]+)"\s*,\s*"[^"]*"\s*,\s*(?:null|"([^"]*)")', gloves):
    game[(glove_category, glove)] = 0
    if case:
        from_case[(glove_category, glove)] = case


def place(item):
    """Where the game keeps an item, to name it in a message."""
    kind, what = item
    if kind in FOLDERS:
        return f"Assets/Resources/Skins/{FOLDERS[kind]}/{what}"
    if kind == glove_category:
        return f'GloveSkins.cs, new GloveSkin("{what}", ...)'
    if kind == character_category:
        return f'CharacterSkins.cs, All: "{what}"'
    if kind == "sticker":
        return f"Assets/Resources/Stickers/{what}.png"
    return f"{kind}/{what}"

# The cases that hold each item (a Token prize is none). One that is also in NOT_SOLD comes only from its case: the game
# shows the case instead of a price, so there is no price to compare.
holders = {}
for case, (name, price, items) in CASES.items():
    for item in items:
        holders.setdefault(item, set()).add(case)
for case, (name, price, prizes) in ODDS_CASES.items():
    for item, chance in prizes:
        if item[0] != TOKEN_PRIZE:
            holders.setdefault(item, set()).add(case)
case_only = {item for item in holders if item in NOT_SOLD}
CASE_NAMES = {key: case[0] for key, case in {**CASES, **ODDS_CASES}.items()}   # "knife" -> "Knife box"

for (weapon, skin), price in sorted(game.items()):
    want = SHOP.get((weapon, skin), 0)
    if price != want and (weapon, skin) not in case_only:
        problems.append(f"{FOLDERS.get(weapon, weapon)}/{skin}: client says {price}, the server {want or 'free (not in SHOP)'}")
for item in sorted(SHOP):
    if item not in game:
        source = (f"the {' and the '.join(sorted(CASE_NAMES[case] for case in holders[item]))} gives" if item in case_only
                  else "SHOP keeps" if item in NOT_SOLD else "SHOP sells")
        problems.append(f"{source} {item[0]}/{item[1]}, which the game does not have (looked for {place(item)})")
for item in sorted(NOT_SOLD - SHOP.keys()):
    problems.append(f"NOT_SOLD names {item[0]}/{item[1]}, which is not in SHOP (an admin could not give it)")
for case, (name, price, items) in sorted(CASES.items()):
    for item in items:
        if item not in SHOP:
            problems.append(f"{name} holds {item[0]}/{item[1]}, which SHOP does not sell (opening it would fail)")
# The skin cases' chances (games from 1.22.10): the same items, each once, and Tokens.
for case, (name, price, items) in sorted(CASES.items()):
    given = [item for item, chance in SKIN_CASE_ODDS.get(case, []) if item[0] != TOKEN_PRIZE]
    if sorted(given) != sorted(items):
        problems.append(f"{name}: its chances (SKIN_CASE_ODDS) are not for the items it holds (CASES)")
for case, (name, price, prizes) in sorted([*ODDS_CASES.items(), *((case, (*CASES[case][:2], prizes)) for case, prizes in
                                           SKIN_CASE_ODDS.items() if case in CASES)]):
    total = sum(chance for item, chance in prizes)
    if not math.isclose(total, 100):
        problems.append(f"{name}: its chances add up to {total}%, not 100%")
    for (kind, what), chance in prizes:
        if kind == TOKEN_PRIZE:
            if not what.isdigit() or int(what) <= 0 or (kind, what) in SHOP:
                problems.append(f"{name}: {kind}/{what} must be a number of Tokens, and no item of SHOP")
        elif (kind, what) not in SHOP:
            problems.append(f"{name} holds {kind}/{what}, which is not in SHOP (an admin could not give it)")
        elif (kind, what) not in NOT_SOLD and case in ODDS_CASES:   # (the skin cases' skins are in the shop too)
            problems.append(f"{name} holds {kind}/{what}, which the server sells too (only the case gives it: NOT_SOLD)")
for (weapon, skin), case in sorted(from_case.items()):
    if case not in holders.get((weapon, skin), ()):
        problems.append(f"{place((weapon, skin))}: the game says the {case} case gives it, but that case does not hold it")
    elif (weapon, skin) not in NOT_SOLD:
        problems.append(f"{place((weapon, skin))}: the game says only the {case} case gives it, but the server sells it")
for weapon, skin in sorted(case_only):
    if (weapon in FOLDERS or weapon == glove_category) and (weapon, skin) in game and (weapon, skin) not in from_case:
        problems.append(f"{place((weapon, skin))}: only a case gives it, but the game does not say which (\"fromCase\"), "
                        f"so it would show it as a free item")

in_cases = sum(len(c[2]) for c in CASES.values()) + sum(len(c[2]) for c in ODDS_CASES.values())
print(f"{len(game)} skins in the game, {len(SHOP)} in SHOP ({len(NOT_SOLD)} not sold), {in_cases} prizes in "
      f"{len(CASES) + len(ODDS_CASES)} cases ({len(case_only)} items only from a case)")
for p in problems:
    print("  MISMATCH", p)
print("prices match" if not problems else f"{len(problems)} mismatch(es)")
sys.exit(1 if problems else 0)
