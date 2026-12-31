"""Starts the online server with a throw-away database and checks the whole API over HTTP: accounts, friends,
presence, rooms, tickets, invites, the game hosts' reports, the bots' knowledge, reviews, Tokens, the admin
panel, limits and account deletion; the 1.22.8 boxes, the market and the Christmas map's rooms (a third run, as a
1.22 server).

Run:  python tests/smoke_test.py      (from online-server/, with the requirements installed)
"""

import base64
import socket
import email
import email.policy
import hashlib
import hmac
import json
import os
import re
import secrets
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.request
from pathlib import Path

from websockets.sync.client import connect as ws_connect

HERE = Path(__file__).resolve().parent.parent
PORT, INTERNAL = 18000, 18001
API = f"http://127.0.0.1:{PORT}"
CONTROL = f"http://127.0.0.1:{INTERNAL}"
failures = 0


def call(method, path, body=None, token=None, base=API, headers=None, raw=None):
    data = raw if raw is not None else (json.dumps(body).encode() if body is not None else None)
    request = urllib.request.Request(base + path, data=data, method=method)
    request.add_header("Content-Type", "application/json")
    request.add_header("X-Game-Version", "1.19")
    if token:
        request.add_header("Authorization", "Bearer " + token)
    for key, value in (headers or {}).items():
        request.add_header(key, value)
    try:
        with urllib.request.urlopen(request, timeout=20) as response:
            return response.status, json.loads(response.read() or b"{}")
    except urllib.error.HTTPError as e:
        return e.code, json.loads(e.read() or b"{}")


def headers_of(method, path, headers):
    """The answer's headers (CORS)."""
    request = urllib.request.Request(API + path, method=method)
    for key, value in headers.items():
        request.add_header(key, value)
    try:
        with urllib.request.urlopen(request, timeout=20) as response:
            return response.status, {k.lower(): v for k, v in response.headers.items()}
    except urllib.error.HTTPError as e:
        return e.code, {k.lower(): v for k, v in e.headers.items()}


def check(name, condition, detail=""):
    global failures
    print(("  ok    " if condition else "  FAIL  ") + name + ("" if condition else f"   {detail}"))
    if not condition:
        failures += 1


def main():
    global MAIL_DIR
    work = Path(tempfile.mkdtemp(prefix="lowstrike-test-"))
    MAIL_DIR = work / "mail"
    join_secret = secrets.token_urlsafe(48)
    auth_secret = secrets.token_urlsafe(48)
    logs = []

    def serve(admins, then, build="1.19"):
        """Starts the server (ADMIN_NICKS=admins, GAME_BUILD_VERSION=build) on the test database, runs the checks, stops it."""
        env_file = work / "test.env"
        env_file.write_text("\n".join([
            "API_HOST=127.0.0.1", f"API_PORT={PORT}", f"INTERNAL_PORT={INTERNAL}", f"DATABASE_PATH={work / 'test.sqlite3'}",
            f"AUTH_SECRET={auth_secret}", f"GAME_JOIN_SECRET={join_secret}", f"GAME_BUILD_VERSION={build}",
            "REVIEW_ORIGINS=https://lowstrike.lokvetia.com", f"ADMIN_NICKS={admins}", f"MAIL_DIR={MAIL_DIR}",
            'ROOM_SLOTS_JSON=[{"id":"room-1","local_udp_port":27015,"public_udp_host":"test.example","public_udp_port":40000}]',
        ]), encoding="utf-8")
        env = dict(os.environ, LOWSTRIKE_ENV=str(env_file))
        for key in ("API_PORT", "INTERNAL_PORT", "DATABASE_PATH", "AUTH_SECRET", "GAME_JOIN_SECRET", "ROOM_SLOTS_JSON",
                    "UNITY_SERVER_EXECUTABLE", "ADMIN_NICKS"):
            env.pop(key, None)
        for key in [k for k in env if k.startswith(("SMTP_", "MAIL_"))]:
            env.pop(key)   # mails go to MAIL_DIR, never out
        log = work / f"server-{len(logs) + 1}.log"
        logs.append(log)
        server = subprocess.Popen([sys.executable, str(HERE / "lowstrike_server.py")], env=env, cwd=HERE,
                                  stdout=open(log, "w"), stderr=subprocess.STDOUT)
        try:
            for _ in range(100):
                try:
                    if call("GET", "/health")[0] == 200:
                        break
                except OSError:
                    time.sleep(0.2)
            then()
        finally:
            server.terminate()
            server.wait(10)

    serve("ghost_admin", lambda: run(join_secret))
    serve("alice,ghost_admin", run_admin)   # the same database: Alice (made in the first run) is now an admin
    serve("ghost_admin", lambda: (run_christmas(), run_modes()), build="1.22")   # 1.22.7 to 1.22.11 games play on one 1.22 server
    serve("alice,ghost_admin", run_big_teams, build="1.22")   # Alice is an admin again
    text = "".join(log.read_text() for log in logs)
    check("the server log has the market's sale", "[market] dave bought knife/karambit from carol for 1000 (tax 100, carol got 900; sale"
          in text and "[market] carol put knife/karambit up for sale for 1000" in text)
    check("the server log holds no password", "secret-pass" not in text and "Hunter2hunter" not in text and "carol-pass" not in text
          and "brand-new-pass" not in text and "admin-given-pass" not in text)
    check("nor a recovery code", not any(code in text for code in CODES_SEEN), CODES_SEEN)
    print(f"\n{'ALL PASSED' if failures == 0 else f'{failures} FAILED'}   (server logs: {work})")
    sys.exit(1 if failures else 0)


def beat(room_id="", state="lobby", players=(), key=None, match=0, difficulty="", version="1.19", mode=""):
    internal_key = key or hmac.new(JOIN_SECRET.encode(), b"lowstrike-internal", hashlib.sha256).hexdigest()
    return call("POST", "/internal/slots/room-1/heartbeat", {
        "room_id": room_id, "state": state, "protocol": 5, "version": version, "match_number": match, "terrorist_wins": 8,
        "swat_wins": 3, "map": "dune", "difficulty": difficulty, "mode": mode,
        "players": [dict({"user_id": p[0], "team": p[1], "connected": True, "kills": p[2] if len(p) > 2 else 0},
                         **({"won": p[3]} if len(p) > 3 else {})) for p in players]},
        base=CONTROL, headers={"X-Internal-Key": internal_key})


def run(join_secret):
    global JOIN_SECRET
    JOIN_SECRET = join_secret
    print("health and accounts")
    status, health = call("GET", "/health")
    check("health answers", status == 200 and health["status"] == "ok", health)
    check("no game host yet", health["servers"] == 0, health)

    check("short password refused", call("POST", "/auth/register", {"nick": "alice", "password": "short"})[0] == 422)
    check("bad nickname refused", call("POST", "/auth/register", {"nick": "a b", "password": "secret-pass"})[0] == 422)
    status, alice = call("POST", "/auth/register", {"nick": "Alice", "password": "secret-pass"})
    check("register Alice", status == 200 and alice["token"] and alice["user"]["nick"] == "Alice", alice)
    check("nickname taken (any case)", call("POST", "/auth/register", {"nick": "ALICE", "password": "secret-pass"})[0] == 409)
    status, bob = call("POST", "/auth/register", {"nick": "bob_2", "password": "Hunter2hunter"})
    check("register bob_2", status == 200, bob)
    check("user id is not the nickname", alice["user"]["id"] != "Alice" and len(alice["user"]["id"]) == 36)
    check("wrong password refused", call("POST", "/auth/login", {"nick": "alice", "password": "nope-nope"})[0] == 401)
    status, again = call("POST", "/auth/login", {"nick": "alice", "password": "secret-pass"})
    check("log in (nickname in another case)", status == 200 and again["user"]["id"] == alice["user"]["id"], again)
    a, b = alice["token"], bob["token"]
    a_id, b_id = alice["user"]["id"], bob["user"]["id"]
    check("no token: 401", call("GET", "/me")[0] == 401)
    check("made-up token: 401", call("GET", "/me", token="made-up")[0] == 401)

    status, me = call("PATCH", "/me", {"profile": {"skins": [{"weapon": "ak47", "skin": "web"}]}, "linked_local": True}, a)
    check("save skins and settings", status == 200 and me["profile"]["skins"][0]["skin"] == "web" and me["linked_local"], me)
    check("too big a profile refused", call("PATCH", "/me", {"profile": {"x": "y" * 9000}}, a)[0] == 413)
    check("request over 16 KB refused", call("PATCH", "/me", raw=b"{" + b" " * 20000 + b"}", token=a)[0] == 413)

    print("friends and presence")
    status, found = call("GET", "/players?search=bo", token=a)
    check("search finds bob_2", status == 200 and [p["nick"] for p in found["players"]] == ["bob_2"], found)
    check("request to nobody: 404", call("POST", "/friends/requests", {"nick": "nobody"}, a)[0] == 404)
    check("Alice asks bob_2", call("POST", "/friends/requests", {"nick": "bob_2"}, a)[0] == 200)
    status, friends = call("GET", "/friends", token=b)
    check("bob_2 sees the request", status == 200 and friends["incoming"][0]["nick"] == "Alice", friends)
    check("only bob_2 can accept it", call("POST", f"/friends/requests/{friends['incoming'][0]['id']}/accept", token=a)[0] == 404)
    check("bob_2 accepts", call("POST", f"/friends/requests/{friends['incoming'][0]['id']}/accept", token=b)[0] == 200)
    status, presence = call("GET", "/presence", token=a)
    check("Alice sees bob_2 online", presence["friends"] == [{"id": b_id, "nick": "bob_2", "status": "online", "played": 0}], presence)
    call("PATCH", "/me", {"hide_status": True}, b)
    status, presence = call("GET", "/presence", token=a)
    check("hidden bob_2 shows offline", presence["friends"][0]["status"] == "offline", presence)
    status, presence = call("GET", "/presence", token=b)
    check("hidden bob_2 sees no statuses", presence["friends"][0]["status"] == "hidden", presence)
    call("PATCH", "/me", {"hide_status": False}, b)

    print("rooms")
    settings = {"name": "Alice's room", "map": "dune", "team_size": 2, "difficulty": "Hard", "rounds": 5, "friendly_fire": False,
                "private": True, "team": "t", "closed_site": "a"}
    status, body = call("POST", "/rooms", settings, a)
    check("no game host running: refused", status == 503 and "offline" in body["detail"], body)
    check("wrong internal key refused", beat(key="0" * 64)[0] == 403)
    status, answer = beat()
    check("game host reports in", status == 200 and answer == {"has_room": False}, answer)
    status, body = call("POST", "/rooms", settings, a, headers={"X-Game-Version": "1.18"})
    check("old game version told to update", status == 426 and "Update" in body["detail"], body)
    status, body = call("POST", "/rooms", settings, a, headers={"X-Game-Version": "1.20"})
    check("a newer release is told the server is older", status == 426 and "still runs" in body["detail"], body)
    status, body = call("POST", "/rooms", dict(settings, map="christmas"), a, headers={"X-Game-Version": "1.19.1"})
    check("a game before 1.22.8 cannot make a room on the Christmas map", status == 426
          and body["detail"] == "Update Low Strike to play on the Christmas map.", body)
    status, joined = call("POST", "/rooms", settings, a, headers={"X-Game-Version": "1.19.1"})   # a fix plays with its release
    check("Alice creates a room", status == 200 and joined["udp_host"] == "test.example" and joined["udp_port"] == 40000, joined)
    room = joined["room"]
    body_part, signature = joined["join_ticket"].split(".")
    expected = base64.urlsafe_b64encode(hmac.new(join_secret.encode(), body_part.encode(), hashlib.sha256).digest()).decode().rstrip("=")
    fields = base64.urlsafe_b64decode(body_part + "=" * (-len(body_part) % 4)).decode().split("|")
    check("ticket is signed with GAME_JOIN_SECRET", hmac.compare_digest(signature, expected))
    check("ticket names the room, Alice and her team", fields[1] == room["id"] and fields[3] == a_id and fields[4] == "Alice"
          and fields[5] == "t" and int(fields[6]) > time.time(), fields)
    check("ticket version 2, Alice not marked as an admin (no cheats)", fields[0] == "2" and len(fields) == 9 and fields[8] == "0", fields)
    status, answer = beat()
    check("host gets the room's settings", answer["has_room"] and answer["room"]["team_size"] == 2 and answer["room"]["difficulty"] == "Hard"
          and answer["room"]["members"] == [{"user_id": a_id, "nick": "Alice", "team": "t"}], answer)
    check("host gets the closed site", answer["room"]["closed_site"] == "A", answer)
    check("only site A or B can be closed", call("PATCH", f"/rooms/{room['id']}", {"closed_site": "C"}, a)[0] == 422)
    check("the owner closes site B instead", call("PATCH", f"/rooms/{room['id']}", {"closed_site": "B"}, a)[0] == 200)
    check("the room shows site B closed", call("GET", f"/rooms/{room['id']}", token=a)[1]["closed_site"] == "B")
    check("the owner opens the whole map", call("PATCH", f"/rooms/{room['id']}", {"closed_site": "off"}, a)[1]["closed_site"] == "OFF")
    check("and closes site B again", call("PATCH", f"/rooms/{room['id']}", {"closed_site": "B"}, a)[1]["closed_site"] == "B")
    status, body = call("PATCH", f"/rooms/{room['id']}", {"map": "christmas"}, a)
    check("nor can it move a room there", status == 426 and body["detail"] == "Update Low Strike to play on the Christmas map.", body)
    shown = call("GET", f"/rooms/{room['id']}", token=a)[1]
    check("an older game's team_size sets both teams", shown["terrorists"] == 2 and shown["swat"] == 2 and shown["max_players"] == 4, shown)
    status, changed = call("PATCH", f"/rooms/{room['id']}", {"terrorists": 1, "swat": 7}, a)
    check("teams of different sizes", status == 200 and changed["terrorists"] == 1 and changed["swat"] == 7
          and changed["team_size"] == 7 and changed["max_players"] == 8, changed)
    check("a team of 11 is refused", call("PATCH", f"/rooms/{room['id']}", {"swat": 11}, a)[0] == 422)
    check("a team smaller than its players is refused", call("PATCH", f"/rooms/{room['id']}", {"terrorists": 0}, a)[0] == 422)
    status, answer = beat()
    check("host gets each team's size", answer["room"]["terrorists"] == 1 and answer["room"]["swat"] == 7, answer)
    check("back to 2 against 2", call("PATCH", f"/rooms/{room['id']}", {"terrorists": 2, "swat": 2}, a)[0] == 200)
    status, rooms = call("GET", "/rooms", token=b)
    check("private room hidden from others", status == 200 and rooms["rooms"] == [], rooms)
    status, body = call("POST", "/rooms", dict(settings, name="Bob room"), b)
    check("only slot in use: All rooms are busy", status == 503 and "All rooms are busy" in body["detail"], body)
    check("private room needs the code", call("POST", f"/rooms/{room['id']}/join", {"team": "t"}, b)[0] == 403)
    check("wrong code: 404", call("POST", "/rooms/code/AAAAAA/join", {"team": "t"}, b)[0] == 404)
    status, bob_join = call("POST", f"/rooms/code/{room['code']}/join", {"team": "t"}, b)
    check("bob_2 joins by code", status == 200 and bob_join["room"]["players"] == 2, bob_join)
    check("Alice is owner, bob_2 is not", bob_join["room"]["is_owner"] is False and bob_join["room"]["owner"] == "Alice", bob_join["room"])
    check("only the owner starts", call("POST", f"/rooms/{room['id']}/start", token=b)[0] == 403)
    check("start waits for someone on the host", call("POST", f"/rooms/{room['id']}/start", token=a)[0] == 409)
    beat(room["id"], players=[(a_id, "t"), (b_id, "swat")])
    status, details = call("GET", f"/rooms/{room['id']}", token=a)
    check("host's teams and connections shown", [(m["nick"], m["team"], m["connected"]) for m in details["members"]]
          == [("Alice", "t", True), ("bob_2", "swat", True)], details)
    check("Alice starts the match", call("POST", f"/rooms/{room['id']}/start", token=a)[0] == 200)
    status, answer = beat(room["id"], players=[(a_id, "t"), (b_id, "swat")])
    check("host is told to start", answer["room"]["start"] is True, answer)
    beat(room["id"], state="playing", players=[(a_id, "t"), (b_id, "swat")])
    status, answer = beat(room["id"], state="playing", players=[(a_id, "t"), (b_id, "swat")])
    check("start is not repeated", answer["room"]["start"] is False, answer)
    status, presence = call("GET", "/presence", token=b)
    check("Alice shows In match", presence["friends"][0]["status"] == "in_match", presence)
    beat(room["id"], state="over", players=[(a_id, "t", 7), (b_id, "swat", 2)], match=1)
    beat(room["id"], state="over", players=[(a_id, "t", 7), (b_id, "swat", 2)], match=1)   # reported twice: paid once
    # The host says it played on Easy (the room's Hard may have been set after the start): that match pays nothing.
    beat(room["id"], state="over", players=[(a_id, "t", 7), (b_id, "swat", 2)], match=2, difficulty="Easy")
    beat(room["id"], state="lobby", players=[(a_id, "t"), (b_id, "swat")])
    status, details = call("GET", f"/rooms/{room['id']}", token=a)
    check("after the match: waiting again", details["status"] == "waiting", details)

    print("invites")
    status, carol = call("POST", "/auth/register", {"nick": "carol", "password": "carol-pass"})
    c = carol["token"]
    check("cannot invite a stranger", call("POST", f"/rooms/{room['id']}/invite", {"user_id": carol["user"]["id"]}, a)[0] == 403)
    call("POST", "/friends/requests", {"nick": "carol"}, a)
    call("POST", "/friends/requests", {"nick": "Alice"}, c)   # asking back makes them friends
    check("invite a friend", call("POST", f"/rooms/{room['id']}/invite", {"user_id": carol["user"]["id"]}, a)[0] == 200)
    status, invites = call("GET", "/invites", token=c)
    check("carol sees the invitation", invites["invites"][0]["from"] == "Alice" and invites["invites"][0]["room_name"] == "Alice's room", invites)
    status, rooms = call("GET", "/rooms", token=c)
    check("invited carol sees the private room", len(rooms["rooms"]) == 1, rooms)
    status, carol_join = call("POST", f"/invites/{invites['invites'][0]['id']}/accept", {"team": "t"}, c)
    check("carol joins the Terrorists (2 of 2)", status == 200 and [m["team"] for m in carol_join["room"]["members"] if m["nick"] == "carol"]
          == ["t"], carol_join)
    status, dave = call("POST", "/auth/register", {"nick": "dave", "password": "dave-pass"})
    status, dave_join = call("POST", f"/rooms/code/{room['code']}/join", {"team": "t"}, dave["token"])
    check("Terrorists full: dave goes to SWAT", status == 200 and [m["team"] for m in dave_join["room"]["members"] if m["nick"] == "dave"]
          == ["swat"], dave_join)
    status, eve = call("POST", "/auth/register", {"nick": "eve", "password": "eve-pass1"})
    status, eve_join = call("POST", f"/rooms/code/{room['code']}/join", {"team": "swat"}, eve["token"])
    check("both teams full: eve watches", status == 200 and [m["team"] for m in eve_join["room"]["members"] if m["nick"] == "eve"]
          == ["spectator"], eve_join)
    call("POST", f"/rooms/{room['id']}/leave", token=dave["token"])
    call("POST", f"/rooms/{room['id']}/leave", token=eve["token"])

    print("leaving and closing")
    check("Alice leaves", call("POST", f"/rooms/{room['id']}/leave", token=a)[0] == 200)
    status, details = call("GET", f"/rooms/{room['id']}", token=b)
    check("bob_2 is the owner now", details["owner"] == "bob_2" and details["is_owner"], details)
    status, answer = beat(room["id"], players=[(b_id, "swat")])
    check("host no longer lists Alice", [m["nick"] for m in answer["room"]["members"]] == ["bob_2", "carol"], answer)
    check("bob_2 closes the room", call("DELETE", f"/rooms/{room['id']}", token=b)[0] == 200)
    status, answer = beat(room["id"])
    check("host is told the room is gone", answer == {"has_room": False}, answer)
    status, health = call("GET", "/health")
    check("slot free again", health["rooms_free"] == 1 and health["servers"] == 1, health)

    print("time online in the game")
    call("GET", "/presence", token=c)   # carol's game is open (in the menus)
    status, before = call("GET", "/players/played?nicks=carol,nobody", token=c)
    check("unknown names left out", status == 200 and [p["nick"] for p in before["players"]] == ["carol"], before)
    had = before["players"][0]["played"]
    time.sleep(2.2)
    status, mine = call("GET", "/presence", token=c)
    check("time in the menus counts too, and the game hears its own total", 2 <= mine["played"] - had <= 3, mine)
    status, after = call("GET", "/players/played?nicks=carol", token=c)
    check("others see it", after["players"][0]["played"] == mine["played"], after)
    status, friends = call("GET", "/friends", token=a)
    check("friends show their time online", any(f["nick"] == "carol" and f["played"] == mine["played"] for f in friends["friends"]), friends)
    check("so does the account itself (/me)", call("GET", "/me", token=c)[1]["played"] == mine["played"])
    time.sleep(0.5)
    call("GET", "/presence?playing=1", token=c)
    check("in a match it goes on counting", call("GET", "/me", token=c)[1]["played"] >= mine["played"])

    print("the bots' knowledge")
    flat = lambda *cells: [v for cell in cells for v in cell]
    status, known = call("GET", "/bot-knowledge/dune")
    check("knowledge starts empty", status == 200 and known["stand"] == [] and known["kill"] == [] and known["matches"] == 0, known)
    check("unknown map: 404", call("GET", "/bot-knowledge/nowhere")[0] == 404)
    check("a player's upload needs a login", call("POST", "/bot-knowledge", {"map": "dune", "cells": flat([0, 1, 3, 0, 4, 2, 2, 0])})[0] == 401)
    check("bad cells refused", call("POST", "/bot-knowledge", {"map": "dune", "cells": [0, 1, 3]}, c)[0] == 422)
    check("too heavy a cell refused", call("POST", "/bot-knowledge", {"map": "dune", "cells": flat([0, 1, 3, 0, 4, 99, 0, 0])}, c)[0] == 422)
    status, sent = call("POST", "/bot-knowledge", {"map": "dune", "mode": "solo",
                                                   "cells": flat([0, 1, 3, 0, 4, 2, 2, 0], [1, 0, -5, 0, 7, 10, 0, 0])}, c)
    check("a player's game sends what people did", status == 200 and sent["cells"] == 2, sent)
    check("one upload a minute per player", call("POST", "/bot-knowledge", {"map": "dune", "cells": flat([0, 0, 1, 0, 1, 1, 0, 0])}, c)[0] == 429)
    internal_key = hmac.new(JOIN_SECRET.encode(), b"lowstrike-internal", hashlib.sha256).hexdigest()
    status, sent = call("POST", "/internal/bot-knowledge", {"map": "dune", "mode": "online",
                                                            "cells": flat([0, 1, 3, 0, 4, 4, 0, 4], [0, 1, 9, 0, 9, 1, 1, 0])},
                        base=CONTROL, headers={"X-Internal-Key": internal_key})
    check("a game host sends what people did", status == 200 and sent["cells"] == 2, sent)
    check("game hosts need the key", call("POST", "/internal/bot-knowledge", {"map": "dune", "cells": []}, base=CONTROL,
                                          headers={"X-Internal-Key": "0" * 64})[0] == 403)
    status, known = call("GET", "/bot-knowledge/dune")
    kills = sorted([known["kill"][i:i + 7] for i in range(0, len(known["kill"]), 7)], key=lambda k: -k[4])
    stands = [known["stand"][i:i + 5] for i in range(0, len(known["stand"]), 5)]
    # cell 3,0,4: the player's 2 kills count half (1, shot east) + the host's 4 (shot north) = 5, mostly north
    check("both games add up (a player's counts half)", known["matches"] == 2 and len(kills) == 2 and kills[0][:5] == [0, 3, 0, 4, 1.0]
          and kills[1][4] == 0.2 and abs(kills[0][5] - 0.243) < 0.01 and abs(kills[0][6] - 0.97) < 0.01, known)
    check("where people stood", stands == [[1, -5, 0, 7, 1.0]], known)
    status, same = call("GET", "/internal/bot-knowledge/dune", base=CONTROL, headers={"X-Internal-Key": internal_key})
    check("game hosts read the same knowledge", status == 200 and same["kill"] == known["kill"], same)

    print("player styles (bots that copy players)")
    key = {"X-Internal-Key": internal_key}
    way = {"site": "B", "points": [0, 0, 0, 0, 5, 0, 1, 2.5, 10, 0, 3, 9], "lookX": 1, "lookZ": 0, "hold": 4, "crouch": True}
    style = {"v": 1, "t": {"rounds": 3, "siteA": 0, "siteB": 2, "paths": [way], "buys": [9, 3], "armor": 3, "helmet": 1, "kit": 0,
                           "kills": [10, 0, 3, 0, 1], "killCount": 1, "headshots": 1},
             "swat": {"rounds": 0, "paths": []}}
    status, answer = call("GET", f"/internal/tactics/dune?users={a_id}", base=CONTROL, headers=key)
    check("no styles yet", status == 200 and answer["players"] == [] and answer["others"] == [], answer)
    check("styles: game hosts need the key", call("GET", "/internal/tactics/dune", base=CONTROL, headers={"X-Internal-Key": "0" * 64})[0] == 403)
    check("styles: unknown map 404", call("GET", "/tactics/nowhere")[0] == 404)
    bad = dict(style, t=dict(style["t"], paths=[dict(way, points=[1, 2, 3])]))
    status, sent = call("POST", "/internal/tactics", {"map": "dune", "players": [
        {"user_id": a_id, "data": style}, {"user_id": b_id, "data": bad}, {"user_id": "nobody", "data": style},
        {"user_id": a_id, "data": {"t": {"paths": [{"points": [0, 0, 0, float("nan")] * 2}]}}}]}, base=CONTROL, headers=key)
    check("a game host keeps its players' styles (bad ones and unknown accounts left out)", status == 200 and sent["kept"] == 1, sent)
    far = dict(way, points=[9999, 0, 0, 0, 5, 0, 1, 999], hold=500, site="C", lookX=7)
    call("POST", "/internal/tactics", {"map": "dune", "players": [{"user_id": b_id, "data": {"t": {"rounds": 1, "paths": [far] * 12}}}]},
         base=CONTROL, headers=key)
    status, answer = call("GET", f"/internal/tactics/dune?users={a_id}", base=CONTROL, headers=key)
    mine = answer["players"][0]["data"] if answer.get("players") else {}
    check("a player's style comes back as sent", status == 200 and len(answer["players"]) == 1 and answer["players"][0]["user_id"] == a_id
          and mine["t"]["paths"][0] == way and mine["t"]["buys"] == [9, 3] and mine["t"]["siteB"] == 2, answer)
    check("others for the bots leave out the room's players", len(answer["others"]) == 1, answer)
    b_way = answer["others"][0]["t"]["paths"] if answer["others"] else []
    check("numbers are kept in range, at most 8 ways", len(b_way) == 8 and b_way[0]["points"][0] == 2000 and b_way[0]["points"][7] == 300
          and b_way[0]["hold"] == 120 and b_way[0]["site"] == "" and b_way[0]["lookX"] == 1, b_way[:1])
    status, public = call("GET", "/tactics/dune")
    check("anyone gets styles without names", status == 200 and len(public["others"]) == 2 and "user_id" not in json.dumps(public), public)

    print("reviews")
    site = {"Origin": "https://lowstrike.lokvetia.com"}
    review = {"nick": "carol", "password": "carol-pass", "rating": 5, "text": "Great game,   really fun!\n\n\n\nThe bots are tough.", "lang": "en"}
    status, listed = call("GET", "/reviews")
    check("no reviews yet", status == 200 and listed["count"] == 0 and listed["reviews"] == [] and listed["average"] is None, listed)
    check("wrong password: no review", call("POST", "/reviews", dict(review, password="nope-nope"), headers=site)[0] == 401)
    check("an unknown nickname: no review", call("POST", "/reviews", dict(review, nick="nobody"), headers=site)[0] == 401)
    check("other websites cannot write", call("POST", "/reviews", review, headers={"Origin": "https://evil.example"})[0] == 403)
    check("links refused", call("POST", "/reviews", dict(review, text="Cheap skins at www.spam-site.com"), headers=site)[0] == 422)
    check("1 to 5 stars", call("POST", "/reviews", dict(review, rating=6), headers=site)[0] == 422)
    check("a few words at least", call("POST", "/reviews", dict(review, text="ok"), headers=site)[0] == 422)
    status, posted = call("POST", "/reviews", review, headers=site)
    check("carol writes a review", status == 200 and posted["replaced"] is False and posted["nick"] == "carol", posted)
    status, posted = call("POST", "/reviews", dict(review, nick="CAROL", rating=4, text="Changed my mind: <b>4 stars</b>"), headers=site)
    check("a second review replaces the first", status == 200 and posted["replaced"] is True, posted)
    status, posted = call("POST", "/reviews", {"nick": "bob_2", "password": "Hunter2hunter", "rating": 3, "text": "Nice maps, more please."},
                          headers=site)
    check("bob_2 writes one too", status == 200, posted)
    status, listed = call("GET", "/reviews")
    check("reviews: newest first, count and average", listed["count"] == 2 and listed["average"] == 3.5
          and [r["nick"] for r in listed["reviews"]] == ["bob_2", "carol"], listed)
    check("the text stays plain text", listed["reviews"][1]["text"] == "Changed my mind: <b>4 stars</b>", listed)
    status, posted = call("POST", "/reviews", dict(review, rating=5), headers=site)
    status, listed = call("GET", "/reviews")
    check("spaces and blank lines tidied", listed["reviews"][0]["text"] == "Great game, really fun!\n\nThe bots are tough.", listed)
    status, headers = headers_of("GET", "/reviews", {"Origin": "https://anyone.example"})
    check("anyone may read (CORS)", headers.get("access-control-allow-origin") == "*", headers)
    status, headers = headers_of("OPTIONS", "/reviews", {"Origin": "https://lowstrike.lokvetia.com", "Access-Control-Request-Method": "POST"})
    check("the website may write (CORS)", status in (200, 204) and headers.get("access-control-allow-origin") == "https://lowstrike.lokvetia.com"
          and "POST" in headers.get("access-control-allow-methods", ""), headers)
    status, headers = headers_of("OPTIONS", "/reviews", {"Origin": "https://evil.example", "Access-Control-Request-Method": "POST"})
    check("other websites may not (CORS)", "access-control-allow-origin" not in headers, headers)

    print("the browser version: the API from the website, online rooms over a WebSocket")
    status, headers = headers_of("OPTIONS", "/me", {"Origin": "https://lowstrike.lokvetia.com", "Access-Control-Request-Method": "GET",
                                                   "Access-Control-Request-Headers": "authorization,x-game-version"})
    check("the website's page may call the API with a login", status == 200 and headers.get("access-control-allow-origin") == "https://lowstrike.lokvetia.com"
          and "authorization" in headers.get("access-control-allow-headers", "").lower(), headers)
    status, headers = headers_of("OPTIONS", "/me", {"Origin": "https://evil.example", "Access-Control-Request-Method": "GET"})
    check("other websites' pages may not", "access-control-allow-origin" not in headers, headers)
    host = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)   # stands in for room-1's game host (UDP 27015)
    host.bind(("127.0.0.1", 27015))
    host.settimeout(5)
    try:
        with ws_connect(f"ws://127.0.0.1:{PORT}/rooms/ws/room-1", origin="https://lowstrike.lokvetia.com", open_timeout=5) as link:
            link.send(b"hello")
            data, sender = host.recvfrom(2048)
            check("a browser's message reaches the room's game host as one UDP packet", data == b"hello" and sender[0] == "127.0.0.1", (data, sender))
            host.sendto(b"ewelcome", sender)
            check("and the host's answer comes back as one message", link.recv(timeout=5) == b"ewelcome")
            link.send(b"x" * 1401)
            link.send(b"after")
            check("a packet over 1400 bytes is dropped", host.recvfrom(2048)[0] == b"after")
    finally:
        host.close()
    for path, origin, name in (("/rooms/ws/room-9", "https://lowstrike.lokvetia.com", "no such room slot"),
                               ("/rooms/ws/room-1", "https://evil.example", "another website's page")):
        try:
            with ws_connect(f"ws://127.0.0.1:{PORT}{path}", origin=origin, open_timeout=5) as link:
                link.recv(timeout=5)
            refused = False
        except Exception:
            refused = True
        check(f"{name}: no link", refused)

    print("tokens")
    status, mine = call("GET", "/tokens", token=a)
    check("a room's match pays its players once, times its Hard bots (x1.5): Alice's 7 kills and the win; the one played on Easy nothing",
          status == 200 and mine["tokens"] == 18 and mine["owned"] == [], mine)
    check("bob_2 lost: his 2 kills x1.5", call("GET", "/tokens", token=b)[1]["tokens"] == 3)
    match = {"kills": 10, "won": True, "rounds": 8, "seconds": 600}
    check("a match too short to be real is refused", call("POST", "/tokens/match", dict(match, seconds=30), a)[0] == 422)
    status, paid = call("POST", "/tokens/match", dict(match, difficulty="Easy"), a)
    check("Easy bots pay nothing (x0)", status == 200 and paid["earned"] == 0 and paid["worth"] == 0 and paid["tokens"] == 18
          and paid["today"] == 0, paid)
    status, paid = call("POST", "/tokens/match", match, a)
    check("own match, no difficulty said (an older game): as Normal, 10 kills and the win", status == 200
          and paid["earned"] == 15 and paid["tokens"] == 33 and paid["today"] == 15, paid)
    status, paid = call("POST", "/tokens/match", dict(match, kills=3, won=False, difficulty="Extreme"), a)
    check("Extreme bots pay double", paid["earned"] == 6 and paid["tokens"] == 39, paid)
    status, paid = call("POST", "/tokens/match", dict(match, kills=40, difficulty="Hard"), a)
    check("no limit a day (1.22.5): 40 kills and the win on Hard pay all 68", paid["earned"] == 68
          and paid["tokens"] == 107 and paid["today"] == 89, paid)
    status, paid = call("POST", "/tokens/match", match, a)
    check("and the next match pays in full too", paid["earned"] == 15 and paid["tokens"] == 122 and paid["today"] == 104, paid)
    check("a 1.22.5 game is told there is no limit (0)",
          call("GET", "/tokens", token=a, headers={"X-Game-Version": "1.22.5"})[1]["day_limit"] == 0)
    check("an older game still reads 40 (its text says 'up to N a day')", call("GET", "/tokens", token=a)[1]["day_limit"] == 40)
    easy = [call("POST", "/tokens/match", dict(match, difficulty="Easy"), a)[0] for _ in range(12)]
    check("Easy matches (nothing to pay) do not use up the 12 reports an hour", easy == [200] * 12
          and call("POST", "/tokens/match", match, a)[0] == 200, easy)
    check("a skin that is not for sale", call("POST", "/tokens/buy", {"weapon": "ak47", "skin": "Arctic"}, a)[0] == 404)
    check("137 tokens are not enough for the karambit (400)",
          call("POST", "/tokens/buy", {"weapon": "knife", "skin": "karambit"}, a)[0] == 409)


    print("passwords, logout, deletion, limits")
    check("change password needs the old one", call("POST", "/me/password", {"old_password": "x", "new_password": "new-secret-pass"}, a)[0] == 401)
    check("change password", call("POST", "/me/password", {"old_password": "secret-pass", "new_password": "new-secret-pass"}, a)[0] == 200)
    check("the other login was ended", call("GET", "/me", token=again["token"])[0] == 401)
    check("old password no longer works", call("POST", "/auth/login", {"nick": "Alice", "password": "secret-pass"})[0] == 401)
    check("log out", call("POST", "/auth/logout", token=a)[0] == 200)
    check("token dead after log out", call("GET", "/me", token=a)[0] == 401)
    check("delete needs the password", call("DELETE", "/me", {"password": "wrong"}, b)[0] == 401)
    check("bob_2 deletes the account", call("DELETE", "/me", {"password": "Hunter2hunter"}, b)[0] == 200)
    check("bob_2 can no longer log in", call("POST", "/auth/login", {"nick": "bob_2", "password": "Hunter2hunter"})[0] == 401)
    status, found = call("GET", "/players?search=bob", token=c)
    check("bob_2 is gone from search", found["players"] == [], found)
    status, listed = call("GET", "/reviews")
    check("bob_2's review went with the account", [r["nick"] for r in listed["reviews"]] == ["carol"], listed)
    codes = [call("POST", "/auth/login", {"nick": "carol", "password": f"wrong-{i}"})[0] for i in range(9)]
    check("wrong passwords get limited", codes[-1] == 429, codes)


def run_admin():
    global c   # carol logs in again after resetting her password
    print("admin panel (the server started again, with Alice on ADMIN_NICKS)")
    a = call("POST", "/auth/login", {"nick": "Alice", "password": "new-secret-pass"})[1]["token"]
    c = call("POST", "/auth/login", {"nick": "carol", "password": "carol-pass"})[1]["token"]
    check("Alice is an admin now", call("GET", "/me", token=a)[1]["admin"] is True)
    check("carol is not", call("GET", "/me", token=c)[1]["admin"] is False)
    check("an admin's name without an account cannot be signed up",
          call("POST", "/auth/register", {"nick": "Ghost_Admin", "password": "secret-pass"})[0] == 409)
    check("not an admin: 403", call("GET", "/admin/player?nick=Alice", token=c)[0] == 403)
    check("not an admin cannot give tokens", call("POST", "/admin/tokens", {"nick": "carol", "amount": 500}, c)[0] == 403)
    status, found = call("GET", "/admin/player?nick=CAROL", token=a)
    check("find a player (any case)", status == 200 and found["nick"] == "carol" and found["owned"] == []
          and found["shop"] == call("GET", "/tokens", token=c)[1]["shop"] and "created_at" in found, found)
    had = found["tokens"]
    check("no such player: 404", call("GET", "/admin/player?nick=nobody_here", token=a)[0] == 404)
    status, given = call("POST", "/admin/tokens", {"nick": "carol", "amount": 100}, a)
    check("give 100 tokens", status == 200 and given["tokens"] == had + 100, given)
    status, taken = call("POST", "/admin/tokens", {"nick": "carol", "amount": -100000}, a)
    check("take more than there is: 0", status == 200 and taken["tokens"] == 0, taken)
    check("0 tokens refused", call("POST", "/admin/tokens", {"nick": "carol", "amount": 0}, a)[0] == 422)
    check("too many at once refused", call("POST", "/admin/tokens", {"nick": "carol", "amount": 100001}, a)[0] == 422)
    status, gift = call("POST", "/admin/skins", {"nick": "carol", "weapon": "knife", "skin": "Classic Halloween", "owned": True}, a)
    check("give a skin", status == 200 and gift["owned"] == ["knife/Classic Halloween"] and gift["tokens"] == 0, gift)
    check("carol has it as her own", call("GET", "/tokens", token=c)[1]["owned"] == ["knife/Classic Halloween"])
    status, back = call("POST", "/admin/skins", {"nick": "carol", "weapon": "knife", "skin": "Classic Halloween", "owned": False}, a)
    check("take it back", status == 200 and back["owned"] == [], back)
    check("only shop skins", call("POST", "/admin/skins", {"nick": "carol", "weapon": "ak47", "skin": "Arctic"}, a)[0] == 404)
    status, log = call("GET", "/admin/log", token=a)
    check("every change is logged, newest first", status == 200 and [e["action"] for e in log["entries"]] == [
        "took knife/Classic Halloween", "gave knife/Classic Halloween", f"-100000 tokens ({had + 100} -> 0)",
        f"+100 tokens ({had} -> {had + 100})"] and all(e["admin"] == "Alice" and e["target"] == "carol" for e in log["entries"]), log)
    check("not an admin cannot read the log", call("GET", "/admin/log", token=c)[0] == 403)

    print("LAN pass (an admin's cheats as a LAN guest)")
    status, lan = call("POST", "/admin/lan-pass", token=a)
    check("an admin gets a LAN pass", status == 200 and len(lan["pass"]) > 20 and lan["seconds"] == 3600, lan)
    status, checked = call("POST", "/admin/lan-pass/check", {"pass": lan["pass"]})
    check("a LAN host checks it (no login needed): Alice, an admin", status == 200 and checked == {"admin": True, "nick": "Alice"}, checked)
    check("a made-up pass is no admin", call("POST", "/admin/lan-pass/check", {"pass": "made-up"})[1]["admin"] is False)
    check("not an admin: no pass", call("POST", "/admin/lan-pass", token=c)[0] == 403)

    print("promo codes (1.22.19)")
    check("only admins make them", call("POST", "/admin/promo", {"code": "merryxmas", "gives": "tokens/200"}, c)[0] == 403)
    check("only admins see them", call("GET", "/admin/promo", token=c)[0] == 403 and call("GET", "/admin/promo")[0] == 401)
    status, codes = call("POST", "/admin/promo", {"code": "merryxmas", "gives": "tokens/200"}, a)
    check("Alice makes merryxmas: 200 Tokens", status == 200 and [(p["code"], p["gives"], p["used"], p["most"], p["by"]) for p in codes["codes"]]
          == [("merryxmas", "tokens/200", 0, 0, "Alice")] and "ak47/Neon Cyan" in codes["items"], codes)
    before = call("GET", "/tokens", token=c)[1]["tokens"]
    check("no account, no present", call("POST", "/promo/use", {"code": "merryxmas"})[0] == 401)
    status, used = call("POST", "/promo/use", {"code": " MerryXmas "}, c)
    check("carol types it in: 200 Tokens", status == 200 and used["tokens"] == before + 200 and used["won"] == "tokens/200" and used["prize"] == 200, used)
    status, again = call("POST", "/promo/use", {"code": "merryxmas"}, c)
    check("once", status == 409 and again["detail"] == "You have used this promo code already."
          and call("GET", "/tokens", token=c)[1]["tokens"] == before + 200, again)
    check("no such code", call("POST", "/promo/use", {"code": "merry"}, c) == (404, {"detail": "There is no such promo code."}))
    check("not understood: 422", call("POST", "/promo/use", {"code": ["merryxmas"]}, c)[0] == 422)
    status, codes = call("POST", "/admin/promo", {"code": "wrap", "gives": "awp/Neon Cyan", "most": 1}, a)
    check("a wrap for one player", status == 200 and codes["codes"][0]["code"] == "wrap" and codes["codes"][1]["used"] == 1, codes)
    status, used = call("POST", "/promo/use", {"code": "wrap"}, c)
    check("carol has it", status == 200 and "awp/Neon Cyan" in used["owned"] and used["prize"] == 0, used)
    check("nobody else gets it", call("POST", "/promo/use", {"code": "wrap"}, a) == (410, {"detail": "This promo code is used up."}))
    status, left = call("POST", "/admin/promo/remove", {"id": codes["codes"][1]["id"]}, a)
    check("Alice ends merryxmas", status == 200 and [p["code"] for p in left["codes"]] == ["wrap"], left)
    check("it does not work any more", call("POST", "/promo/use", {"code": "merryxmas"}, a)[0] == 404)
    check("the panel's log has it all", [(e["target"], e["action"]) for e in call("GET", "/admin/log", token=a)[1]["entries"][:3]] == [
        ("merryxmas", "removed the promo code (used 1 time)"), ("wrap", "made a promo code: awp/Neon Cyan, for 1 player"),
        ("merryxmas", "made a promo code: 200 tokens")])
    call("POST", "/admin/skins", {"nick": "carol", "weapon": "awp", "skin": "Neon Cyan", "owned": False}, a)   # as she was, for what follows
    call("POST", "/admin/tokens", {"nick": "carol", "amount": -200}, a)

    print("buying skins")
    call("POST", "/admin/tokens", {"nick": "carol", "amount": 1000}, a)
    status, bought = call("POST", "/tokens/buy", {"weapon": "ak47", "skin": "Gold"}, c)
    check("carol buys the Gold AK-47 for 75", status == 200 and bought["tokens"] == 925 and bought["owned"] == ["ak47/Gold"], bought)
    check("buying it again costs nothing", call("POST", "/tokens/buy", {"weapon": "ak47", "skin": "Gold"}, c)[1]["tokens"] == 925)
    for weapon, skin in (("ak47", "Halloween"), ("m4a1", "Halloween"), ("knife", "Classic Halloween"), ("rpg", "Web")):
        check(f"the Halloween skins are not sold any more (1.22.6): {weapon}/{skin}",
              call("POST", "/tokens/buy", {"weapon": weapon, "skin": skin}, c)[0] == 404)
    status, bought = call("POST", "/tokens/buy", {"weapon": "ak47", "skin": "Pink Scribble"}, c)
    check("and they cost nothing: the Pink Scribble AK-47 for 75 leaves 850", status == 200 and bought["tokens"] == 850
          and bought["owned"] == ["ak47/Gold", "ak47/Pink Scribble"], bought)
    status, bought = call("POST", "/tokens/buy", {"weapon": "deagle", "skin": "digle"}, c)
    check("and the digle Desert Eagle for 750", status == 200 and bought["tokens"] == 100, bought)
    check("100 are not enough for nogektestskin (1000)", call("POST", "/tokens/buy", {"weapon": "knife", "skin": "nogektestskin"}, c)[0] == 409)
    prices = {(i["weapon"], i["skin"]): i["price"] for i in bought["shop"]}
    weapons = ("knife", "glock", "usp", "tec9", "m1911", "deagle", "uzi", "mp5", "shotgun", "ak47", "m4a1", "awp", "rpg", "svd")
    neon = {(w, f"Neon {c}"): 100 if w == "knife" else 90 for w in weapons for c in ("Cyan", "Pink", "Green", "Yellow")}
    neon.update({(w, look): 100 if w == "knife" else 75 for w in weapons for look in ("Gold", "Pink Scribble")})
    stickers = {("sticker", letter): 10 for letter in "ABCDEFGHIJKLMNOPQRSTUVWXYZ"}
    characters = {("character", name): 3000 for name in ("Santa Claus", "Christmas Elf", "Grinch")}
    ice = {("character", "Ice Mummy"): 10000, ("m4a1", "Ice"): 1500, ("glove", "ice"): 1000}   # nominal: the Ice case's own
    check("the shop's prices", prices == {("ak47", "Halloween"): 150, ("m4a1", "Halloween"): 150, ("knife", "Classic Halloween"): 500,
                                          ("knife", "karambit"): 400, ("knife", "Balisong"): 750, ("knife", "Gold Karambit"): 1000,
                                          ("knife", "Gold Balisong"): 1000, ("awp", "AWP_1skin"): 100, ("knife", "nogektestskin"): 1000, ("deagle", "digle"): 750,
                                          ("rpg", "Web"): 400, ("awp", "AWPOLD"): 750, ("shotgun", "Candy Cane Shotgun"): 1500,
                                          **neon, **stickers, **characters, **ice}, prices)
    call("POST", "/admin/tokens", {"nick": "carol", "amount": 10000}, a)
    for weapon, skin in [*characters, *ice]:
        check(f"the Ice case's prizes are not sold (1.22.7), not even for 10100 Tokens: {weapon}/{skin}",
              call("POST", "/tokens/buy", {"weapon": weapon, "skin": skin}, c)[0] == 404)
    status, kept = call("POST", "/admin/tokens", {"nick": "carol", "amount": -10000}, a)
    check("and nothing was taken or given for them", status == 200 and kept["tokens"] == bought["tokens"]
          and kept["owned"] == bought["owned"], kept)

    print("cases")
    new_game = {"X-Game-Version": "1.22.5"}   # the Old case needs 1.22.5 (Gold and Pink Scribble are free in older games)
    cases = {k["id"]: k for k in call("GET", "/tokens", token=c, headers=new_game)[1]["cases"]}
    check("two cases (the Halloween one is gone): neon 85, old 120",
          {k: (v["price"], len(v["items"])) for k, v in cases.items()} == {"neon": (85, 56), "old": (120, 32)}, cases)
    check("a game before 1.22.5 is not offered the old case", [k["id"] for k in bought["cases"]] == ["neon"], bought["cases"])
    check("the Halloween case cannot be opened any more", call("POST", "/tokens/open", {"case": "halloween"}, c)[0] == 404)
    check("nor can it open it", call("POST", "/tokens/open", {"case": "old"}, c)[0] == 426)
    check("no such case", call("POST", "/tokens/open", {"case": "gold"}, c)[0] == 404)
    check("100 tokens are not enough for the old case (120)", call("POST", "/tokens/open", {"case": "old"}, c, headers=new_game)[0] == 409)
    call("POST", "/admin/tokens", {"nick": "carol", "amount": 2000}, a)
    status, opened = call("POST", "/tokens/open", {"case": "neon"}, c)
    check("a neon case gives a neon skin for 85, hers now", status == 200 and opened["won"] in cases["neon"]["items"]
          and opened["won"] in opened["owned"] and opened["tokens"] == 2015, opened)
    for item in cases["old"]["items"]:
        if item != "knife/karambit":   # an admin gives carol every skin of the old case but the karambit
            weapon, skin = item.split("/", 1)
            call("POST", "/admin/skins", {"nick": "carol", "weapon": weapon, "skin": skin, "owned": True}, a)
    status, opened = call("POST", "/tokens/open", {"case": "old"}, c, headers=new_game)
    check("the old case gives the one skin carol has not got: the karambit", status == 200 and opened["won"] == "knife/karambit"
          and opened["tokens"] == 1895, opened)
    status, again = call("POST", "/tokens/open", {"case": "old"}, c, headers=new_game)
    check("then it does not open (and costs nothing)", status == 409 and call("GET", "/tokens", token=c)[1]["tokens"] == 1895, again)

    print("the Ice case (1.22.7)")
    ice_game = {"X-Game-Version": "1.22.7"}
    six = ["character/Ice Mummy", "character/Grinch", "character/Santa Claus", "character/Christmas Elf", "m4a1/Ice", "glove/ice"]
    paid = {"tokens/100": 100, "tokens/250": 250, "tokens/500": 500, "tokens/1000": 1000}
    listed = {k["id"]: k for k in call("GET", "/tokens", token=c, headers=ice_game)[1]["cases"]}
    ice_case = listed.get("ice", {})
    check("a 1.22.7 game is offered it for 700, with each prize's chance (they add up to 100)", list(listed) == ["neon", "old", "ice"]
          and ice_case["price"] == 700 and ice_case["items"] == six + list(paid) and len(ice_case["odds"]) == 10
          and abs(sum(ice_case["odds"]) - 100) < 1e-9 and ice_case["odds"][0] == 1 and ice_case["odds"][4:6] == [20, 15], ice_case)
    check("and the other cases as an older game sees them (no odds)", {k: listed[k] for k in ("neon", "old")} == cases, listed)
    check("older games are not offered it", "ice" not in cases and [k["id"] for k in call("GET", "/tokens", token=c)[1]["cases"]] == ["neon"])
    status, body = call("POST", "/tokens/open", {"case": "ice"}, c, headers={"X-Game-Version": "1.22.6"})
    check("nor can they open it", status == 426 and body["detail"] == "Update Low Strike to open the Ice case."
          and call("POST", "/tokens/open", {"case": "ice"}, c)[0] == 426, body)
    dave = call("POST", "/auth/login", {"nick": "dave", "password": "dave-pass"})[1]["token"]
    status, body = call("POST", "/tokens/open", {"case": "ice"}, dave, headers=ice_game)
    check("dave has not got 700 Tokens", status == 409 and body["detail"] == "Not enough Tokens.", body)
    status, opened = call("POST", "/tokens/open", {"case": "ice"}, c, headers=ice_game)
    check("carol opens it for 700: one prize, hers to keep or Tokens paid at once", status == 200 and opened["won"] in ice_case.get("items", [])
          and opened["duplicate"] == "" and opened["prize"] == paid.get(opened["won"], 0) and opened["tokens"] == 1895 - 700 + opened["prize"]
          and (opened["won"] in opened["owned"]) == (opened["won"] in six), opened)
    for item in six:   # an admin gives her the rest
        weapon, skin = item.split("/", 1)
        call("POST", "/admin/skins", {"nick": "carol", "weapon": weapon, "skin": skin, "owned": True}, a)
    status, mine = call("GET", "/tokens", token=c, headers=ice_game)
    check("an admin can still give the Ice case's prizes", all(item in mine["owned"] for item in six), mine["owned"])
    status, opened = call("POST", "/tokens/open", {"case": "ice"}, c, headers=ice_game)
    check("with all six, an opening pays Tokens (and names the item it rolled first, if any)", status == 200
          and opened["won"] in paid and opened["prize"] == paid[opened["won"]] and opened["duplicate"] in six + [""]
          and opened["tokens"] == mine["tokens"] - 700 + opened["prize"] and opened["owned"] == mine["owned"], opened)

    print("the 1.22.8 boxes: the Knife box, the White box, the LS box, the Glove box; the shop's 1.22.8 skins")
    box_game = {"X-Game-Version": "1.22.8"}
    knives = ["knife/karambit", "knife/Balisong", "knife/Gold Karambit", "knife/Gold Balisong", "knife/nogektestskin",
              "knife/Crimson Karambit", "knife/Crimson Balisong", "knife/Bayonet", "knife/Kukri"]
    gloves = ["glove/shadow", "glove/skulls", "glove/rider"]
    new_items = {("knife", "Crimson Karambit"): 1500, ("knife", "Crimson Balisong"): 1500, ("m4a1", "Whiteout"): 1200,
                 ("deagle", "Whiteout"): 1000, ("usp", "Whiteout"): 900, ("awp", "Whiteout"): 1500, ("ak47", "Porcelain"): 1200,
                 ("glove", "white"): 1000, ("ak47", "Riptide"): 1200, ("glove", "ls"): 1500, ("knife", "Bayonet"): 1200,
                 ("knife", "Kukri"): 1200, ("glove", "shadow"): 1000, ("glove", "skulls"): 1200, ("glove", "rider"): 1500}
    new_skins = {("mp5", "Indigo Paisley"): 350, ("usp", "Ink Riot"): 400, ("glock", "Deep Contour"): 300,
                 ("glock", "Synthwave"): 450}
    status, mine = call("GET", "/tokens", token=c, headers=box_game)
    boxes = {k["id"]: k for k in mine["cases"]}
    check("a 1.22.8 game is offered the Knife box (600, no odds), the Glove box (500, no odds), the White box (500) and the LS box (400)",
          list(boxes) == ["neon", "old", "knife", "gloves", "ice", "white", "ls"] and boxes["knife"]["items"] == knives
          and boxes["gloves"]["items"] == gloves and "odds" not in boxes["knife"] and "odds" not in boxes["gloves"]
          and [boxes[k]["price"] for k in ("knife", "gloves", "white", "ls")] == [600, 500, 500, 400]
          and all(abs(sum(boxes[k]["odds"]) - 100) < 1e-9 for k in ("white", "ls")), boxes)
    prices = {(i["weapon"], i["skin"]): i["price"] for i in mine["shop"]}
    check("and the boxes' fifteen new items' prices, and the four new skins'",
          all(prices.get(item) == price for item, price in {**new_items, **new_skins}.items()), prices)
    older = call("GET", "/tokens", token=c, headers=ice_game)[1]
    check("a 1.22.7 game gets what it got before: no box, none of their items, none of the new skins",
          [k["id"] for k in older["cases"]] == ["neon", "old", "ice"]
          and not any((i["weapon"], i["skin"]) in {**new_items, **new_skins} for i in older["shop"]), older["cases"])
    for key, name in (("knife", "Knife box"), ("white", "White box"), ("ls", "LS box"), ("gloves", "Glove box")):
        status, body = call("POST", "/tokens/open", {"case": key}, c, headers=ice_game)
        check(f"a 1.22.7 game cannot open the {name}", status == 426 and body["detail"] == f"Update Low Strike to open the {name}.", body)
    check("the boxes' items are not sold", all(call("POST", "/tokens/buy", {"weapon": w, "skin": k}, c, headers=box_game)[0] == 404
                                                for w, k in new_items))
    status, body = call("POST", "/tokens/buy", {"weapon": "glock", "skin": "Deep Contour"}, c, headers=ice_game)
    check("a 1.22.7 game cannot buy a new skin", status == 426 and body["detail"] == "Update Low Strike to buy this skin.", body)
    call("POST", "/admin/tokens", {"nick": "carol", "amount": 2300}, a)
    status, shop = call("POST", "/tokens/buy", {"weapon": "glock", "skin": "Deep Contour"}, c, headers=box_game)
    check("a 1.22.8 game buys it for 300", status == 200 and "glock/Deep Contour" in shop["owned"], shop)
    had = call("GET", "/tokens", token=c)[1]
    status, from_box = call("POST", "/tokens/open", {"case": "knife"}, c, headers=box_game)
    knife = from_box.get("won", "")
    check("carol opens the Knife box for 600: a knife she had not got", status == 200 and knife in knives and knife not in had["owned"]
          and knife in from_box["owned"] and from_box["tokens"] == had["tokens"] - 600, from_box)
    status, white = call("POST", "/tokens/open", {"case": "white"}, c, headers=box_game)
    check("the White box for 500: one of its prizes", status == 200 and white["won"] in boxes["white"]["items"]
          and white["tokens"] == from_box["tokens"] - 500 + white["prize"], white)
    status, ls = call("POST", "/tokens/open", {"case": "ls"}, c, headers=box_game)
    check("the LS box for 400", status == 200 and ls["won"] in boxes["ls"]["items"] and ls["tokens"] == white["tokens"] - 400 + ls["prize"], ls)
    status, pair = call("POST", "/tokens/open", {"case": "gloves"}, c, headers=box_game)
    check("the Glove box for 500: a pair she had not got", status == 200 and pair["won"] in gloves and pair["won"] in pair["owned"]
          and pair["won"] not in ls["owned"] and pair["tokens"] == ls["tokens"] - 500, pair)

    print("every case with its chances, and Tokens in it (1.22.10)")
    odds_game = {"X-Game-Version": "1.22.10"}
    mine = call("GET", "/tokens", token=c, headers=odds_game)[1]
    listed = {k["id"]: k for k in mine["cases"]}
    check("a 1.22.10 game is told every case's chances, 100% each, with Tokens in every one, for the same prices",
          list(listed) == list(boxes) and all(len(k["odds"]) == len(k["items"]) and abs(sum(k["odds"]) - 100) < 1e-9
                                              and sum(i.startswith("tokens/") for i in k["items"]) == 4 for k in listed.values())
          and {k: v["price"] for k, v in listed.items()} == {k: v["price"] for k, v in boxes.items()}, mine["cases"])
    check("the same skins as before are in the four cases that had no chances", all([i for i in listed[k]["items"] if not i.startswith("tokens/")]
          == boxes[k]["items"] or sorted(i for i in listed[k]["items"] if not i.startswith("tokens/")) == sorted(boxes[k]["items"])
          for k in ("neon", "old", "knife", "gloves")), listed)
    check("a 1.22.9 game still gets them without", call("GET", "/tokens", token=c, headers={"X-Game-Version": "1.22.9"})[1]["cases"]
          == list(boxes.values()))
    call("POST", "/admin/tokens", {"nick": "carol", "amount": 5000}, a)

    def counts(answer):   # how many of each item a 1.22.10 game is told the account has
        return {**{item: 1 for item in answer["owned"]}, **{entry["item"]: entry["count"] for entry in answer["copies"]}}

    for key in ("neon", "old", "knife", "gloves"):
        had = call("GET", "/tokens", token=c, headers=odds_game)[1]
        status, got = call("POST", "/tokens/open", {"case": key}, c, headers=odds_game)
        won, now = got.get("won", ""), counts(had)
        if not won.startswith("tokens/"):
            now[won] = now.get(won, 0) + 1
        check(f"carol opens the {listed[key]['name']} for {listed[key]['price']}: a skin (one more, if she has it), or Tokens", status == 200
              and won in listed[key]["items"] and got["tokens"] == had["tokens"] - listed[key]["price"] + got["prize"]
              and got["prize"] == (int(won.split("/")[1]) if won.startswith("tokens/") else 0) and counts(got) == now
              and got["duplicate"] == "", got)
    check("an older game is not told how many", "copies" not in call("GET", "/tokens", token=c, headers={"X-Game-Version": "1.22.9"})[1])
    # Whatever knives the boxes gave: one karambit for the market below, as she had before them.
    for owned in (False, True):
        call("POST", "/admin/skins", {"nick": "carol", "weapon": "knife", "skin": "karambit", "owned": owned}, a)

    print("the market (1.22.8)")
    status, body = call("GET", "/market", token=c, headers=ice_game)
    check("a 1.22.7 game is told to update", status == 426 and body["detail"] == "Update Low Strike to use the market.", body)
    check("and so is an older one", call("POST", "/market/sell", {"item": "knife/karambit", "price": 1000}, c)[0] == 426)
    status, body = call("POST", "/market/sell", {"item": "knife/karambit", "price": 9}, c, headers=box_game)
    check("a price under 10 is refused", status == 422 and body["detail"] == "The price must be between 10 and 100000 Tokens.", body)
    check("a price as text or a fraction is not understood", [call("POST", "/market/sell", {"item": "knife/karambit", "price": p}, c,
                                                                   headers=box_game)[0] for p in ("1000", 999.5)] == [422, 422])
    status, body = call("POST", "/market/sell", {"item": "awp/Whiteout", "price": 900}, dave, headers=box_game)
    check("dave cannot sell what he has not got", status == 404 and body["detail"] == "You do not have that item.", body)
    status, put = call("POST", "/market/sell", {"item": "knife/karambit", "price": 1000}, c, headers=box_game)
    sale = put.get("listed")
    check("carol puts her karambit up for sale for 1000", status == 200 and "knife/karambit" not in put["owned"]
          and put["selling"] == ["knife/karambit"]
          and put["market"]["listings"] == [{"id": sale, "item": "knife/karambit", "price": 1000, "seller": "carol", "mine": True}], put)
    check("an older game's GET /tokens says so too", call("GET", "/tokens", token=c)[1]["selling"] == ["knife/karambit"])
    status, body = call("POST", "/tokens/buy", {"weapon": "knife", "skin": "karambit"}, c, headers=box_game)
    check("the shop does not sell it to her meanwhile", status == 409
          and body["detail"] == "You are selling that on the market. Cancel the sale to get it back.", body)
    status, seen = call("GET", "/market", token=dave, headers=box_game)
    check("dave sees it, with the tax and the limits", status == 200 and [(l["item"], l["price"], l["seller"], l["mine"]) for l in
          seen["market"]["listings"]] == [("knife/karambit", 1000, "carol", False)] and {k: seen["market"][k] for k in
          ("tax_percent", "min_price", "max_price", "max_listings")} == {"tax_percent": 10, "min_price": 10, "max_price": 100000,
                                                                       "max_listings": 30}, seen.get("market"))
    status, body = call("POST", "/market/buy", {"id": sale}, dave, headers=box_game)
    check("dave has not got 1000 Tokens", status == 409 and body["detail"] == "Not enough Tokens.", body)
    status, body = call("POST", "/market/buy", {"id": sale}, c, headers=box_game)
    check("carol cannot buy her own sale", status == 409 and body["detail"] == "That is your own sale.", body)
    call("POST", "/admin/tokens", {"nick": "dave", "amount": 1000}, a)
    carol_had, dave_had = call("GET", "/tokens", token=c)[1]["tokens"], call("GET", "/tokens", token=dave)[1]["tokens"]
    status, bought = call("POST", "/market/buy", {"id": sale}, dave, headers=box_game)
    check("dave buys it: 1000 from him, 900 to carol (the 10% tax goes to nobody)", status == 200 and bought["bought"] == "knife/karambit"
          and "knife/karambit" in bought["owned"] and bought["tokens"] == dave_had - 1000
          and call("GET", "/tokens", token=c)[1]["tokens"] == carol_had + 900, bought)
    status, body = call("POST", "/market/buy", {"id": sale}, a, headers=box_game)
    check("a second buyer: it was sold already", status == 404 and body["detail"] == "That item was sold already.", body)
    status, body = call("POST", "/market/cancel", {"id": sale}, c, headers=box_game)
    check("and carol cannot take it back now", status == 404 and body["detail"] == "That sale is over.", body)
    status, mine = call("GET", "/market", token=c, headers=box_game)
    check("carol's last sales", status == 200 and [{k: s[k] for k in ("item", "price", "tax", "got", "buyer")} for s in mine["market"]["sold"]]
          == [{"item": "knife/karambit", "price": 1000, "tax": 100, "got": 900, "buyer": "dave"}], mine.get("market"))
    check("a sale id too big for the database is not understood", call("POST", "/market/buy", {"id": 2 ** 63}, dave, headers=box_game)[0] == 422)
    status, put = call("POST", "/market/sell", {"item": knife, "price": 5000}, c, headers=box_game)
    status, back = call("POST", "/market/cancel", {"id": put.get("listed", 0)}, c, headers=box_game)
    check("carol takes a sale back: the knife is hers again", status == 200 and knife in back["owned"] and back["selling"] == [], back)

    print("an item more than once (1.22.10)")
    karambit = {"weapon": "knife", "skin": "karambit"}
    had = call("GET", "/tokens", token=c)[1]["tokens"]
    status, one = call("POST", "/tokens/buy", karambit, c, headers=odds_game)
    status, same = call("POST", "/tokens/buy", karambit, c, headers=odds_game)
    check("the shop sells carol a karambit for 400, and the same request again costs nothing", status == 200
          and one["tokens"] == same["tokens"] == had - 400 and counts(same)["knife/karambit"] == 1, same)
    status, two = call("POST", "/tokens/buy", {**karambit, "another": True}, c, headers=odds_game)
    check("asked for another, it sells her a second one", status == 200 and two["tokens"] == had - 800 and counts(two)["knife/karambit"] == 2, two)
    status, put = call("POST", "/market/sell", {"item": "knife/karambit", "price": 500}, c, headers=odds_game)
    check("she sells one of the two and keeps the other", status == 200 and counts(put)["knife/karambit"] == 1
          and put["selling"] == ["knife/karambit"], put)
    call("POST", "/admin/tokens", {"nick": "dave", "amount": 500}, a)
    status, body = call("POST", "/market/buy", {"id": put["listed"]}, dave, headers=box_game)
    check("dave has one: his 1.22.8 game is told so", status == 409 and body["detail"] == "You have that item already.", body)
    status, bought = call("POST", "/market/buy", {"id": put["listed"]}, dave, headers=odds_game)
    check("and with 1.22.10 he buys a second one", status == 200 and bought["bought"] == "knife/karambit" and counts(bought)["knife/karambit"] == 2, bought)


    print("password recovery by email")
    check("an email needs the password", call("POST", "/me/email", {"email": "carol@example.com", "password": "x"}, c)[0] == 401)
    check("not an email address", call("POST", "/me/email", {"email": "carol-at-example", "password": "carol-pass"}, c)[0] == 422)
    status, asked = call("POST", "/me/email", {"email": "carol@example.com", "password": "carol-pass", "lang": "de"}, c)
    check("carol adds an email: it waits for its code", status == 200 and asked["pending"] == "carol@example.com" and asked["email"] == "", asked)
    to, subject, code = next_mail()
    check("the code goes to that address, in her language", to == "carol@example.com" and "bestätigen" in subject and code, (to, subject))
    check("/me shows it waiting", call("GET", "/me", token=c)[1]["email_pending"] == "carol@example.com")
    check("a wrong code", call("POST", "/me/email/confirm", {"code": wrong(code)}, c)[0] == 422)
    status, confirmed = call("POST", "/me/email/confirm", {"code": code}, c)
    check("the right code confirms it", status == 200 and confirmed["email"] == "carol@example.com", confirmed)
    me = call("GET", "/me", token=c)[1]
    check("/me shows the email", me["email"] == "carol@example.com" and me["email_pending"] == "", me)

    status, answer = call("POST", "/auth/forgot", {"nick": "nobody_here"})
    check("forgot: an unknown nickname gets the usual answer, and no mail", status == 200 and answer["ok"] and next_mail(wait=1.5) is None, answer)
    status, same = call("POST", "/auth/forgot", {"nick": "CAROL", "lang": "en"})
    check("forgot: carol gets the same answer", status == 200 and same == answer, same)
    to, subject, code = next_mail()
    check("and a reset code at her email", to == "carol@example.com" and "reset" in subject and code, (to, subject))
    check("reset: a wrong code", call("POST", "/auth/reset", {"nick": "carol", "code": wrong(code), "new_password": "brand-new-pass"})[0] == 422)
    check("reset: a too short password", call("POST", "/auth/reset", {"nick": "carol", "code": code, "new_password": "short"})[0] == 422)
    status, reset = call("POST", "/auth/reset", {"nick": "carol", "code": code, "new_password": "brand-new-pass"})
    check("reset with the code logs her in", status == 200 and reset["user"]["nick"] == "carol" and reset["token"], reset)
    check("her other logins ended", call("GET", "/me", token=c)[0] == 401)
    c = reset["token"]
    check("the code works once", call("POST", "/auth/reset", {"nick": "carol", "code": code, "new_password": "another-pass"})[0] == 422)
    check("the new password logs in", call("POST", "/auth/login", {"nick": "carol", "password": "brand-new-pass"})[0] == 200)
    check("the old one does not", call("POST", "/auth/login", {"nick": "carol", "password": "carol-pass"})[0] == 401)
    call("POST", "/auth/forgot", {"nick": "carol"})
    to, subject, code = next_mail()
    for _ in range(5):
        call("POST", "/auth/reset", {"nick": "carol", "code": wrong(code), "new_password": "another-pass"})
    check("five wrong tries use the code up", call("POST", "/auth/reset", {"nick": "carol", "code": code, "new_password": "another-pass"})[0] == 422)
    check("an account without an email gets no mail", call("POST", "/auth/forgot", {"nick": "Alice"})[0] == 200 and next_mail(wait=1.5) is None)
    status, removed = call("POST", "/me/email", {"email": "", "password": "brand-new-pass"}, c)
    check("carol removes her email", status == 200 and removed["email"] == "" and call("GET", "/me", token=c)[1]["email"] == "", removed)

    print("an admin's recovery code (no email needed)")
    check("not an admin: no recovery code", call("POST", "/admin/recovery-code", {"nick": "Alice"}, c)[0] == 403)
    check("no such player", call("POST", "/admin/recovery-code", {"nick": "nobody_here"}, a)[0] == 404)
    status, made = call("POST", "/admin/recovery-code", {"nick": "CAROL"}, a)
    check("Alice (an admin) makes one for carol", status == 200 and made["nick"] == "carol" and len(made["code"]) == 8 and made["hours"] == 24, made)
    CODES_SEEN.append(made["code"])
    check("and no mail goes out", next_mail(wait=1.5) is None)
    status, reset = call("POST", "/auth/reset", {"nick": "carol", "code": made["code"], "new_password": "admin-given-pass"})
    check("carol sets her own new password with it", status == 200 and reset["user"]["nick"] == "carol", reset)
    c = reset["token"]
    check("and logs in with it", call("POST", "/auth/login", {"nick": "carol", "password": "admin-given-pass"})[0] == 200)
    entries = call("GET", "/admin/log", token=a)[1]["entries"]
    check("the admin log says a code was made (not which)", entries[0]["action"] == "made a recovery code" and entries[0]["target"] == "carol"
          and made["code"] not in str(entries), entries[0])


def run_christmas():
    print("the Christmas map's rooms (1.22.8; the server started again as a 1.22 server, for 1.22.7 and 1.22.8 games)")
    new, old = {"X-Game-Version": "1.22.8"}, {"X-Game-Version": "1.22.7"}
    a = call("POST", "/auth/login", {"nick": "Alice", "password": "new-secret-pass"})[1]["token"]
    c = call("POST", "/auth/login", {"nick": "carol", "password": "admin-given-pass"})[1]["token"]
    d = call("POST", "/auth/login", {"nick": "dave", "password": "dave-pass"})[1]["token"]
    settings = {"name": "Snow room", "map": "christmas", "team_size": 2, "difficulty": "Normal", "rounds": 5, "friendly_fire": False,
                "private": True, "team": "t"}
    beat(version="1.22.7")
    status, body = call("POST", "/rooms", settings, a, headers=old)
    check("a 1.22.7 game cannot make a room on the Christmas map", status == 426
          and body["detail"] == "Update Low Strike to play on the Christmas map.", body)
    status, body = call("POST", "/rooms", settings, a, headers=new)
    check("nor a 1.22.8 game while the game host is 1.22.7", status == 503
          and body["detail"] == "The game servers do not have the Christmas map yet. Pick another map.", body)
    beat(version="1.22.8")
    status, joined = call("POST", "/rooms", settings, a, headers=new)
    room = joined.get("room", {})
    check("a 1.22.8 game makes one when the game host is 1.22.8 too", status == 200 and room["map"] == "christmas", joined)
    status, answer = beat(version="1.22.8")
    check("the game host is told the map", answer["has_room"] and answer["room"]["map"] == "christmas", answer)
    status, body = call("POST", f"/rooms/code/{room['code']}/join", {"team": "t"}, c, headers=old)
    check("a 1.22.7 game cannot join it", status == 426 and body["detail"] == "Update Low Strike to play on the Christmas map.", body)
    status, body = call("POST", f"/rooms/code/{room['code']}/join", {"team": "t"}, c, headers=new)
    check("a 1.22.8 game can", status == 200 and body["room"]["players"] == 2, body)
    status, body = call("POST", f"/rooms/{room['id']}/join", {"team": "t", "code": room["code"]}, c, headers=old)
    check("nor can a member ask again from a 1.22.7 game", status == 426, body)
    check("back to Dune", call("PATCH", f"/rooms/{room['id']}", {"map": "dune"}, a, headers=new)[0] == 200)
    status, body = call("POST", f"/rooms/code/{room['code']}/join", {"team": "swat"}, d, headers=old)
    check("a 1.22.7 game joins it on Dune", status == 200, body)
    status, body = call("PATCH", f"/rooms/{room['id']}", {"map": "christmas"}, a, headers=new)
    check("the room cannot move to the Christmas map while a 1.22.7 game is in it", status == 409
          and body["detail"] == "Everyone in the room needs Low Strike 1.22.8 or newer to play on the Christmas map.", body)
    status, body = call("PATCH", f"/rooms/{room['id']}", {"map": "christmas"}, a, headers=old)
    check("nor can a 1.22.7 game move it there", status == 426, body)
    call("POST", f"/rooms/{room['id']}/leave", token=d, headers=old)
    beat(version="1.22.7")   # the game host started again from an older build
    status, body = call("PATCH", f"/rooms/{room['id']}", {"map": "christmas"}, a, headers=new)
    check("nor while its game host is 1.22.7", status == 409 and body["detail"] == "This room's game server does not have the Christmas map yet.", body)
    beat(version="1.22.8")
    status, body = call("PATCH", f"/rooms/{room['id']}", {"map": "christmas"}, a, headers=new)
    check("everyone on 1.22.8: it moves there", status == 200 and body["map"] == "christmas", body)
    check("the Christmas map has the bots' knowledge and styles", call("GET", "/bot-knowledge/christmas")[0] == 200
          and call("GET", "/tactics/christmas")[0] == 200)
    check("the room closes", call("DELETE", f"/rooms/{room['id']}", token=a, headers=new)[0] == 200)


def run_modes():
    print("Deathmatch, hide and seek (1.22.11) and the Street map (the bigger one, 1.22.18; on the same 1.22 server)")
    new, old, street = {"X-Game-Version": "1.22.11"}, {"X-Game-Version": "1.22.10"}, {"X-Game-Version": "1.22.18"}
    logins = [call("POST", "/auth/login", {"nick": nick, "password": word})[1]
              for nick, word in (("Alice", "new-secret-pass"), ("carol", "admin-given-pass"), ("dave", "dave-pass"))]
    a, c, d = (answer["token"] for answer in logins)
    a_id, c_id = (call("GET", "/me", token=token)[1]["id"] for token in (a, c))
    settings = {"name": "Many kills", "map": "dune", "team_size": 3, "difficulty": "Normal", "rounds": 5, "friendly_fire": False,
                "private": True, "team": "t", "mode": "deathmatch"}
    beat(version="1.22.10")
    status, body = call("POST", "/rooms", settings, a, headers=old)
    check("a 1.22.10 game cannot make a Deathmatch room", status == 426 and body["detail"] == "Update Low Strike to play Deathmatch.", body)
    status, body = call("POST", "/rooms", settings, a, headers=new)
    check("nor a 1.22.11 game while the game host is 1.22.10", status == 503
          and body["detail"] == "The game servers do not have Deathmatch yet. Pick another mode.", body)
    check("an unknown mode is refused", call("POST", "/rooms", dict(settings, mode="race"), a, headers=new)[0] == 422)
    status, answer = beat(version="1.22.11")
    status, joined = call("POST", "/rooms", settings, a, headers=new)
    room = joined.get("room", {})
    check("a 1.22.11 game makes one", status == 200 and room["mode"] == "deathmatch" and room["map"] == "dune", joined)
    status, answer = beat(version="1.22.11")
    check("the game host is told the mode", answer["has_room"] and answer["room"]["mode"] == "deathmatch", answer)
    status, body = call("POST", f"/rooms/code/{room['code']}/join", {"team": "swat"}, c, headers=old)
    check("a 1.22.10 game cannot join it", status == 426 and body["detail"] == "Update Low Strike to play Deathmatch.", body)
    status, body = call("POST", f"/rooms/code/{room['code']}/join", {"team": "swat"}, c, headers=new)
    check("a 1.22.11 game can", status == 200 and body["room"]["players"] == 2 and body["room"]["mode"] == "deathmatch", body)
    had = {nick: call("GET", "/tokens", token=token)[1]["tokens"] for nick, token in (("a", a), ("c", c))}
    beat(room["id"], "over", [(a_id, "t", 30, True), (c_id, "swat", 20, False)], match=1, difficulty="Normal", version="1.22.11", mode="deathmatch")
    got = {nick: call("GET", "/tokens", token=token)[1]["tokens"] - had[nick] for nick, token in (("a", a), ("c", c))}
    per_win = got["a"] - 15
    check("a kill in Deathmatch pays half a Token, and the winner's win", got["c"] == 10 and per_win > 0, got)
    beat(room["id"], "lobby", [(a_id, "t"), (c_id, "swat")], version="1.22.11")
    status, body = call("PATCH", f"/rooms/{room['id']}", {"mode": "hideseek", "rounds": 2}, a, headers=new)
    check("it changes to hide and seek, first to 2 points", status == 200 and body["mode"] == "hideseek" and body["rounds"] == 2, body)
    had = {nick: call("GET", "/tokens", token=token)[1]["tokens"] for nick, token in (("a", a), ("c", c))}
    beat(room["id"], "over", [(a_id, "t", 0, False), (c_id, "t", 2, True)], match=2, difficulty="Normal", version="1.22.11", mode="hideseek")
    got = {nick: call("GET", "/tokens", token=token)[1]["tokens"] - had[nick] for nick, token in (("a", a), ("c", c))}
    check("there the game host says who won, whatever their team", got == {"a": 0, "c": 2 + per_win}, got)
    beat(room["id"], "lobby", [(a_id, "t"), (c_id, "swat")], version="1.22.11")
    bomb = {"mode": "bomb", "map": "street"}
    status, body = call("PATCH", f"/rooms/{room['id']}", bomb, a, headers=new)
    check("a 1.22.11 game cannot move it to Street, which is another one since 1.22.18", status == 426
          and body["detail"] == "Update Low Strike to play on the Street map.", body)
    status, body = call("PATCH", f"/rooms/{room['id']}", bomb, a, headers={"X-Game-Version": "1.22.17"})
    check("nor a 1.22.17 game: its Street is the small one", status == 426
          and body["detail"] == "Update Low Strike to play on the Street map.", body)
    status, body = call("PATCH", f"/rooms/{room['id']}", bomb, a, headers=street)
    check("nor a 1.22.18 game while the game host is 1.22.11", status == 409
          and body["detail"] == "This room's game server does not have the Street map yet.", body)
    beat(room["id"], "lobby", [(a_id, "t"), (c_id, "swat")], version="1.22.18")
    status, body = call("PATCH", f"/rooms/{room['id']}", bomb, a, headers=street)
    check("nor while 1.22.11 games are in the room", status == 409
          and body["detail"] == "Everyone in the room needs Low Strike 1.22.18 or newer to play on the Street map.", body)
    for token, team in ((a, "t"), (c, "swat")):
        check("they come back with 1.22.18", call("POST", f"/rooms/code/{room['code']}/join", {"team": team}, token, headers=street)[0] == 200)
    status, body = call("PATCH", f"/rooms/{room['id']}", bomb, a, headers=street)
    check("then it moves to the bomb on Street", status == 200 and body["mode"] == "bomb" and body["map"] == "street", body)
    status, body = call("POST", f"/rooms/code/{room['code']}/join", {"team": "t"}, d, headers=new)
    check("a 1.22.11 game cannot join it there", status == 426 and body["detail"] == "Update Low Strike to play on the Street map.", body)
    check("what bots learn there is kept apart from the small Street's, which older games still ask for",
          all(call("GET", f"/{what}/{name}")[0] == 200 for what in ("bot-knowledge", "tactics") for name in ("street", "street_x2"))
          and call("GET", "/bot-knowledge/street_x2")[1]["map"] == "street_x2" and call("GET", "/bot-knowledge/dune_x2")[0] == 404)
    check("back to Dune", call("PATCH", f"/rooms/{room['id']}", {"map": "dune"}, a, headers=new)[0] == 200)
    status, body = call("POST", f"/rooms/code/{room['code']}/join", {"team": "t"}, d, headers=old)
    check("with the bomb on Dune a 1.22.10 game joins", status == 200, body)
    status, body = call("PATCH", f"/rooms/{room['id']}", {"mode": "hideseek"}, a, headers=new)
    check("then the mode cannot change", status == 409
          and body["detail"] == "Everyone in the room needs Low Strike 1.22.11 or newer to play Hide and seek.", body)
    check("the room closes", call("DELETE", f"/rooms/{room['id']}", token=a, headers=new)[0] == 200)
    long = {"kills": 140, "won": True, "rounds": 1, "seconds": 500, "difficulty": "Normal"}
    status, body = call("POST", "/tokens/match", dict(long, mode="deathmatch"), a, headers=new)
    check("140 kills alone in Deathmatch: paid for 60 of them", status == 200 and body["earned"] == 30 + per_win, body)
    check("140 kills with the bomb cannot have happened", call("POST", "/tokens/match", long, a, headers=new)[0] == 422)


def run_big_teams():
    print("An admin's room without the player limit (1.22.17: up to 99 in a team, 1.22.18: any number)")
    new, old = {"X-Game-Version": "1.22.17"}, {"X-Game-Version": "1.22.16"}
    logins = [call("POST", "/auth/login", {"nick": nick, "password": word})[1]
              for nick, word in (("Alice", "new-secret-pass"), ("carol", "admin-given-pass"), ("dave", "dave-pass"))]
    a, c, d = (answer["token"] for answer in logins)
    a_id, c_id = (call("GET", "/me", token=token)[1]["id"] for token in (a, c))
    settings = {"name": "Big match", "map": "dune", "terrorists": 30, "swat": 25, "difficulty": "Normal", "rounds": 5,
                "friendly_fire": False, "private": True, "team": "t", "mode": "bomb"}
    too_big = "The game servers cannot hold more than 10 players in a team yet."
    update = "This room has more than 10 players in a team: update Low Strike to join."
    beat(version="1.22.16")
    status, body = call("POST", "/rooms", settings, c, headers=new)
    check("not an admin: 10 in a team at most", status == 422 and body["detail"] == "Players in a team: 1 to 10.", body)
    status, body = call("POST", "/rooms", settings, a, headers=old)
    check("an admin needs a 1.22.17 game for more", status == 426 and body["detail"] == update, body)
    status, body = call("POST", "/rooms", settings, a, headers=new)
    check("and a 1.22.17 game host", status == 503 and body["detail"] == too_big, body)
    status, joined = call("POST", "/rooms", dict(settings, terrorists=5, swat=5), a, headers=new)
    room = joined.get("room", {})
    check("with 5 against 5 the older game host is good enough", status == 200, joined)
    status, body = call("PATCH", f"/rooms/{room['id']}", {"terrorists": 40}, a, headers=new)
    check("it cannot grow there", status == 409 and body["detail"] == too_big, body)
    status, body = call("POST", f"/rooms/code/{room['code']}/join", {"team": "swat"}, c, headers=old)
    check("a 1.22.16 game joins the small room", status == 200, body)
    beat(room["id"], "lobby", [(a_id, "t"), (c_id, "swat")], version="1.22.17")
    status, body = call("PATCH", f"/rooms/{room['id']}", {"terrorists": 40}, a, headers=new)
    check("nor while that game is in it", status == 409
          and body["detail"] == "Everyone in the room needs Low Strike 1.22.17 or newer for more than 10 players in a team.", body)
    check("that player comes back with 1.22.17", call("POST", f"/rooms/code/{room['code']}/join", {"team": "swat"}, c, headers=new)[0] == 200)
    status, body = call("PATCH", f"/rooms/{room['id']}", {"terrorists": 40, "swat": 99}, a, headers=new)
    check("then it does: 40 against 99", status == 200 and body["terrorists"] == 40 and body["swat"] == 99 and body["max_players"] == 139, body)
    status, answer = beat(room["id"], "lobby", [(a_id, "t"), (c_id, "swat")], version="1.22.17")
    check("the game host is told so", answer["room"]["terrorists"] == 40 and answer["room"]["swat"] == 99 and answer["room"]["team_size"] == 99, answer)
    status, body = call("POST", f"/rooms/code/{room['code']}/join", {"team": "t"}, d, headers=old)
    check("a 1.22.16 game cannot join it", status == 426 and body["detail"] == update, body)
    any_number = {"X-Game-Version": "1.22.18"}
    update_99 = "This room has more than 99 players in a team: update Low Strike to join."
    too_big_99 = "The game servers cannot hold more than 99 players in a team yet."
    status, body = call("PATCH", f"/rooms/{room['id']}", {"swat": 100}, a, headers=new)
    check("100 needs a 1.22.18 game", status == 426 and body["detail"] == update_99, body)
    status, body = call("PATCH", f"/rooms/{room['id']}", {"swat": 100}, a, headers=any_number)
    check("and a 1.22.18 game host", status == 409 and body["detail"] == too_big_99, body)
    beat(room["id"], "lobby", [(a_id, "t"), (c_id, "swat")], version="1.22.18")
    status, body = call("PATCH", f"/rooms/{room['id']}", {"swat": 100}, a, headers=any_number)
    check("and from everyone in the room", status == 409
          and body["detail"] == "Everyone in the room needs Low Strike 1.22.18 or newer for more than 99 players in a team.", body)
    check("both come back with 1.22.18", all(call("POST", f"/rooms/code/{room['code']}/join", {"team": side}, token, headers=any_number)[0] == 200
                                             for side, token in (("t", a), ("swat", c))))
    status, body = call("PATCH", f"/rooms/{room['id']}", {"terrorists": 2500, "swat": 1000000}, a, headers=any_number)
    check("then there is no most: 2,500 against 1,000,000", status == 200 and body["terrorists"] == 2500 and body["swat"] == 1000000
          and body["max_players"] == 1002500, body)
    status, answer = beat(room["id"], "lobby", [(a_id, "t"), (c_id, "swat")], version="1.22.18")
    check("the game host is told that too", answer["room"]["terrorists"] == 2500 and answer["room"]["swat"] == 1000000, answer)
    status, body = call("POST", f"/rooms/code/{room['code']}/join", {"team": "t"}, d, headers=new)
    check("a 1.22.17 game cannot join it", status == 426 and body["detail"] == update_99, body)
    check("nobody is not a team", call("PATCH", f"/rooms/{room['id']}", {"swat": 0}, a, headers=any_number)[0] == 422)
    status, body = call("PATCH", f"/rooms/{room['id']}", {"terrorists": 40, "swat": 99}, a, headers=any_number)
    check("and back to 40 against 99", status == 200 and body["max_players"] == 139, body)
    check("Alice leaves: carol owns the room now", call("POST", f"/rooms/{room['id']}/leave", token=a, headers=new)[0] == 200
          and call("GET", f"/rooms/{room['id']}", token=c)[1]["is_owner"] is True)
    status, body = call("PATCH", f"/rooms/{room['id']}", {"terrorists": 40, "swat": 99, "difficulty": "Hard"}, c, headers=new)
    check("it keeps its size when carol changes something else", status == 200 and body["swat"] == 99 and body["difficulty"] == "Hard", body)
    status, body = call("PATCH", f"/rooms/{room['id']}", {"terrorists": 10, "swat": 10}, c, headers=new)
    check("or makes it small", status == 200 and body["max_players"] == 20, body)
    status, body = call("PATCH", f"/rooms/{room['id']}", {"swat": 11}, c, headers=new)
    check("then it stays so", status == 422 and body["detail"] == "Players in a team: 1 to 10.", body)
    check("the room closes", call("DELETE", f"/rooms/{room['id']}", token=c, headers=new)[0] == 200)


MAIL_DIR = None
MAILS_READ = set()
CODES_SEEN = []


def next_mail(wait=8.0):
    """The next mail the server wrote to MAIL_DIR: (to, subject, the 8-digit code in it), or None."""
    until = time.time() + wait
    while time.time() < until:
        new = sorted(f for f in MAIL_DIR.glob("*.eml") if f.name not in MAILS_READ) if MAIL_DIR.exists() else []
        if new:
            MAILS_READ.add(new[0].name)
            mail = email.message_from_bytes(new[0].read_bytes(), policy=email.policy.default)
            found = re.search(r"\b\d{8}\b", mail.get_content())
            if found:
                CODES_SEEN.append(found.group(0))
            return mail["To"], mail["Subject"], found.group(0) if found else None
        time.sleep(0.1)
    return None


def wrong(code):
    return f"{(int(code) + 1) % 10 ** 8:08d}"


if __name__ == "__main__":
    main()
