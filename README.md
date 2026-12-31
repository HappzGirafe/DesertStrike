# Low Strike

A small Counter-Strike-style shooter made in Unity 6.3 (built-in render pipeline, no extra packages or assets).
Terrorists vs SWAT, round-based, with a buy menu and bots. The maps include **de_dune**, a desert map with a Dust-2-style
layout (outside long, long doors, long A, catwalk/short A, mid doors, upper and lower tunnels to B), and three maps
made in Blender, including **Village** and **Industrial** (crane, containers, warehouse), and since 1.22.8 **Christmas**
(Village's layout as a snowy Christmas village at night, with a market and a big tree). The Advent build hides Halloween from map selection.

**Website: [happzgirafe.github.io/DesertStrike](https://happzgirafe.github.io/DesertStrike/)** (in English,
Ukrainian, German, French, Italian and Spanish). Its pages are built from
`Website/index.html` by `python Tools/build_site.py` into `docs/`, which GitHub Pages serves.

**Second website: [happzgirafe.github.io](https://happzgirafe.github.io/)** (English, with the browser version at
[/play](https://happzgirafe.github.io/play/)). The page is `GitHubIO/index.html`; `Tools/publish_github_io.ps1` puts
it together with `docs/play`, `docs/media` and `online.json` and pushes it to the repository
[HappzGirafe.github.io](https://github.com/HappzGirafe/HappzGirafe.github.io). Run it again after a new browser build.

## Download

| System | File | |
| --- | --- | --- |
| Windows | [**LowStrike-Windows.exe**](https://github.com/HappzGirafe/DesertStrike/releases/latest/download/LowStrike-Windows.exe) | the whole game in one file |
| macOS | [**LowStrike-macOS.zip**](https://github.com/HappzGirafe/DesertStrike/releases/latest/download/LowStrike-macOS.zip) | Intel and Apple Silicon |

Every version, for Android and Linux too, is on the
[Releases](https://github.com/HappzGirafe/DesertStrike/releases) page.

**Two numbers.** 1.22.10 is the version's name, the one players see. Every build also has a number of its own, which tells the
online server what the game can do (`Edition.Build`): 1.22.9 is build 1.22.18, and 1.22.10 is build 1.22.19. This page and the
comments in the code count in builds. What is "since 1.22.10" to "since 1.22.18" here came to everybody with 1.22.9, and
promo codes ("since 1.22.19") with 1.22.10.

## Play

- **Windows:** download `LowStrike-Windows.exe` and double-click it.
  It is the whole game in one file: the first time (and after an update) it unpacks the game to
  `%LOCALAPPDATA%\LowStrike`, then starts it. If Windows SmartScreen appears, click *More info* > *Run anyway*.
  If it does not start, `%LOCALAPPDATA%\LowStrike-launcher.log` says why.
- **macOS** (Intel and Apple Silicon): download `LowStrike-macOS.zip` and unzip it. The game is not signed
  with a paid Apple Developer ID, so the first time macOS says it "cannot be opened" (unidentified developer).
  Allow it once:
  1. Double-click **Low Strike**, then click **Done** / **OK** on the warning.
  2. Open **System Settings > Privacy & Security**, scroll down, click **Open Anyway** next to
     *"Low Strike" was blocked*, and enter your Mac password.
  3. Click **Open**. From then on it opens normally. (The zip also contains these steps as a text file.)
- **Android** phones and tablets: copy `LowStrike-Android.apk` to the phone and open it. Android asks to allow installing
  apps from that source (the file manager or browser): allow it, then **Install**. If Play Protect warns about an
  unknown app, choose to install anyway.
- **Linux** (64-bit x86): download `LowStrike-Linux.tar.gz`, unpack it (`tar -xzf LowStrike-Linux.tar.gz`) and run
  `./LowStrike-Linux/LowStrike.x86_64` (if it does not start: `chmod +x LowStrike-Linux/LowStrike.x86_64` once).
- **iPhone / iPad:** Apple only lets apps onto an iPhone through Xcode on a Mac or the App Store. On a Mac with
  Xcode: open `Builds/iOS/Unity-iPhone.xcodeproj`, under **Signing & Capabilities** tick *Automatically manage
  signing* and pick your Apple ID as the team, plug in the iPhone (Developer Mode on: Settings > Privacy & Security),
  choose it at the top and press **Run**. With a free Apple ID the app works for 7 days, then press Run again; the App
  Store needs the Apple Developer Program ($99/year).
- **In Unity:** open this folder in Unity Hub, open `Assets/Scenes/DesertStrike.unity` (it opens automatically), press Play.

**On a phone** the game is played with on-screen controls: the left thumb moves (a stick appears where you touch;
pushing it a little walks quietly), dragging on the right looks around, and the buttons are **FIRE** (drag it to
aim while shooting), **JUMP**, **CROUCH** (on/off), **R** reload, **GUN** next weapon, **SCOPE** / **AUTO** when the
weapon has it, **PLANT** / **DEFUSE** (hold) and **DROP** when the bomb matters, the grenades when you have some (then
**FIRE** held and let go throws far, the button in SCOPE's place near), the eye to **inspect** the gun, **BUY** in your spawn, **MIC** to talk
in LAN games, **TAB** scores and **II** pause; **<** and **>** switch players while spectating. **Settings >
TOUCH CONTROLS** moves the buttons: drag one where you want it, tap one to change its size with the slider, RESET
puts them all back (saved on the phone). Text fields (nickname, password, friends, IP) open the phone's keyboard;
its Done key logs in or sends the request. Phones start on Low
graphics with the 3D at 75%; LAN games work over WiFi. On iPhone, finding LAN games and friends by themselves needs
an extra permission from Apple (the multicast networking entitlement), so there you join a LAN game by its IP address.

The main menu lets you pick your team (Terrorists, SWAT, or watch the bots), how many players each team has (typed
in, or - and +: 1 to 10 per team, and the teams may differ, e.g. 2 against 5; bots fill the places people do not; admins can
[remove that limit](#admin-panel)),
bot difficulty, the map, the number of rounds to win and friendly fire. **Site in play** is for small matches (no
team over 3): **Site A** or **Site B** plays on that site with the other site's half of the map shut, **Whole map**
keeps both sites open (bigger teams always have the whole map).

**Game modes** (since 1.22.11; the same choice is in the LAN lobby and in an online room's settings):

- **Bomb**: rounds with the bomb, as always.
- **Deathmatch**: Terrorists against SWAT without the bomb and without rounds. Whoever dies is back after 2 seconds, away
  from the enemy, safe for the first 1.5 seconds, with armor, full ammo, their guns and $16000, and may buy anywhere at any
  time. The first team with 30, 50, 80 or 160 kills wins, or the one with more after 10 minutes (as many: the next kill
  decides). For Tokens a kill counts half here.
- **Hide and seek**: one player seeks (as SWAT, with a pistol), everyone else hides (as Terrorists, with only the knife,
  which hurts nobody). They have 2 minutes to hide while the seeker sees nothing (**E**, on a phone the tick: "I am hidden";
  when all of them are, the search begins; 30 seconds when only bots hide). One hit finds someone, and there is no shooting
  through walls. The first one found seeks in the next round. Whoever is not found when the time is up (2 to 5 minutes, by
  the number of players) wins the point for the hiders; finding everyone wins it for the seeker. First to 2, 3, 5 or 8.
  **Every fourth one found seeks too** (since 1.22.17): the 4th, 8th, 12th... found in a round is back 2.5 seconds later where
  the seeker began, as a seeker, until the round ends; when everyone is found, all who seek then get the point. So that
  nobody who is found can give the others away, those who hide do not see each other on the radar or by name any more.
  A bot that hides runs as soon as it sees a seeker (since 1.22.17, at every difficulty): to a corner out of sight, by a way
  that is soon out of sight too and does not lead past them, and on to the next one while they are still after it.
  Whoever hides is half as big (since 1.22.14: 90 cm tall, 60 cm crouched, and as thin), so they fit through narrow gaps and
  under low things; they run and jump as everyone does. In LAN and online games only while everybody has 1.22.14 or newer,
  else all are of the usual size.

Deathmatch and hide and seek need 1.22.11 from everyone in the game; older games are told to update. In the bomb mode old
and new games play together, and then nobody has grenades (with a 1.22.11 game among them only the plain grenade is
missing, which came in 1.22.12).

### Accounts

At every start the game asks you to **log in or sign up** (or to play as a guest). An account is a nickname that no
other account on the computer has (3 to 16 letters, digits, `_` or `-`; bots' names are taken) and a password
(at least 4 characters). With an account you can play against **Extreme** bots; as a
guest these show a padlock. The skins you equip are kept with your account, and a new
account starts with the skins you had as a guest (and with the kills and free skins, see **Inventory and skins**).

Accounts are saved on the computer in `accounts.json` in the game's data folder, which updates do not touch
(Windows: `%USERPROFILE%\AppData\LocalLow\DefaultCompany\Low Strike`, macOS:
`~/Library/Application Support/DefaultCompany/Low Strike`), so after an update you log in and have your skins again.
The password itself is never saved, only a salted PBKDF2-SHA256 hash of it. Accounts are per computer: there is no
server, so the same nickname can exist on another computer (in a LAN game the second one gets a number added).

**Online account:** the log-in screen's **ONLINE ACCOUNT** makes an account on the Low Strike server instead (password
at least 8 characters, kept there only as an Argon2id hash). It works on every computer and phone, its nickname is
unique everywhere, and its skins and crosshair and voice settings are saved on the server. The first time, the game
offers to bring this computer's skins and settings along. **ACCOUNT** (main menu, when logged in online) changes the
password or deletes the account and everything the server keeps about it.

### Tutorial

A new account is offered a **tutorial**: a short practice round on Village as a Terrorist, with a training bot that
stands in front of you, does not shoot and cannot die. Seven steps on screen, each ticked off as you do it: walk, look
around, jump, crouch, buy a rifle (the shop opens anywhere during the tutorial), hit the bot 3 times, and plant the
bomb on a site. The round clock does not run out meanwhile; **FINISH** (or Esc / pause: **SKIP TUTORIAL**) goes back
to the menu with your own match settings. **Settings > TUTORIAL** plays it again at any time.

### Tokens

**Tokens** are the game's money for skins, kept on your **online account** (the balance shows next to EXIT in
the main menu and in the inventory). You earn **1 for every kill** and **5 for every match you win**, times the bots'
difficulty: **Easy x0, Normal x1, Hard x1.5, Extreme x2** (rounded). Online-room matches pay everyone in them (the
room's game server reports the result), and so do matches against bots on your own game, with **no limit a day**
since 1.22.5 (the server checks that the match could have happened). They buy these skins in the **INVENTORY**:

| Skin | Price |
| --- | --- |
| Knife: karambit | 400 |
| Knife: nogektestskin | 1000 |
| Desert Eagle: digle | 750 |
| AWP: AWPOLD | 750 |
| Knife: Balisong (the butterfly knife; flips open when drawn, tricks on F) | 750 |
| Knife: Gold Karambit, Gold Balisong | 1000 each |
| AWP: AWP_1skin (the triangles) | 100 |
| Every weapon: Neon Cyan, Neon Pink, Neon Green, Neon Yellow | 90 each, the knife's 100 |
| Every weapon: Gold, Pink Scribble | 75 each, the knife's 100 |
| Pump Shotgun: Candy Cane Shotgun | 1500, or the December 24 Advent reward |
| MP5: Indigo Paisley, USP: Ink Riot, Glock-18: Deep Contour, Glock-18: Synthwave (since 1.22.8) | 350, 400, 300 and 450 |
| Sticker letters A–Z | 10 per letter unlock |
| The Ice case: a character, the M4A1 Ice skin, the Ice gloves or Tokens (see below) | 700 per opening |
| The Knife box, the Glove box, the White box, the LS box (since 1.22.8, see below) | 600, 500, 500 and 400 per opening |

In **Inventory > People**, select **Terrorist Skin** or **SWAT Skin** to choose a character for that team. Since
1.22.7 the characters (Santa Claus, Christmas Elf, Grinch and the Ice Mummy) are not sold: they come out of the **Ice
case**, and each unlocks both teams on your account. Whoever bought one before (3000 Tokens) keeps it. A character you
have not got says "Ice case", and its button opens the cases. **Inventory > GLOVE** chooses your first-person gloves:
the default ones, or the **Ice** gloves, which also come out of the Ice case only (until then they show a padlock).

Open **Inventory > Advent** to collect **10–30 Tokens** from each door. The server unlocks doors on their UTC dates
from December 1 to 24. Open them in order. Earlier doors remain available through the end of December. Door 12 unlocks
the **Candy Cane** wrap for all weapons and the knife. Door 24 grants the **Candy Cane Shotgun**.

**CASES** in the main menu (and in the inventory) are opened with Tokens. Since 1.22.10 every case shows its chances on its
card, and Tokens can come out of every one. Each opening gives one prize; a skin you have already comes once more (see
"The same skin more than once" below), so a case can always be opened. Four of them (`SKIN_CASE_ODDS` in
`online-server/tokens.py`):

| Neon case (85 Tokens) | Chance | | Old case (120 Tokens) | Chance |
| --- | --- | --- | --- | --- |
| Neon Cyan, on one of the 14 weapons | 16% | | Gold, on one of the 14 weapons | 28% |
| Neon Pink | 16% | | Pink Scribble | 28% |
| Neon Green | 16% | | Knife: karambit | 3% |
| Neon Yellow | 16% | | AWP: AWPOLD | 2% |
| | | | Desert Eagle: digle | 2% |
| | | | Knife: nogektestskin | 1% |
| Tokens: 25, 50, 100 or 250 | 20%, 10%, 4% and 2% (36% in all) | | Tokens: 25, 50, 100 or 250 | 18%, 11%, 5% and 2% (36% in all) |

| Knife box (600 Tokens) | Chance | | Glove box (500 Tokens) | Chance |
| --- | --- | --- | --- | --- |
| karambit | 16% | | Shadow gloves | 26% |
| Balisong | 8% | | Skulls gloves | 20% |
| Gold Karambit, Gold Balisong | 7% each | | Rider gloves | 14% |
| nogektestskin, Bayonet, Kukri | 6% each | | | |
| Crimson Karambit, Crimson Balisong | 4% each | | | |
| Tokens: 100, 250, 500 or 1000 | 20%, 11%, 4% and 1% (36% in all) | | Tokens: 100, 250, 500 or 1000 | 22%, 12%, 5% and 1% (40% in all) |

The Crimson knives, the Bayonet and the Kukri come only out of the Knife box, the three pairs of gloves only out of the
Glove box. The Tokens in a case are far fewer than it costs (19, 20, 78 and 87 on average per opening). Games before 1.22.10
open these four as they always did: a skin the player has not got yet, the dearer the rarer, without chances on the card,
until they have them all; the server tells the versions apart (`ALL_ODDS_FROM`).

**The same skin more than once** (since 1.22.10): an account can have any number of the same skin, knife, gloves, character
or sticker. A case gives another one of what you have already, and its page says how many you have now. In the inventory
"x3" beside a name says that you have three, and the **+** on the row of a skin the shop sells buys one more of it. Sell
the spare ones on the market, one at a time; the last one can be sold too. Games before 1.22.10 know one of each: they show
the item once, and there a prize you have already becomes Tokens, as before (`COPIES_FROM` in `online-server/tokens.py`).

The **Ice case** (since 1.22.7, a blue ice chest) costs **700 Tokens**; its card shows its chances, and each opening
gives one of these:

| Prize | Chance |
| --- | --- |
| Ice Mummy (a character) | 1% |
| One of Grinch, Santa Claus and Christmas Elf (never two) | 10% in all, 3⅓% each |
| M4A1: Ice | 20% |
| Ice gloves | 15% |
| Tokens: 100, 250, 500 or 1000 | 30%, 15%, 7% and 2% (54% in all) |

A prize you have already comes once more. (Until 1.22.10, and in older games still, it becomes Tokens: the server rolls
again among the four Token prizes, 30 : 15 : 7 : 2, and the strip stops on what the case rolled, with "You already have ..."
under the Tokens.) Its strip of prizes rolls by the same chances, and the colour of a prize is its rarity: gold
for the 1% Ice Mummy, violet under 5%, blue for the rest, grey for Tokens. The characters, the M4A1 Ice skin and the
Ice gloves are not sold (`NOT_SOLD` in `online-server/tokens.py`; an admin can still give them). Games before 1.22.7
neither list nor open the Ice case. The case's picture is `Assets/Resources/Cases/IceCase.png`; without it the game
draws a case, like the others'.

Since 1.22.8 two more boxes work like it: one prize per opening, at these chances (`ODDS_CASES` in
`online-server/tokens.py`), and a prize you have already comes once more too (in games before 1.22.10 it becomes Tokens,
rolled again among the box's Token prizes at their own chances):

| White box (500 Tokens) | Chance | | LS box (400 Tokens) | Chance |
| --- | --- | --- | --- | --- |
| M4A1: Whiteout | 12% | | LS gloves | 10% |
| Desert Eagle: Whiteout | 12% | | AK-47: Riptide | 20% |
| USP: Whiteout | 14% | | 100 Tokens | 38% |
| AWP: Whiteout | 6% | | 250 Tokens | 22% |
| AK-47: Porcelain | 10% | | 500 Tokens | 8% |
| White gloves | 10% | | 1000 Tokens | 2% |
| Tokens: 100, 250, 500 or 1000 | 22%, 10%, 3% and 1% (36% in all) | | | |

The ten new items (the two Crimson knives, the four Whiteout skins, the Porcelain and Riptide AK-47s, the White and LS
gloves) come only out of their box: they are in `SHOP` (nominal prices, so an admin can give them: Crimson Karambit and
Crimson Balisong 1500 each, M4A1 Whiteout 1200, Desert Eagle Whiteout 1000, USP Whiteout 900, AWP Whiteout 1500,
Porcelain 1200, White gloves 1000, Riptide 1200, LS gloves 1500) and in `NOT_SOLD`. Games before 1.22.8 neither list
nor open the three boxes (the server answers "Update Low Strike to open the Knife box." and so on), and their shop list
does not name the new items; everything else they get is as before.

**The market** (since 1.22.8) lets players sell their items to each other for Tokens. You put an item up for sale at
the price you choose, **10 to 100,000 Tokens**, with at most **30 items up at once** (since 1.22.10 also several of the
same item, each with its own price). While it is up it leaves your inventory but is still yours: you can take the sale back
at any time (the item comes back as it was). A buyer pays the price; the seller gets it **less a 10% tax**, rounded up to
whole Tokens, so every sale pays at least 1 (100 -> 10 tax -> 90 for the seller, 15 -> 2 -> 13, 10 -> 1 -> 9). The tax goes
to nobody. You cannot buy your own sale; an item you have already you can buy once more (not in games before 1.22.10). The server
(`online-server/market.py`) does each sale in one step, so two buyers can never both get the same item, and it keeps
your last sales. Games before 1.22.8 cannot use the market ("Update Low Strike to use the market.").

**Trading** (since 1.22.11; **MARKET > TRADE**): offer another player some of your items for some of theirs, up to 8 different
ones a side and 20 of each. Tokens can be added on one side; whoever gets them receives them less the market's 10% tax. An
offer that asks for nothing is a present. The other player sees it the next time they are online (the main menu tells them),
and accepts it, declines it, or answers with an offer of their own; an offer nobody answers ends after 7 days. Nothing is
taken away while an offer is open: whether both still have everything is checked at the moment of the trade, which the
server (`online-server/trades.py`) does in one step. Items that are up for sale on the market have to come back first.

**Promo codes** (since 1.22.19; **PROMO CODE** in the main menu): type a code that an admin made, for example `merryxmas`, and get
what is on it: Tokens, an item, or a **wrap**, which is one look for all weapons at once, the knife too. Capital or small letters
are the same, and spaces do not count. Each player can use a code once; an item they have already comes once more. How admins make
codes is under **Admin panel**; the server (`online-server/promo.py`) does each use in one step, so that a code for ten players
never works for an eleventh. The online server needs 1.22.19 too ("This online server has no promo codes yet.").

The Halloween skins (AK-47 and M4A1 Halloween 150, Knife: Classic Halloween 500, RPG: Web 400) are **not sold any
more** since 1.22.6 (the Halloween case went in 1.22.5). Whoever bought one keeps it, and an admin can still give them;
the inventory shows them to everyone else with a padlock and "No longer sold" instead of a price (skin.json
`"retired": true`, with `"exclusive": true`: EXCLUSIVE), and the server refuses to sell them (`NOT_SOLD` in
`online-server/tokens.py`; older games still show their price, and buying fails with "That skin is not for sale").

A skin bought is yours for good, on every computer and phone you log in on. Until then it shows its price and a
padlock. A skin is sold for tokens when its `skin.json` has `"tokens": <price>` (the price shown until the server's is
known); what it really costs is set by `SHOP` in `online-server/tokens.py`, which must list it too. To stop selling a
skin (its owners keep it), give it `"retired": true` in its `skin.json` and add it to `NOT_SOLD` in `tokens.py`. A skin
that only comes out of a case has `"fromCase": "<case id>"` instead (the M4A1 Ice skin:
`{ "name": "Ice", "fromCase": "ice", "exclusive": true }`) and is in `SHOP` and `NOT_SOLD` too: the inventory shows it
with a padlock and "Ice case", clicking it opens the cases, and bots never carry it.

### Admin panel

Admin accounts (online: **001**, **pups183** and **pups183mobile**) have an **ADMIN** button next to ACCOUNT in the
main menu. The panel finds any player by nickname (**ME** shows your own account) and shows their Tokens and
Halloween skins. **GIVE** / **TAKE AWAY** gives or takes the amount typed (or **+10** ... **+1000**; never below 0), and
each item can be given or taken back, since 1.22.11 also several at a time (1 to 100: the same one more often). The right side lists what admins did lately. The server decides who is an admin
(`ADMIN_NICKS` in its `.env`), checks every request, and logs everything done in the panel.

**Promo codes** (since 1.22.19) are the panel's second page. Type the new code (3 to 20 letters A-Z, digits, `-` or `_`), pick what
it gives (**TOKENS**: 1 to 100,000; **SKIN**: any one item of the game, found by its kind or a part of its name; **WRAP**: a neon
wrap, Gold, Pink Scribble or Candy Cane on all 14 weapons) and how many players can use it (nothing typed: everyone). The line
beside **MAKE THE CODE** says in words what will happen. Under it are all the codes with how often each was used; **REMOVE** (click
twice) ends one, and whoever used it keeps what it gave. At most 100 codes at once.

**Remove the player limit** (**SETTINGS**, a row only admins see) lets an admin set any number of players in a team instead of
10, with no most at all (since 1.22.18; in 1.22.17 it was 99): in matches against bots, in LAN games they host and in online
rooms they make. Beyond the ten places a map has for a side, the others start beside those, and the more there are, the farther
away. A match starts with as many as the computer makes in a moment (the line under the clock says how many are there), and the
others come in during the warm-up, the time to hide or a Deathmatch. Only the computer itself is the limit: when its frames take
a second each, no more come, and **THIS COMPUTER CANNOT TAKE MORE** says how many are there (a million against a million, typed
on the laptop below, became 2320 against 2320).

In a LAN game or an online room with more than 10 in a team everyone needs 1.22.17, with more than 99 everyone needs 1.22.18
(older games are told so; the online server and its game hosts have to be as new). Bots in such a crowd watch the eight nearest
enemies all the time and the others in turn. It is a lot of work for a computer: on a laptop without a graphics card (Intel UHD
620, High, 960x540) 10 against 10 on Dune ran at about 85 frames a second and 20 against 20 at about 75; on Street 99 against 99
ran at 22 to 32, 250 against 250 at 14 to 30, 500 against 500 at 7 to 14 and 1000 against 1000 at 4 to 7.

**Freecam (everyone):** in a match (not the tutorial), **`** (the key left of 1; on a phone **CONSOLE** in the pause
menu, there for everyone) opens the console; **/freecam** and Enter let the camera fly on its own while your player
stays where they stood: WASD (or the stick) flies where you look, Space (JUMP) up, Ctrl or C (C in the browser; CROUCH
held on a phone) down, Shift slowly; it goes through walls. **/freecam** again (or **/freecam off**) brings the view
back. Against bots it flies anywhere; in LAN games and online rooms it stays within 10 m sideways, 10 m up and 1.5 m
down of the player's eyes (where it started, once they are dead). `-ds-freecam-test` flies it with pretend controls and
logs how far it got.

**Console and cheats (admins):** the same console: **/cheats on** turns the cheats on and shows their switches: **AIMBOT** (the view locks onto the head of
the nearest enemy in sight), **FLY** (no gravity; Space or JUMP up, Ctrl or CROUCH down), **NO CLIP** (flying
through walls, floors and roofs), **WALL HACK** (a box, name, health and distance round every enemy, through walls),
**ALL WEAPONS** (every gun, free: the mouse wheel or the phone's weapon button goes through all of them, 1 or 2 again
to the next rifle or pistol), **INFINITE AMMO** (full magazines, 999 in reserve), **INFINITE MONEY** ($16000),
**INFINITE HEALTH** (hit, never hurt) and **SHOP ANYWHERE** (B buys and sells all round long, anywhere on the map). **/cheats off** turns them all off; **/help**
lists the commands. They work only for admin accounts, in every match but the tutorial: against bots, in LAN games
(hosting or joining) and in online rooms. Whoever runs the match carries out all but aimbot and wall hack, and only for a
player the online server vouches for: in an online room by the join ticket's admin mark, in a LAN game by an admin's
pass (`/admin/lan-pass`) that the LAN host checks online (so a LAN host needs internet for a guest's cheats). Aimbot
and wall hack happen in the player's own game.

**Cheats for everyone (admins switch it):** **/cheats everyone on** (or the console's **CHEATS FOR EVERYONE** button)
lets every player in that match use the console's cheats, admin or not; **/cheats everyone off** (or the button
again) takes them away at once from everyone but the admins. It works in online rooms, LAN games and games against
bots; whoever runs the match keeps it, checks that the one switching it is an admin, and tells every player who turned
it on or off. Each new match starts with it off.

### Friends

**FRIENDS** in the main menu (it needs an account): type a friend's nickname and click **SEND REQUEST**; on their
side the request shows up with **ACCEPT** / **DECLINE**, and once accepted you are on each other's list. A friend
shows as **Online** (green) while their game is open on the same WiFi or network as yours (like LAN games: there is
no server), otherwise **Offline**. The menu button shows how many friends are online, or that a request is waiting.
**REMOVE** (click twice) takes a friend off your list, and they stop seeing you online too.

**Settings > Online status (friends): Hidden** - nobody sees when you are online, and while it is on you cannot
see whether your friends are online either (they show as "Hidden"). The choice is saved with the account.

The friends list is kept with the account in `accounts.json`; each account also gets a random id there, so two
players with the same nickname on different computers are told apart. A request only reaches a friend whose game
is open on the network at the time.

### Settings and performance (laptops, MacBook Air)

**SETTINGS** (main menu, or Esc during a match) is saved between sessions:

| Setting | Options | |
| --- | --- | --- |
| Graphics | Low / Medium / High | Low: no shadows or lights, half-size textures. Medium: simple shadows close by. High: everything. Macs start on **Medium**, PCs on High. |
| Display | Fullscreen / Window | The window can be resized by dragging its edges; the game remembers the choice. |
| Frame limit | 30 / 60 / 120 FPS / Unlimited | Default 60. The game never draws more frames than this, so the computer is not at full load all the time. On a MacBook Air, 30 or 60 keeps it much cooler. |
| 3D resolution | 100% / 75% / 50% | The 3D view is drawn at fewer pixels and stretched to the screen; menus and the HUD stay sharp. The biggest help when the graphics chip is the limit. |
| Show FPS counter | Off / On | Shown under the radar, with the CPU and GPU time per frame (see below) |
| Game volume | 0 – 100% | How loud the game is: shots, steps and all its other sounds. A shot plays when you let go of the slider, so you hear the difference (in a paused match too). Voice chat stays as loud as it is: each voice has its own volume in the pause menu. |
| Mouse sensitivity | 0.3 – 8 | |

**Reading the FPS counter:** `CPU` is how many milliseconds the processor works on one frame, `GPU` how many the
graphics chip does. For 60 FPS both must stay under 16.7 ms. If GPU is the big one, lower Graphics or 3D resolution;
if CPU is the big one, fewer bots (players per team) helps most. The second line shows the resolution, the graphics
chip and whether the game runs natively (`arm64` on Apple Silicon Macs, `x64` on Intel). Admin accounts (see
**Admin panel**) get a third line once they joined a game: the ping to it, measured every second (green under 80 ms,
yellow under 150, red above), and which game server it is (`room-1`, `room-2`... and the room's name; a LAN game: the
host's name).

What the game does to stay light:

- **Players behind walls are not drawn.** Right before every frame, a few line tests go from the camera to each
  player's head, shoulders, hips, feet and gun. Anyone fully behind a wall is skipped (body, gun and shadow); the
  moment any part comes into view they are drawn again in that same frame, so they never pop in late.
- All plain-coloured blocks (map, bodies, bullet holes, blood) share one material: every colour is a pixel of a
  small palette texture. The map merges into a few big batches and each body is a single mesh (one draw call).
- The HUD only does work when it is drawn, not for every mouse or keyboard event (a Mac sends many per frame).
- The camera draws straight to the screen (no HDR buffer that is copied over afterwards).
- Tracers, muzzle flashes, blood, bullet holes and sounds are reused instead of being created for every shot;
  sounds too far away to hear are not played at all.
- The Mac version draws at normal resolution instead of Retina (a quarter of the pixels).

Measured on a laptop with Intel UHD 620 graphics, 1280x720, 5v5 bots, no frame limit:

| Graphics | FPS | CPU / GPU per frame | Draw batches |
| --- | --- | --- | --- |
| High | ~160 | 3.8 / 5.6 ms | ~80 |
| Low | ~400 | 2.1 / 2.0 ms | ~55 |
| Low, 3D resolution 50% | ~480 | 1.5 / 1.6 ms | |

The gun models and skins make no measurable difference: the models have 24 to 1,424 triangles each.

### Online multiplayer

**PLAY ONLINE** (needs an online account): the list of rooms, with their map, players, and whether they are waiting
or playing. **JOIN** one, **QUICK JOIN** the first with a free place, join a private one with its **code**, or
**CREATE ROOM** (name, map, players in each team, bots, rounds, friendly fire, everyone or with the code). In the room you pick
Terrorists, SWAT or Watch, invite friends, and its owner presses **START MATCH**; bots fill the free places. After the
match everyone is back in the room. If the connection drops, the game joins again by itself and gets its player back
(within a minute). Voice chat works as in LAN games; the pause menu and the room's player list can turn a player down
(**-** / **+**) or **MUTE** them.

**Time in the game:** the server counts how long each online account has the game open and logged in (menus and
matches), for as long as the account exists (counted from 1.20 on). **ACCOUNT** shows your own; the friends list,
the scoreboard (Tab) and the admin panel show other players'.

**FRIENDS** with an online account are friends over the internet: find players by nickname, requests, invitations to
rooms (kept on the server while a friend is offline), and Online / In match / Offline. The LAN friends are still there.

The rooms run on a Low Strike server on a home PC, reached through Cloudflare Tunnel (accounts, rooms:
`https://lowstrike-api.lokvetia.com`) and playit.gg (the game itself, over UDP); players need no IP addresses, VPN or
router settings. The game finds the server through `online.json` on the website. The server, its setup and its scripts
are in [`online-server/`](online-server/README.md).

### LAN multiplayer (same WiFi)

1. On one PC: **LAN GAME > HOST A GAME**, choose your team, the map and the match settings (everyone plays the
   host's map). Both computers need the same version of the game.
2. On the other PC: **LAN GAME**, pick a team, and click **JOIN** next to the game it finds
   (or type the host's IP address, shown on the host's screen).
3. The host clicks **START MATCH**. Bots fill the empty places on both teams.

The first time, Windows asks whether Low Strike may use the network: allow it (at least on private networks).
The game uses UDP ports 27015 (game), 27016 (finding games) and 27017 (friends: who is online, friend requests).

**Voice chat:** during a LAN match, hold **V** to talk; everyone in the game hears you, and the names of the
people talking appear under the radar. Settings > *When the others hear you* > **Open mic** sends your voice
whenever you speak, without a key (use headphones). During a LAN match the HUD always shows the microphone:
"Hold V to talk", "You" with a level bar while talking, "Open mic", or what is wrong. The microphone starts the first time you press V (macOS asks for
permission once) and stops when the LAN game ends. Settings > *Voice chat (LAN and online games)* turns it off.
Someone too loud: the pause menu's **VOICE** list (and an online room's player list) has **-** and **+** for each player,
turning their voice down for you in steps of 10% (kept for next time), and **MUTE**.
**TEST MICROPHONE** in Settings shows a level bar that moves when you speak, without a second computer. If the
game cannot use the microphone, it says why (not allowed, no microphone, only silence) and where to turn it on;
on a Mac that is System Settings > Privacy & Security > Microphone > Low Strike (then restart the game).
While in a LAN game the game keeps running when its window is not in front, so the others are not affected.

### Building

- Unity menu **Low Strike > Build Windows Game** → `Builds/Windows/`
- Unity menu **Low Strike > Build macOS Game** (needs Unity's Mac Build Support module) → `Builds/macOS/Low Strike.app`
- One-file Windows exe: `powershell -ExecutionPolicy Bypass -File Tools/build_launcher.ps1` → `Builds/LowStrike-Windows.exe`
- Sign the Mac app (ad-hoc, so Macs do not call it "damaged") with the free
  [rcodesign](https://github.com/indygreg/apple-platform-rs/releases) tool: `rcodesign sign "Builds/macOS/Low Strike.app"`
- Mac zip that keeps the app runnable, with the opening steps:
  `python Tools/zip_mac_app.py "Builds/macOS/Low Strike.app" Builds/LowStrike-macOS.zip "Tools/How to open on Mac.txt"`
- Removing the "unidentified developer" warning completely needs an Apple Developer ID ($99/year) and notarization.
- Unity menu **Low Strike > Build Android Game** (needs Unity's Android Build Support module with SDK, NDK and
  OpenJDK) → `Builds/Android/LowStrike-Android.apk`
- Unity menu **Low Strike > Build Linux Game** (needs Unity's Linux Build Support (Mono) module) →
  `Builds/Linux/LowStrike.x86_64`; **Low Strike > Build Linux Server** (Linux Dedicated Server Build Support) →
  `Builds/LinuxServer/`, the headless game host for a Linux online server (`Tools/make_server_package.ps1 -Linux`)
- Unity menu **Low Strike > Build iOS Xcode Project** (needs Unity's iOS Build Support module) → `Builds/iOS/`,
  which Xcode on a Mac builds and installs (see Play above)

### Demo

A demo for trying the game: only Dune, matches against bots and LAN games, and nothing online (no online rooms,
accounts, Tokens, friends, inventory or cases; Extreme bots stay locked, and the tutorial is on Dune). It is an app of
its own, "Low Strike Demo", so it sits next to the game with its own settings: on Windows it unpacks to
`%LOCALAPPDATA%\LowStrikeDemo`, on Android it is `com.happzgirafe.lowstrike.demo`. In a LAN game a demo joins only
games on Dune (on another map it says so and leaves; the game list already marks them); players of the whole game
can join a demo's game.

- Unity menu **Low Strike > Build Windows Demo** → `Builds/WindowsDemo/`, then the one-file exe:
  `powershell -ExecutionPolicy Bypass -File Tools/build_launcher.ps1 -Demo` → `Builds/LowStrike-Demo-Windows.exe`
- Unity menu **Low Strike > Build Android Demo** → `Builds/AndroidDemo/LowStrike-Demo-Android.apk`
- In code it is `Edition.Demo`: the demo is compiled with `LOWSTRIKE_DEMO`, and `-ds-demo` makes the whole game act
  as the demo for a run (tests). Its builds leave the other maps' files out.

### Hidden maps

A map can be finished before it goes into the game: `Hidden = true` in its `MapCatalog` entry (`GameMap.cs`). No
menu, LAN game or online room offers it, and builds leave its files out (`Assets/Resources/Maps/<id>` and
`MapCards/<id>.png`; while a build runs they wait in `BuildLeftOut/`). `DesertStrikeSetup.BuildWindowsWithHiddenMaps`
makes a test build that has them (`Builds/WindowsHidden/`), where `-ds-map <id>` plays one. Taking `Hidden` away
puts the map in the game; for online rooms also add its id to `MAPS` in `online-server/lowstrike_server.py` and
deploy the API first (it refuses rooms, bot knowledge and tactics on a map it does not know).

## Controls

| Key | Action |
| --- | --- |
| WASD / Mouse | Move / aim |
| Left click / Right click | Shoot / scope (AWP), or switch semi/full-auto (TEC-DC9, M1911) |
| R | Reload |
| 1 / 2 / 3, Q, mouse wheel | Primary / pistol / knife, last weapon, cycle |
| 4 | Grenades (again: the next one). Hold and let go of the left button to throw with all your strength, the right one with half of it |
| F | Inspect the weapon |
| Space / Ctrl / Shift | Jump / crouch / walk silently |
| B | Buy menu (in your team's spawn: buying the first 25 s of a round, selling the first 30 s) |
| E | Plant the bomb (Terrorists, on site A or B) / defuse it (SWAT) — hold. In hide and seek: "I am hidden" |
| G | Drop the bomb |
| Tab | Scoreboard |
| V | Voice chat: hold to talk (LAN and online games) |
| Esc | Pause (menu only, in a LAN game) and settings |

**Crosshair** (Settings > **CROSSHAIR**), like Counter-Strike 2: color (Green, Yellow, Red, Blue, Cyan, White, or
Custom with red / green / blue sliders), length, thickness, gap, opacity, outline, center dot, cross or T shape,
and **Static** or **Dynamic** (opens up with the spread, and closes when the first shot is dead on). The preview
shows it twice the size; **RESET** goes back to the default. Saved on the computer (or phone).

## Shop

| Weapon | Team | Price | Ammo | Notes |
| --- | --- | --- | --- | --- |
| Glock-18 / USP | T / SWAT | $200 | 20/120, 12/100 | Starting pistols; the USP has a muffler (below) |
| TEC-DC9 | T | $500 | 12/24 | Right click: semi-auto or full-auto |
| M1911 | SWAT | $500 | 10/30 | Right click: semi-auto or full-auto |
| Desert Eagle | Both | $700 | 7/35 | |
| Uzi | Both | $1200 | 24/96 | Very fast fire, but a big spread (model: `Art/Blender/Usi.blend`) |
| MP5 / Pump Shotgun | Both | $1500 / $1700 | 30/120, 8/32 | The shotgun shoots half as wide when it has not fired for 2 seconds |
| AK-47 / M4A1 | T / SWAT | $2500 / $3100 | 30/90 | |
| AWP | Both | $4750 | 10/30 | Scope with right click; no-scope shots work too |
| RPG | Both | $10000 | 1/14 | Rocket with splash damage (your own rocket hurts you at half damage) |
| Kevlar / + Helmet | Both | $650 / $1000 | | |
| Defuse Kit | SWAT | $400 | | Defuse in 5 s instead of 10 s |
| Grenade | Both | $300 | 1 | Blows up 1.7 s after the throw and hurts everyone within 7 m that no wall protects, yourself too: 94 at the feet, 53 at 3.5 m, 30 at 5 m, with armor about 60% of that |
| Smoke grenade | Both | $300 | 1 | A cloud nobody sees through (bots neither) for 16 s; it puts out fire |
| Flashbang | Both | $200 | 2 | Blinds everyone who sees it for up to 4.5 s, friends and yourself too |
| Decoy | Both | $50 | 1 | Lies there and shoots like your gun for 14 s; bots come to look |
| Molotov | Both | $400 | 1 | Burns on the ground for 7 s and hurts everyone in it |

**Grenades** (since 1.22.11, the plain one since 1.22.12): at most 4 at a time. They are kept from round to round by whoever survives.
Since 1.22.13 they are thrown twice as hard: 36 m/s with the left button and half of that with the right one (`FarSpeed` in
`Grenades.cs`; before it was 18 and 7.5). Over open ground, looking straight ahead, a smoke grenade lies still 67 m or 25 m
away, and the plain one goes off 56 m or 24 m away. Where the match runs decides how hard, so an online room throws like the
server's version. Grenades stay on the map: over the outer walls they come back as if the walls went on up (`GameMap.FindEdge`).

**Selling:** the bottom of the buy menu sells your own guns back (not the knife), in your spawn during the first
30 seconds of a round: the full price in the round you bought the gun, half the price after that. The free starting
pistol gives nothing.

## Inventory and skins

**INVENTORY** in the main menu lets you pick a skin for every weapon, with a turning 3D preview.
Hover a skin to preview it and click to equip it; the choice is saved. Bots carry random skins.

**Free skins are earned** (since 1.22.17): every weapon's Desert Camo, Jungle, Urban Digital and Arctic, and the Birthday RPG,
which cost no Tokens. **Five kills with a weapon unlock one of its free skins, with the knife one kill is enough**, and you
pick which one: the inventory shows a padlock and "3/5 kills", then **UNLOCK** and a green dot beside the weapon (and a note
during the match). Kills count in every match except the tutorial, against bots and people, in LAN and online games too.
What you wore before stays yours, and the default look needs nothing. The kills and the skins unlocked are kept with the
account (an online account has them on every device), a guest's on this device (`FreeSkins.cs`).

Every weapon has: Default, Desert Camo, Jungle, Urban Digital, Arctic, Gold and Pink Scribble (75 Tokens each, the
knife's 100), and the neon wraps Neon Cyan, Neon Pink, Neon Green and Neon Yellow (a dark circuit pattern whose traces
glow; 90 Tokens each, the knife's 100). The knife also has the Balisong (a butterfly knife built in code, 750 Tokens).
Some knives have their own moves in your hands, a different one each time: the karambits, the Balisongs, and since 1.22.16
the **Bayonet** and the **Kukri** (`KnifeTricks.cs`: two ways to come out, three tricks on F and two strokes each; how fast
and hard a knife hits is the same for all of them).
Custom skins: AWP_1skin (AWP), and skins with their own model:
nogektestskin and karambit (knife), digle (Desert Eagle), Web (RPG) and AWPOLD (AWP: the older AWP with the green
AWP1Skin body, `AWPOLD.blend`).

The Glock-18, USP, TEC-DC9, M1911, Desert Eagle (`digle_default.blend`), Uzi, MP5, Pump Shotgun, M4A1, AK-47, SVD,
AWP (since 1.20 the green one with scope and bipod), knife (since 1.20 the Classic knife, `klasiknogen.blend`) and
RPG (since 1.21 the RPG-7 with wooden grips, `RPG.blend`) use Blender models. Their **Default** skin is the model's
own look from Blender; the other skins ("wraps") paint over it.

### Skin folders

Each skin is its own folder: `Assets/Resources/Skins/<weapon name>/<skin name>/`

```
Assets/Resources/Skins/
  AK-47/
    Default/        skin.json
    Desert Camo/    main.png  skin.json
    Gold/           skin.json
    ...
  Knife/
    nogektestskin/  model.fbx  main.png  grip.png  detail.png
  ...
```

A skin folder can hold any of these:

| File | What it does |
| --- | --- |
| `main.png` | Texture for the main part: slide, body or blade |
| `grip.png` | Texture for the grip, stock or handle |
| `detail.png` | Texture for the rest: barrel, magazine, scope, guard, silencer |
| `model.fbx` | A model that replaces the weapon's own (like the knife skin) |
| `projectile.fbx` | RPG only: what the skin fires instead of the rocket (the Web skin's spinning spider-web net, the Birthday skin's bitcoin), with `projectile_parts.json` |
| `skin.json` | Optional settings, e.g. `{ "name": "Gold", "main": "#D4AF37", "grip": "#141414", "detail": "#8A6E22", "smoothness": 0.75, "metallic": 0.9 }`; `"mainGlow"`, `"gripGlow"`, `"detailGlow"` (`"#RRGGBB"`) make that part glow where its picture is bright, as the neon wraps do; `"party": true` (RPG only) makes what it fires fly like the Birthday skin's bitcoin (below) |

`skin.json` can also turn a skin's own model in the hand: `"rotation": [x, y, z]` in degrees, around the grip
(the karambit uses `[0, 0, 180]`). The game first points every model's blade or barrel forward by itself, then adds this turn.
A rifle or launcher turned this way still takes the weapon's usual place (the RPG's Web skin uses `[0, 180, 0]`).

**The Birthday RPG** (since 1.22.9; free: since 1.22.17 for five kills with the RPG) is a party popper with a cake on top that shoots bitcoins: the
coin flips through the air with a trail of confetti, and bursts into confetti and small coins that bounce and lie on the
floor for a moment (`PartyRocket.cs`, `PartyCoin.cs`, `Confetti.cs`; fewer pieces on Medium, Low and phones). That is only
for show: it flies, hits and hurts exactly like the plain RPG, whose explosion stays too. Games before 1.22.9 show another
player's launcher and its coin, without the confetti. The coin in the launcher's mouth (the part "Loaded" in `parts.json`)
is gone once it is fired and comes back halfway through the reload; that works for any skin with a part of that role.
`Tools/make_birthday_rpg.py` makes both models (`RPG_Birthday.blend`, `RPG_Bitcoin.blend`); after a change there, run
`Tools/export_models.ps1`.

Colors in `skin.json` tint the texture of that part, or paint it when there is no texture. Parts with neither
keep their normal look. The weapon folder must be named like the weapon in the shop (`AK-47`, `Glock-18`,
`Desert Eagle`, `Knife`, ...). The `Default` folder is the weapon's default skin.

To add a skin, create a new folder: Unity updates `Skins/index.json` by itself, and the skin shows up in the inventory.
(If it does not, use the menu **Low Strike > Rebuild Skin Index**.)

Players whose games have different skins still see each other's. Unity also packs every skin (pictures at most
512 px, model and parts) into `Assets/Resources/SkinPacks/<weapon name>/<skin name>.bytes`, made again whenever its
folder changes (**Low Strike > Rebuild Skin Packs** makes them all). In a LAN or online game, a game that meets a
skin it does not have asks for its pack (the host sends it, getting it first from the player whose game has it); the
default look shows until it arrives, usually within a few seconds. A skin from another game only shows on the guns
that carry it; it does not go into the inventory.

Each gun keeps its own skin: a gun picked up from the ground looks the way it did in its owner's hands.

### Stickers

The **STICKERS** row under the inventory's 3D preview puts up to 4 letters on a gun. Open a slot and click a letter
to equip it. Each new letter costs **10 Tokens** to unlock on the online account and can be reused. Existing stickers
keep their positions. Drag on the preview to move the selected sticker. **TURN** (or the mouse wheel) turns the sticker
where it is, by up to 180 degrees either way, and **SIZE** resizes it; the gun stands still (since 1.22.14; before, TURN and
TILT turned the gun). **LEFT**, **TOP**, **RIGHT** and **BOTTOM** show the gun's other sides. **RESET PLACEMENT** returns it
to its original slot, upright. Placements stay with the gun across skins and are saved locally per account. Whoever picks up
a dropped gun gets it with its stickers. Games older than 1.22.14 show a turned sticker upright in the same place.

Other players see your stickers in LAN games. With a game from before stickers (1.22) everything plays as before;
only the stickers do not show. Online rooms show other players' stickers once their game server runs this version;
until then you see only your own.

The pictures are `Assets/Resources/Stickers/A.png` to `Z.png` (256 x 256, see-through round the letter), made by
`Tools/make_stickers.ps1`. On guns they are drawn a little darker than the pictures (`Shade` in `WeaponStickers.cs`,
0.85; 1 draws them as they are), so the light lilac letters still stand out on light skins; the inventory's tiles
show the pictures as they are. Where they go is worked out from each gun model's triangles (`StickerSearch.cs`): a row of
4 of one size and height, evenly spaced, on the Main parts (receiver or slide) near the receiver's middle, as large
as fits where the surface is flat or curves smoothly round the gun (a tube, a rounded receiver: the sticker bends with
it): a sticker never lies across a step or a bevel, where it would fold (`MaxBend`, `MaxCurve`).
Models where that goes wrong have their own rules in `StickerSearch.cs` (the RPGs: on the wooden heat shield, curving
round it; the Halloween M4A1, whose receiver has bones across it: smaller, between the last bone and the stock). The game's own models have their places worked out
before every build (`Assets/Resources/StickerPlaces.txt`, by `StickerPlacesBuilder`; also **Low Strike > Rebuild
Sticker Places**); a new gun or skin model needs nothing extra: the game looks at it the first time a gun with
stickers is built from it (its `model.fbx` keeps Read/Write on: the skin index turns it on).

### Blender models

- Sources: `Art/Blender/*.blend`, with their textures in `Art/Textures`
- A weapon's default model: `Assets/Resources/Models/<weapon name>/model.fbx`, with `parts.json` and the textures
  that make up its own look
- A skin's own model: `model.fbx` in its skin folder

After adding or editing a model in Blender, re-export everything (Blender must be installed):

```
powershell -ExecutionPolicy Bypass -File Tools/export_models.ps1
```

`Tools/export_models.ps1` has one line per model. A skin paints a model by part: **Main** (body, slide, blade) gets
`main.png`, **Grip** (grip, stock) the grip colour, and **Detail** (barrel, magazine, sights) the detail colour.
`--roles "Main=Cube.002;Grip=Cube"` says which Blender objects are which (every other object is a Detail), and
`--copy-textures` makes the model's own textures and colours its Default look. Without `--roles` the texture names
decide (`ruchka`/`rychka`/`wood` = grip, `skin`/`stvol`/`steel` = main, `nogen` = knife blade, `peredr` = guard).
Flat reference pictures in a .blend are left out.

The Glock-18, USP, AK-47, Desert Eagle and Pump Shotgun use the newer models (`Glock18.blend`, `USP.blend`,
`ak47.blend`, `digle.blend`, `pumpshotgun.blend`), each with its own textures as its Default look.

A `.glb` model (like the RPG's Web skin and the maps) is first turned into a `.blend`, with its textures saved to
`Art/Textures/<prefix>_<material>.png`:

```
blender -b --factory-startup --python Tools/import_glb.py -- model.glb Art/Blender/<name>.blend <prefix>
```

### Blender maps

Village, Halloween and Industrial come from `Art/Blender/<map>_map.blend`. The `.glb` files they were made from
have some round parts built along the wrong axis (tree trunks and pine trees lying on their sides, cart wheels lying
flat, the well and the cauldron on their sides, ghosts, fence spikes and lamp caps sideways). After importing one of
them again, stand those parts up once (the meshes listed are the ones that need it):

```
blender -b Art/Blender/village_map.blend --python Tools/fix_map_rounds.py -- Tree_Bark Tree_Leaves Wood_Planks Wall_Stone Water
blender -b Art/Blender/industrial_map.blend --python Tools/fix_map_rounds.py -- Tree_Bark Tree_Leaves
blender -b Art/Blender/halloween_map.blend --python Tools/fix_map_rounds.py -- Iron_Black Ghost_Sheet Cauldron_Potion
```

Then the houses of Village and Halloween are remade (their roofs sat too low, so the walls cut through them, and
their gable triangles faced inwards, so the attics showed the roof's dark underside): every roof is rebuilt to rest
on its walls, every wall faces outwards, and the houses get trim boards, ridge caps, window frames and sills, door
frames, chimney caps, and shutters in the Village. On Industrial, bombsite B becomes a brick building of three rooms
(the bomb can be planted in all of them) with two entrances, one in the north wall from the middle of the map and
one in the east wall from the lane by the warehouse; and the map gets silos, fuel tanks, a water tower, a hangar to
walk into with 20 crates in piles, an office, a guard booth, a pipe rack, more containers and cover on site A.
The old brick warehouse can be walked into as well: its two big doors open onto a low loading dock and a door in its
south wall faces the SWAT spawn; inside are steel columns, lamps and 20 crates in five piles. Both scripts can be
run again; they rebuild what they added.

```
blender -b Art/Blender/village_map.blend --python Tools/remake_houses.py -- village
blender -b Art/Blender/halloween_map.blend --python Tools/remake_houses.py -- halloween
blender -b Art/Blender/industrial_map.blend --python Tools/industrial_structures.py
```

`Tools/industrial_structures.py` lists every structure with its place; before saving, it checks that none of them
touches a wall, a building, a spawn or a bombsite letter, and prints what is in the way if one does.

Export the maps after editing them (all of them, or the ones named):

```
powershell -ExecutionPolicy Bypass -File Tools/export_maps.ps1 dune bone
```

`Tools/export_maps.ps1` lists which `.blend` each map comes from: Village `village_map.blend`, Halloween
`halloween_map.blend`, Industrial `industrialnorm.blend`, Dune `dunenorm.blend` (de_dune made in Blender, 2.57 times
the size of the old one that the game built from blocks) and Bone `bone_map.blend`. It writes `model.fbx`,
`parts.json` (each object's texture, colour, glow and see-through look) and the textures. Only what shows in
Blender's viewport is exported (a collection or object hidden with its eye stays out), nothing lying wholly outside the
map (a spare copy parked beside it), an object with several materials becomes one per material, and a solid object
whose faces point inwards (Blender draws both sides, the game only the front) is turned outwards. Pictures the
`.blend` cannot find (made on another computer, with a "текстури" folder) are looked for by name in `Art/Textures`.

**Street** (since 1.22.11) began as a script's work from the owner's drawing on paper:
`blender -b --factory-startup --python Tools/street_map.py` builds `Art/Blender/street_built.blend`. That script says what
stands where; the models are in `Tools/street/` (houses, the lorry, vehicles, furniture, trees, signs and so on), each one
a function of its own, and `blender -b --factory-startup --python Tools/street_models.py -- "Art/Blender/Street models"
[part of a name]` saves every model as a `.blend` of its own (233 of them). Since 1.22.15 the game's Street is the owner's
own: `street_map.blend`, `street_closedA.blend` and `street_closedB.blend`, that map with things added and moved by hand in
Blender. Since 1.22.18 it has twice the area, 127 by 91 metres instead of 90 by 65:
`blender -b -Y --factory-startup --python Tools/street_bigger.py` makes the three files anew out of the owner's own, kept as
`street_small.blend`, `street_small_closedA.blend` and `street_small_closedB.blend`. The two houses, the lorry and all the
owner put in stay as big as they are and move apart, and what lies between them is laid out from the tables in that script:
a shop to walk through, a market, a barn with a loft, garages, a vegetable garden, a playground and road works are new. It
writes over all three files, so do not run it again after changing them in Blender. `powershell -ExecutionPolicy Bypass -File Tools/export_maps.ps1 street` brings all three into the game (about six
minutes: the light copies below). `Tools/maps/street.json` gives the owner's pillar in the house a colour and hangs the wall
clock on it. Older games have a Street with other walls, so rooms and LAN
games on it take only games since 1.22.18; and what bots learned on the smaller one is kept apart from the new one's
(`LearnedAs` in `GameMap.cs`).

Its walls named `Block_...` are invisible: people and bots stop at them, bullets, grenades and looks go through (any
Blender map can have such walls). `-ds-test walk` works out where on a map (`-ds-map`) a person can get to and where they
would be stuck, and draws it (`walk.png`, with `-ds-capture`); with `-ds-closed-site A|B` it also lists every way onto the
closed side (`-ds-quit-done` ends the game when the test is done, about half a minute; a small hider's walk, two minutes).

**Models from BlenderKit in a map** (Street's hay bale, money, lamp, boxes, fences and so on) are made for pictures: tens
of thousands of faces and many big pictures each. `Tools/map_props.py` makes light copies of them while the map is exported
(1.3 million triangles become 13 thousand, all on one picture), and the map itself is exported without them. They go to
`Maps/<map>/props`, which the game puts into the map; small things that lie about are named `... Litter`, and people and
bullets go through them. BlenderKit's licence (Royalty Free) allows such models in a game, but **not as open files in a
public repository**: `Maps/street/props`, `closedA` and `closedB` are in `.gitignore`, as the owner's `.blend` files must
stay out too. A copy of the project without them still works: Street is a little barer, and the game walls a closed site off
itself.

**Closed versions.** A map can have its own version for small matches with one site's half shut, made by hand:
`<map>_closedA.blend` / `<map>_closedB.blend` (Dune, Village, Halloween, Industrial: `industrialClosed_A.blend` and `industrial_closedB.blend`), exported to
`Maps/<map>/closedA` and `closedB` (they share the map's textures). Street's (`street_closedA.blend`, `street_closedB.blend`)
hold only what they add to the normal map, its fences (`"adds"` in their `parts.json`), and a piece of fence more across the
gap each had left at the crashed cars (`Tools/maps/street_closedA.json`, `street_closedB.json`: `"fences"`). When a small match closes that site
the game loads that version instead of building walls, checks that no spawn can walk onto the closed site (if one can, it
says where the way in goes, in Blender's coordinates, and adds its own walls too), and marks the half nobody can
reach for the bots. Maps and sites without one get the game's walls as before.

**A map without the marked objects** below (Dune and Bone were made without them) gets them from
`Tools/maps/<map>.json` while it is exported (`Tools/map_markers.py`): the spawn and bombsite rectangles and the
letters, in the `.blend`'s coordinates, as tiles 2 cm under the floor; and ramps where bots must climb a ledge (Bone's
bases stand 1.2 m above the ground; bots climb 0.75 m). Bone: the Terrorists start in the fenced base in the
south-west, SWAT in the north-east; site A is the open ground in the north-west corner, B in the south-east.
The game reads the rest from objects with these names when the map loads:

| Object | Becomes |
| --- | --- |
| `TSpawn_Tiles`, `CTSpawn_Tiles` | Terrorist and SWAT spawn floors (players start there; they are also the buy zones) |
| `Site_Tiles` with `Decal_A`, `Decal_B` | The bombsites: the tiles nearer the painted A are site A, the others site B |

Everything else is solid, except objects whose names contain Leaves, Web, Glow, Ghost or Water, and the houses'
trim (House_Trim, Shutter_*, Roof_Ridge, Chimney_Cap), which would only narrow the gaps between houses. Bots see nobody
through Leaves (big enough ones, not a tuft of grass). An object named `Window_...` is a window that bots do not shoot
through (people do), with its glass beside it as `... Clear_Glass`; one for each window, as Street has them: the windows
of the other maps' houses are all one object, painted on solid walls. `"windows"` in `Tools/maps/<map>.json` puts invisible
ones, `Window_Hole_...`, across the holes in a wall that have nothing in them (Street's abandoned house). From these the game
also bakes the bots' NavMesh, plans their routes to the sites, and draws the radar from above, leaving out objects
named `...Ceiling...` (roofs over rooms people walk in, like site B's) so the radar shows the rooms. A new map also needs
a line in `MapCatalog` (`GameMap.cs`) with its name, description and lighting (Halloween is lit as night).

## Rules

- One Terrorist carries the bomb (C4). Hold **E** on site A or B (on the Blender maps: on the site's painted floor)
  for 3 seconds to plant it; it explodes after
  40 seconds. SWAT defuse it by holding **E** next to it: 10 seconds, or 5 with a defuse kit. If the carrier dies,
  the bomb drops and any Terrorist can pick it up by walking over it (G drops it on purpose).
- Terrorists win by eliminating SWAT or when the bomb explodes. SWAT win by eliminating the Terrorists before
  the bomb is planted, by defusing it, or when the round time runs out without a plant.
- Buying is only possible in your own team's spawn area, during the first 25 seconds of a round; selling your
  own guns there during the first 30 seconds.
- Friendly fire (menu option): when on, teammates' bullets and rockets hurt each other.
- Money: start $800, win $3250, loss $1400 (+$500 per loss in a row), kill $300 (AWP $100, knife $1500),
  planting or defusing $300, and +$800 for Terrorists who planted but lost the round.
- Survivors keep their weapons and armor for the next round.
- **First shot:** a gun that has not fired for 3 seconds fires its next shot exactly where it is aimed, with no
  spread at all (the crosshair closes up to show it); not the pump shotgun's pellets. Bots get it too, but their
  own aim is still not perfect.
- **The pump shotgun** spreads its pellets 15% less since 1.22.10 (3.825 degrees, 4.675 running). One that has not fired for
  **2 seconds** spreads them half as wide (`WeaponInstance.RestFactor`), standing or running; the crosshair shows it. In
  the air it is as wild as ever.
- **The USP's muffler** (since 1.22.10) is on every USP skin, painted to match. Its shots are quiet and hardly flash: players
  hear them up to 45 m away instead of 110 m, and enemy bots notice them within 25 m instead of 60 m. The damage is the same.
- **Shooting through things** (since 1.22.11): bullets go through doors, planks, thin walls and the corners of crates and lose
  some of their damage there (20% to 65%, by the thickness), through three things at most. How thick a thing may be depends
  on the gun (`Pierce` in `WeaponData.cs`: 22 cm for the pump shotgun, 28 to 32 cm for pistols and submachine guns, 45 cm
  Desert Eagle, 50 to 55 cm rifles, 80 cm SVD, 95 cm AWP). The knife and the RPG do not. The kill feed says WALLBANG.
- **Bots and grenades** (since 1.22.11): they buy up to three with the money left after gun and armor (in the first round some
  take them instead of armor). Since 1.22.14 they know throws by heart, as players do (`BotController.Lineups.cs`): while
  everyone waits for the round to start, each works out what it throws from where on its way: at the places the other side's
  people like to stand, just before its way comes in sight of them, round the corners, and onto the ways the others come by at
  that time. They tell each other where they see someone and throw there (that is what they keep the plain grenade for; it
  reaches 25 m, a molotov 45 m), and at whoever defuses the bomb; they put smoke between themselves and someone far away, over
  the plant and over the defuse. They keep flashbangs out of their teammates' eyes and look away from their own. All bots
  together take at most 2 ms of a frame for working throws out.
- **Bots, leaves and windows** (since 1.22.16): bushes and the crowns of trees hide you from bots as they hide you from people;
  bullets, grenades and people go through them as before. Bots do not shoot or throw through windows, with glass or boards in
  them, open or empty. Someone they see behind one they go after through the door, or watch from their post (Terrorists on
  their way to a site carry on); shot at through one, they first get out of the way behind something near, and come then.
  People do shoot through windows.
- Each round every Terrorist bot goes for site A or B, each with a 50% chance; the bomb goes where its carrier
  went.
- Everyone moves like a person: legs walk and run in step with their speed, bend into a squat when crouching
  (a smaller target, head included), tuck up in a jump, and on death the knees give way and the body falls away
  from whoever shot it, arms and gun over its head. Bots sometimes crouch while holding an angle.
- **Bots reload in cover** (since 1.22.10, on every difficulty): with an enemy about they run behind the nearest thing that
  hides them (a wall, a crate, a car), crouch if it is low, and come back when the gun is loaded. At their post they step
  behind something near, or crouch. With nothing to hide behind they dodge from side to side, and if an enemy comes close
  they pull the pistol. SWAT do not hide while a planted bomb is about to go off.
- Free ammo at the start of every round (from round 2): pistols +20, Uzi +48, MP5 / AK-47 / M4A1 +40, pump shotgun +8,
  AWP +10, SVD +15, RPG +5 reserve ammo (set per weapon by `RoundAmmoBonus` in `WeaponData.cs`).

## Code

All in `Assets/Scripts`:

| File | What it does |
| --- | --- |
| `GameManager.cs` | Match flow, rounds, money, buy zones, spawning, spectator camera |
| `GameMap.cs` | The list of maps (`MapCatalog`) and what every map gives the game: spawns, sites, bot routes, radar |
| `MapBuilder.cs` | Builds de_dune from a grid (sites, buy zones) and bakes the bots' NavMesh |
| `ModelMap.cs` | Loads a Blender map and finds its spawns, buy zones and bombsites, bot routes and radar |
| `PlayerController.cs` | First-person movement, shooting, recoil, scope, planting/defusing |
| `BotController.cs` | Bot AI: buying, round plans per team, sight, hearing, combat, the bomb |
| `BombManager.cs` | The C4: carrying, dropping, planting, defusing, timer and explosion |
| `CharacterBody.cs` | The third-person body: jointed model (one skinned mesh) posed by code for walking, crouching, jumping and dying; gun with skin, hit box, footsteps |
| `Combatant.cs` | Health, armor, money, weapons — shared by everyone |
| `NetSession.cs`, `NetProtocol.cs` | LAN multiplayer: hosting, finding games, snapshots and events over UDP |
| `RemotePlayerController.cs`, `PuppetController.cs` | Another PC's player on the host / everyone else on a client |
| `WeaponData.cs` | Weapon stats and prices |
| `GameUI.cs` | Menus, HUD, buy menu, scoreboard (IMGUI) |
| `Rocket.cs` | RPG rocket flight and explosion damage |
| `GameManager.Modes.cs`, `BotController.Modes.cs`, `GameUI.Modes.cs` | Deathmatch and hide and seek: their rules, how bots play them, what the screen shows |
| `Grenades.cs`, `GrenadeModels.cs`, `Combatant.Grenades.cs`, `BotController.Grenades.cs`, `BotController.Lineups.cs`, `Splinters.cs` | The five grenades: flight and effects, their models, carrying and throwing them, bots, the bits a blast throws about |
| `NetSession.Extras.cs` | What 1.22.11 and 1.22.12 add to the network messages (grenades, modes), so that older games still understand the rest |
| `NetSession.Parts.cs` | Messages too big for one packet, in pieces (matches with more than 10 players in a team, since 1.22.17) |
| `GameManager.Crowd.cs`, `NetSession.Crowd.cs`, `Everyone.cs` | Matches without any player limit (since 1.22.18): how the bots come in while the match runs, what guests are sent of so many, and where everyone stands, read once a frame |
| `FreeSkins.cs` | The kills that unlock the free skins (since 1.22.17) |
| `SmokeCloud.cs`, `Shaders/Smoke.shader` | A smoke grenade's cloud: one mesh, lit and turned by the graphics card (since 1.22.16; inside one, Intel graphics draw 2.5 times as many frames) |
| `BotController.Cover.cs`, `BotController.Windows.cs` | How bots reload in cover, and what they do about windows |
| `ViewModelInspect.cs`, `KarambitSpin.cs`, `Balisong.cs`, `KnifeTricks.cs` | How weapons come out and are looked over on F; the knives' own moves |
| `GameUI.Trade.cs` | The TRADE screen (the server's side is `online-server/trades.py`) |
| `SelfTests.cs`, `SelfTests.Modes.cs` | Checks started with `-ds-test` (below) |
| `WeaponSkins.cs`, `SkinPreview.cs` | Pistol skins, the equipped choice, and the inventory's 3D preview |
| `WeaponStickers.cs`, `StickerSpots.cs`, `StickerSearch.cs`, `GameUI.Stickers.cs`, `NetSession.Stickers.cs` | Stickers: the letters chosen for each weapon (saved), putting them on guns, where they go on any gun model, the inventory's STICKERS row and letter picker, and stickers in network games |
| `GameUI.Admin.cs` | The admin panel (admin accounts only; the server's side is `online-server/admin.py`) |
| `GameUI.Promo.cs` | Promo codes: the PROMO CODE screen, and the admin panel's page that makes them (the server's side is `online-server/promo.py`) |
| `Resources/Fonts/LiberationSans.ttf` | The letters of the browser version (Liberation Sans, SIL Open Font License, its text beside it): a browser lends a game no fonts, and the one inside Unity has no Ukrainian letters |
| `Tutorial.cs`, `GameUI.Halloween.cs` | The tutorial's steps and training bot; its panel, the tutorial offer, buying skins with Tokens |
| `Ballistics.cs`, `Effects.cs`, `SoundFX.cs`, `WeaponModels.cs` | Hitscan, visuals, generated sounds, gun models |
| `GameSettings.cs` | Graphics quality, frame limit, FPS counter, volume, sensitivity (saved) |
| `Accounts.cs` | Accounts on this computer: sign up, log in (hashed passwords), each account's skins and friends |
| `Friends.cs` | Friend requests and who is online on the network (its own thread, so it runs in the background too) |
| `GameInput.cs`, `TouchControls.cs` | All player input in one place: keyboard and mouse, or the on-screen controls on a phone |
| `VisibilityCuller.cs` | Skips drawing players hidden behind walls, tested right before each frame |
| `MapShadows.cs` | The maps' shadows from light meshes of their own (since 1.22.18; on Intel graphics Street runs a third faster) |
| `EffectPool.cs` | Reuses effect and sound objects instead of creating new ones per shot |
| `RenderScaler.cs` | Draws the 3D view at the chosen 3D resolution and stretches it to the screen |
| `PerfStats.cs` | FPS, CPU and GPU time per frame, draw-call counts (FPS counter and `-ds-perf`) |

Test options for the built game: `-ds-perf` logs FPS, CPU/GPU time, draw batches and how many players in view were
drawn every 5 s, `-ds-nocull` turns the wall culling off for comparing, `-ds-quality low|medium|high`,
`-ds-fps <limit>` and `-ds-scale <0.25-1>` set graphics for one run without saving, `-ds-autostart -ds-side spectate`
starts a bots-only match, `-ds-map <dune|village|christmas|industrial|bone|street>` plays that map (not saved; a hidden one such as halloween only in a
build that has its files),
`-ds-radar-png <file>` saves the map's radar picture, `-ds-view "x,y,z,tx,ty,tz;..."` shows the map from these
camera spots (looking at the second point, 2 s each, without the menu; one screenshot each with `-ds-capture`),
`-ds-pose-gallery` puts a row of figures in every pose (stand, walk, crouch, jump, dying, dead) in the sky over the
map and shows them from the side (with `-ds-capture`: a picture to check the animations), `-ds-sell-test`
(with `-ds-money 5000`, also on a LAN client) buys and sells in round 1 by itself and logs each step, and `-ds-give rpg -ds-equip rpg Web -ds-fire-test` gives the
player a weapon and skin and fires every 3 s, with `-ds-capture <folder>` (a full path) taking a screenshot just after.
Otherwise `-ds-capture <folder>` takes a screenshot every 8 s (`-ds-capture-every <seconds>` changes it).
`-ds-touch` shows the phone controls on a PC (the mouse is one finger; `-ds-touch-layout` opens the button editor,
`-ds-touch-demo` moves FIRE and enlarges JUMP for one run without saving), `-ds-crosshair` opens the crosshair page and
`-ds-crosshair-demo` shows a different crosshair for one run without saving it, `-ds-friends` opens the friends screen, `-ds-friend-request <nickname>` sends a request, `-ds-accept-friends`
accepts every request and `-ds-hide-status on|off` sets the online status (two games on one PC with their own
`-ds-accounts-file` can test friends), `-ds-hidefps` hides the FPS counter for one run (clean screenshots), and `-ds-background` keeps a test running
when its window is not in front. Tests skip the log-in screen
(`-ds-account-screen [signup]` shows it); `-ds-login <nickname> <password>` logs in (signing up when there is no such
account), and `-ds-accounts-file <file>` keeps test accounts out of the real `accounts.json`.
`-ds-difficulty <easy|normal|hard|extreme>` sets the bots, `-ds-players <n>` or `<terrorists>v<swat>` the players per team (any number), and
`-ds-attack <a|b>` sends the Terrorist bots to that site every round. `-ds-mode <bomb|deathmatch|hideseek>` plays that mode
(`-ds-mode-time <seconds>` and `-ds-hide-time <seconds>` make it shorter, `-ds-seeker me|bot|guest|<name>` says who seeks first,
`-ds-no-small-hiders` keeps whoever hides as big as everyone), `-ds-no-grenades` plays without grenades, `-ds-bot-grenades` logs what
bots do with theirs (`-ds-bot-grenades-for t|swat` gives them only to that team's bots), and `-ds-test wallbang|grenades|frag|aim|throws|net-grenades|mode|walk|small|stickers` checks shooting through
things, the grenades (all of them, whom the plain one hurts, how well bots throw them, where throws from all over the map end up, or as a LAN guest), the mode, where one can walk (in hide and seek: one of the small ones), how big those who hide are (in a LAN or online game: how big everyone is in that copy of it), or turned stickers, and writes it to the log.
`-ds-test leaves|windows|smoke|knives` checks what bots see through leaves, whether they shoot through any window (Street; with
`-ds-windows <first> <how many>` also what they do about someone behind each of these), how fast smoke is drawn (alone, with
`-ds-fps 0`), or shows every move of the knife in hand (`-ds-hold knife -ds-equip Knife Kukri`; `-ds-knife <name>` one of them,
`-ds-knife-steps <n>` in so many pictures, `-ds-knife-fps <n>` so many a second; `-ds-knife-busy` cuts the tricks short with hits, other weapons, a grenade and death instead and checks that the knife comes back). `-ds-see-through-leaves` and `-ds-shoot-through-windows` give bots back what they
could until 1.22.15, to compare. `-ds-test run|fourth|free|big|limit` checks hiding bots that see the seeker (`-ds-seeker me`), that every
fourth one found seeks too, the kills that unlock free skins (it saves them: use another `-ds-accounts-file`), and a match with many
players (where they start, how fast it runs), and how many players this account may have in a team. `-ds-test volume` measures how
loud the game and a voice come out at several volumes (with `-ds-host`, and a guest: voices are only in network games), and `-ds-volume <percent>` sets the volume for one run. `-ds-tutorial` starts the tutorial at once, and
`-ds-cheats-test` (logged in as an admin) turns every cheat on with the console, flies up and
shoots with the aimbot, goes through three guns, dives through the floor, flies out of the spawn and buys there after
the buy time, and logs what each cheat did; `-ds-pause-menu` opens the pause menu once the match is on, and
`-ds-voice-volume <name> <0-1>` turns that player's voice down; `-ds-cheats-everyone [seconds]` (an admin host) turns on cheats
for everyone, and off again after that long. `-ds-tutorial-test` plays it through by itself with pretend controls (logging each step, a screenshot of each with
`-ds-capture`) and presses FINISH. On a Blender map the log says how far it is to
walk from each spawn to each site ("no way" means the bots cannot get there), `-ds-navmesh-obj <file>` saves
where bots can walk as an `.obj`, and `-ds-hide <text>` stops drawing the map parts whose names contain it (with
`-ds-perf`, to find what costs frame time); `-ds-part-shadows` lets every part of a map cast its own shadow, as until 1.22.17.
Stickers: `-ds-stickers "all=ABCD;awp=Z_Z"` (or `none`) sets the stickers for one run without saving (a weapon id or
name, or `all`; `_` an empty place; quote it), `-ds-sticker-picker <1-4> [letter]` (with `-ds-inventory <weapon>`)
opens the letter picker on that place (and tries that letter on), `-ds-sticker-side <0-3>` shows the gun from the left, the top,
the right or below there and `-ds-sticker-close` from near, as while a sticker is turned, `-ds-preview-yaw <degrees>` keeps the inventory's
preview turned that way (270: the stickers' side) and `-ds-sticker-zoom` keeps it moved in on the stickers,
`-ds-sticker-spots [folder]` logs where the stickers go on every gun model, how long finding it took and whether the
stored places match (with a folder it also writes each model's triangles there), `-ds-sticker-gallery` shows an
AK-47 with the run's stickers on the ground and in someone's hands from 1.5 to 25 m (with `-ds-capture`, on the
first map: with `-ds-map` it is set up on the menu's map before that one loads, and some views are missed),
`-ds-sticker-shade <0.3-1>` draws the stickers on guns that bright for one run (1: as bright as the pictures),
and `-ds-no-sticker-net` makes a game act like one from before stickers on the network (tests of old and new games
together; `-ds-drop-test` with `-ds-stickers` also drops the player's main gun).

Profiling: **Low Strike > Build Windows Game** has a development twin, `DesertStrikeSetup.BuildWindowsProfiling`
(→ `Builds/WindowsProfiling`). Start that build with `-ds-profile Logs/prof.raw` to record 600 frames of a round,
then run `Unity -batchmode -quit -projectPath . -executeMethod ProfileReport.Analyze -profileFile Logs/prof.raw`
for a text report (`Logs/prof.txt`) of where each frame's time goes.
