"""Checks that every skin's own price (the "tokens" in its skin.json, which the game shows to guests, offline players
and before the server has answered) is the server's price (SHOP in online-server/tokens.py), and that every skin the
server sells or puts in a case exists in the game.

    online-server/.venv/Scripts/python.exe Tools/check_skin_prices.py

Prints each mismatch and exits with 1 when there is one.
"""
import json
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(ROOT, "online-server"))
try:
    from tokens import CASES, SHOP
except ImportError as e:
    sys.exit(f"Run this with the server's Python (online-server/.venv/Scripts/python.exe): {e}")

# Weapon id -> skin folder (Assets/Resources/Skins/<folder>), as WeaponData names them.
FOLDERS = {"knife": "Knife", "glock": "Glock-18", "usp": "USP", "tec9": "TEC-DC9", "m1911": "M1911", "deagle": "Desert Eagle",
           "uzi": "Uzi", "mp5": "MP5", "shotgun": "Pump Shotgun", "ak47": "AK-47", "m4a1": "M4A1", "awp": "AWP", "rpg": "RPG",
           "svd": "SVD"}
SKINS = os.path.join(ROOT, "Assets", "Resources", "Skins")

problems = []
game = {}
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
                price = json.load(f).get("tokens", 0)
        game[(weapon, skin)] = price

for (weapon, skin), price in sorted(game.items()):
    want = SHOP.get((weapon, skin), 0)
    if price != want:
        problems.append(f"{FOLDERS[weapon]}/{skin}: skin.json says {price}, the server {want or 'free (not in SHOP)'}")
for item in sorted(SHOP):
    if item not in game:
        problems.append(f"SHOP sells {item[0]}/{item[1]}, which the game does not have")
for case, (name, price, items) in sorted(CASES.items()):
    for item in items:
        if item not in SHOP:
            problems.append(f"{name} holds {item[0]}/{item[1]}, which SHOP does not sell (opening it would fail)")

print(f"{len(game)} skins in the game, {len(SHOP)} sold, {sum(len(c[2]) for c in CASES.values())} in {len(CASES)} cases")
for p in problems:
    print("  MISMATCH", p)
print("prices match" if not problems else f"{len(problems)} mismatch(es)")
sys.exit(1 if problems else 0)
