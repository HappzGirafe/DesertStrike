# Онлайн-сервер LOW STRIKE

Сервер акаунтів, друзів і кімнат для гри через інтернет. Працює на звичайному домашньому ПК з Windows (навіть через
5G без статичної IP-адреси): гравцям не потрібні VPN, налаштування роутера чи відкриті порти.

```text
Гравці ── HTTPS ──> api.<домен> ── Cloudflare Tunnel ──> API на цьому ПК (127.0.0.1:8000) ── SQLite (data\)
   │                                                        │ запускає й стежить
   └──── UDP (гра й голос) ──> адреса playit.gg ── playit ──> Unity game host (127.0.0.1:27115), одна кімната
Сайт (GitHub Pages) і гра беруть адресу API з https://happzgirafe.github.io/DesertStrike/online.json
```

- `lowstrike_server.py`: публічний API (тільки 127.0.0.1, з інтернету лише через тунель) і внутрішній
  API на 127.0.0.1:8001, куди Unity-хости щосекунди звітують. Він же запускає по одному Unity-хосту на кожен слот
  (`-batchmode -nographics`: без вікна) і перезапускає їх, якщо вони впали.
- Паролі зберігаються лише як хеш Argon2id; сесії керовані (вихід їх завершує). Квиток входу в кімнату підписаний
  `GAME_JOIN_SECRET`, діє 2 хвилини й один раз.
- `tests\smoke_test.py` перевіряє весь API: `.venv\Scripts\python.exe tests\smoke_test.py`.

## 1. Встановлення й `.env`

1. Розпакуйте `LowStrike-Server.zip`, наприклад у `C:\LowStrike-Server` (у ньому `game\` — гра, `online-server\` — сервер).
2. Якщо Python ще немає: `winget install -e --id Python.Python.3.13`
3. У PowerShell:
   ```
   powershell -ExecutionPolicy Bypass -File C:\LowStrike-Server\online-server\scripts\setup.ps1
   ```
   Він створює `.venv`, ставить залежності і пише `online-server\.env` з двома новими випадковими секретами, версією
   гри та шляхом до `game\LowStrike.exe`. Наприкінці показує, що ще треба заповнити (кроки 2 і 3).
   `.env` — секретний файл: не надсилайте його й не кладіть у Git.
4. Щоб ПК не засинав (від мережі): `powercfg /change standby-timeout-ac 0`

## 2. playit.gg: UDP-тунель для гри

1. Встановіть playit з https://playit.gg/download (Windows), запустіть і прив'яжіть агент до свого акаунта за
   посиланням, яке він покаже.
2. На playit.gg: **Tunnels → Add tunnel**: тип **UDP**, Local address `127.0.0.1`, Local port `27115`,
   Proxy Protocol — **None** (якщо увімкнете, сервер усе одно його розбере).
3. playit покаже зовнішню адресу, наприклад `xyz.gl.at.ply.gg:12345` (або `147.185.x.x:12345`). Впишіть її в `.env`:
   ```
   ROOM_SLOTS_JSON=[{"id":"room-1","local_udp_port":27115,"public_udp_host":"xyz.gl.at.ply.gg","public_udp_port":12345}]
   ```
   Адреса може не збігатися з вашим доменом — так і має бути. Якщо адреса зміниться, просто змініть її тут і
   перезапустіть сервер: гравцям нову гру ставити не треба.
   На безкоштовному тарифі до 4 портів. Якщо UDP-тунель не пропонують, потрібен тариф із ним
   (https://playit.gg/support/playit-premium/); TCP замість UDP не підходить.
4. Інсталятор playit для Windows ставить його службою (процес `playitd`), і він запускається разом із Windows сам.
   Якщо у вас інакше — впишіть у `.env` `PLAYIT_EXE=<шлях до playit.exe>`, і крок 5 зробить для нього автозапуск.

## 3. Cloudflare Tunnel: HTTPS-адреса для API

Потрібен домен (наприклад, з Infomaniak), доданий у Cloudflare.

1. Cloudflare → **Add a domain** → тариф Free. Перевірте, що Cloudflare переніс усі наявні DNS-записи (пошта: MX,
   TXT тощо), і лише тоді в Infomaniak (Manager → домен → DNS → змінити DNS-сервери) поставте два nameserver-и
   Cloudflare.
2. Встановіть cloudflared: `winget install --id Cloudflare.cloudflared`
3. Cloudflare → **Networking → Tunnels → Create Tunnel**, назва `lowstrike`, Windows. Скопіюйте команду з розділу
   Install and Run (`cloudflared.exe service install <токен>`) і виконайте в PowerShell **від адміністратора**:
   cloudflared стане службою Windows і запускатиметься сам.
4. У тунелі: **Routes → Add route → Published application**: Hostname `api` + ваш домен, Service URL
   `http://127.0.0.1:8000`. Порт 8001 у тунель **не додавайте**.
5. У `.env`: `LOWSTRIKE_DOMAIN=<домен>` і `PUBLIC_API_URL=https://api.<домен>`.

Ще без домену: можна тимчасово взяти Tailscale Funnel (безкоштовно, своє HTTPS-ім'я `https://<ПК>.<tailnet>.ts.net`):
встановіть Tailscale, увійдіть і виконайте `tailscale funnel --bg 8000`; цю адресу впишіть у `PUBLIC_API_URL` і в
`online.json` (крок 4).

## 4. Сайт і `online.json`

1. У репозиторії впишіть адресу API у `Website/online.json`: `{"api": "https://api.<домен>"}`, потім
   `python Tools/build_site.py`, commit і push. Тепер гра (PLAY ONLINE) і блок Play Online на сайті знаходять сервер.
   Поки там `""`, гра пише «Online play is not open yet», а сайт — «Opening soon».
2. Сайт лишається на GitHub Pages і працює, навіть коли сервер вимкнений. Якщо хочете сайт на своєму домені: GitHub →
   Settings → Pages → Custom domain `www.<домен>`; у Cloudflare DNS: `CNAME www → happzgirafe.github.io` і для
   кореневого домену A-записи `185.199.108.153`, `185.199.109.153`, `185.199.110.153`, `185.199.111.153`
   (усі «DNS only», сіра хмарка). До того сайт лишається на https://happzgirafe.github.io/DesertStrike/.

## 5. Запуск і автозапуск

```
cd C:\LowStrike-Server\online-server
powershell -ExecutionPolicy Bypass -File scripts\start.ps1               # запустити (без вікон)
powershell -ExecutionPolicy Bypass -File scripts\status.ps1              # що працює, чи відповідає з інтернету
powershell -ExecutionPolicy Bypass -File scripts\install-autostart.ps1   # автозапуск (у PowerShell від адміністратора:
                                                                          # разом із Windows, ще до входу)
powershell -ExecutionPolicy Bypass -File scripts\stop.ps1                # зупинити
powershell -ExecutionPolicy Bypass -File scripts\uninstall-autostart.ps1 # прибрати автозапуск
```

Автозапуск — це завдання Windows: стартує з ПК, піднімає сервер за хвилину, якщо той упав, і перевіряє кожні
5 хвилин. Після обриву 5G чи рестарту тунелів усе відновлюється само; кімнати, хост яких мовчить 45 с, закриваються.
Журнали: `logs\api.log`, `logs\unity-room-1.log`. Базу `data\lowstrike.sqlite3` час від часу копіюйте (бекап).

## 6. Перевірка через інший інтернет

На другому ПК або телефоні **не в домашній Wi-Fi** (наприклад, через мобільний інтернет) встановіть Low Strike тієї ж
версії, натисніть **PLAY ONLINE → LOG IN / SIGN UP ONLINE**, зареєструйтеся і створіть кімнату. Другий гравець (інший
акаунт) заходить у неї (JOIN, QUICK JOIN або за кодом), власник тисне **START MATCH**. Голос: V у матчі.

## Більше кімнат одночасно

Один Unity-хост = один матч. Для другої кімнати: ще один UDP-тунель у playit на `127.0.0.1:27125` і ще один запис у
`ROOM_SLOTS_JSON` (`"id":"room-2","local_udp_port":27125,...`), потім `stop.ps1` і `start.ps1`. Код міняти не треба.

## Відгуки на сайті й навчання ботів (з 1.20)

**Відгуки** (`reviews.py`). Сайт показує відгуки з `GET /reviews`, а форма на сайті надсилає `POST /reviews` з ніком і
паролем онлайн-акаунта: сервер перевіряє пароль так само, як при вході (Argon2, блокування після 8 помилок на 15
хвилин), і не зберігає його. Один відгук на акаунт (новий замінює старий); посилання заборонені; текст показується
лише як текст. Писати можна тільки зі сторінок сайту (`REVIEW_ORIGINS` у `.env`, за замовчуванням
`https://lowstrike.lokvetia.com,https://happzgirafe.github.io`). Прибрати відгук із сайту:

    .venv\Scripts\python.exe lowstrike_server.py --hide-review <нік>     (повернути: --show-review <нік>)

Коли акаунт видаляють, його відгук зникає разом із ним.

**Знання ботів** (`bot_knowledge.py`). Кожен матч, який рахує гра (ігрові хости онлайн-кімнат, LAN-хост, одиночна гра
з онлайн-акаунтом), записує, де стоять люди кожної команди і звідки вони вбивають (клітинки 3 м). Після матчу це йде на
API: хости онлайн-кімнат через внутрішній порт, гравці зі своїм входом (їхні дані важать удвічі менше, не частіше
разу на хвилину). Усе складається в одну таблицю `bot_knowledge`; вага клітинки зменшується вдвічі за 14 днів, тож
важить те, що люди роблять зараз. Ігри завантажують `GET /bot-knowledge/<мапа>` і тримають копію в себе. Боти
користуються цим в онлайн-кімнатах і на складності Hard та Extreme: цілять туди, звідки люди стріляють, швидше
реагують на ворога саме там, займають позиції, які люди люблять тримати. Спочатку база порожня: боти вчаться з
перших же матчів.

**Стилі гравців** (`tactics.py`, міграція 11). Хост онлайн-кімнати стежить за кожним гравцем у кожному раунді: яким
шляхом і в якому темпі він іде (місце кожні 5 м і коли він його покинув), на яку точку, де і як тримає позицію, з чим
починає раунд і звідки вбиває. Це стиль гравця на мапі (останні 8 раундів за кожну сторону); після матчу хост шле
стилі через внутрішній порт, таблиця `player_tactics` тримає один на акаунт і мапу. Боти беруть стилі інших гравців
(`GET /internal/tactics/<мапа>`; ігри поза онлайн-кімнатами — публічний `GET /tactics/<мапа>`, без ніків) і грають
їхні раунди: тими самими шляхами, на ті самі точки, з тією самою зброєю. Коли гравець виходить із матчу (або губить
зв'язок), його гравця бере бот і грає далі його стилем, доки той не повернеться. LAN і одиночна гра тримають стилі на
комп'ютері (`Tactics/<мапа>/<нік>.json`).

## Tokens (з 1.20)

`tokens.py`: ігрова валюта на онлайн-акаунті (`users.halloween_tokens`, міграція 8), куплені скіни (`owned_skins`) і
денний облік (`token_days`). 1 токен за вбивство, 5 за виграний матч, помножені на складність ботів (`DIFFICULTY_PAY`:
Easy x0, Normal x1, Hard x1.5, Extreme x2). Матчі онлайн-кімнат платить хост через
внутрішній heartbeat (кожен гравець зі своїми вбивствами, один раз на матч, без денної межі). Одиночні матчі з ботами гра
надсилає сама (`POST /tokens/match`): сервер перевіряє, що такий матч міг бути (раунди, вбивства, тривалість), не
частіше 12 на годину; денної межі немає (з 1.22.5, до того було 40 на день). `GET /tokens` — баланс, куплені скіни й ціни; `POST /tokens/buy`
купує скін (ціни в `SHOP` у `tokens.py`: AK-47 Halloween 150, M4A1 Halloween 150, ніж Classic Halloween 500, karambit 400, Balisong 750, Gold Karambit і Gold Balisong по 1000, AWP_1skin 100, nogektestskin 1000, digle 750, RPG Web 400, AWP AWPOLD 750; неонові Neon Cyan / Pink / Green / Yellow на кожну зброю по 90, ніж 100; Gold і Pink Scribble на кожну зброю по 75, ніж 100). З 1.22.6 скіни Halloween (AK-47 і M4A1 Halloween, ніж Classic Halloween, RPG Web) більше не продаються (`NOT_SOLD` у `tokens.py`): `POST /tokens/buy` відповідає 404, хто купив — лишає їх собі, а адмін і далі може їх дати чи забрати. `POST /tokens/open` відкриває кейс (`CASES`: Neon case 85, Old case 120; кейса Halloween з 1.22.5 немає) і дає скін, якого в гравця ще немає (що дорожчий, то рідший). `Tools/check_skin_prices.py` звіряє `"tokens"` у кожному `skin.json` з `SHOP`. Перевірка:
`tests/smoke_test.py`.

**Ice case (з 1.22.7)** — кейс за 700 Tokens (`ODDS_CASES` у `tokens.py`). Кожне відкриття дає рівно один приз:
Ice Mummy (новий персонаж) — 1%; один із Grinch / Santa Claus / Christmas Elf — 10% разом (по 10/3 % кожен, ніколи двох
одразу); M4A1 Ice — 20%; рукавиці Ice — 15%; Tokens — 54% разом (100 Tokens — 30%, 250 — 15%, 500 — 7%, 1000 — 2%).
Кидок робить `random.SystemRandom()`. Персонажів, M4A1 Ice і рукавиці Ice тепер можна отримати лише з кейса: вони в
`NOT_SOLD` (`POST /tokens/buy` відповідає 404; хто вже купив персонажа за 3000, лишає його собі), а в `SHOP` мають
номінальні ціни (Ice Mummy 10000, M4A1 Ice 1500, рукавиці Ice 1000, три різдвяні персонажі, як і раніше, по 3000), щоб
адмін міг їх дати чи забрати. Якщо випала річ, яка в гравця вже є, він отримує Tokens: сервер кидає ще раз лише серед
чотирьох призів Tokens (30:15:7:2), тож кейс можна відкрити завжди. Призи Tokens нараховуються одразу (не в денний
підсумок `today`) і ніколи не записуються в `owned_skins`; річ записується з ціною 700. Усе відкриття — одна
транзакція, з тим самим лімітом, що й в інших кейсів. Відповідь `POST /tokens/open` — звичайна, плюс `won`
(`character/Grinch`, `m4a1/Ice`, `glove/ice` або `tokens/250`), `duplicate` (річ, яка вже була й стала Tokens, інакше
`""`) і `prize` (скільки Tokens дано, інакше 0); якщо Tokens менше 700 — 409 «Not enough Tokens.». `GET /tokens`
показує Ice case лише грі 1.22.7 і новішій (за заголовком `X-Game-Version`, `ICE_CASE_FROM`), з полем `odds`: шанси у
відсотках у тому ж порядку, що й `items`. Старіша гра (або запит без версії) його не бачить і не може відкрити (426
«Update Low Strike to open the Ice case.»); усі інші відповіді для неї такі самі, як були. `Tools/check_skin_prices.py`
перевіряє й речі, які дає лише кейс: вони є в `SHOP` і в `NOT_SOLD`, кейс їх містить, а `skin.json` скіна має
`"fromCase": "ice"`. Шанси перевіряє `tests/test_ice_case.py` (200 000 кидків із фіксованим зерном генератора, без
мережі): `.venv\Scripts\python.exe tests\test_ice_case.py`.

**Три скрині (з 1.22.8)** — `NEW_BOXES` у `tokens.py`. **Knife box** за 600 — звичайний кейс зі скінами (`CASES`
"knife"): усі моделі ножа (karambit, Balisong, Gold Karambit, Gold Balisong, nogektestskin, Crimson Karambit, Crimson
Balisong), що дорожчий, то рідший (вага 1 / ціна: для нового гравця karambit 30,6%, Balisong 16,3%, Gold Karambit /
Gold Balisong / nogektestskin по 12,2%, Crimson Karambit / Crimson Balisong по 8,2%); дає лише ніж, якого в гравця ще
немає (і ніколи той, що він виставив на маркет), а коли є всі сім — 409 «You have every skin of this case already.».
**White box** за 500 і **LS box** за 400 — кейси з шансами, як Ice case (`ODDS_CASES` "white" і "ls"): White — M4A1 /
Desert Eagle Whiteout по 12%, USP Whiteout 14%, AWP Whiteout 6%, AK-47 Porcelain 10%, рукавиці White 10%, Tokens 100 /
250 / 500 / 1000 — 22 / 10 / 3 / 1%; LS — рукавиці LS 10%, AK-47 Riptide 20%, Tokens 100 / 250 / 500 / 1000 — 38 / 22 /
8 / 2%. Річ, яка вже є (або виставлена на маркет), стає Tokens, як в Ice case. Десять нових речей (`BOX_ITEMS`) є в
`SHOP` з номінальними цінами (щоб адмін міг їх дати) і в `NOT_SOLD`. Гра до 1.22.8 (або запит без `X-Game-Version`)
скринь не бачить, а відкрити їх не може (426 «Update Low Strike to open the Knife box.», «… the White box.», «… the LS
box.»); список `shop` для неї — без нових речей, тобто такий самий, як був (`NEW_BOXES_FROM`). Перевірка:
`.venv\Scripts\python.exe tests\test_boxes.py`.

## Маркет (з 1.22.8)

Гравці продають одне одному свої речі за Tokens (`market.py`, таблиці `market_listings` — виставлене зараз, і
`market_sales` — усі продажі; міграція 13):

- `GET /market` — відповідь `GET /tokens` плюс `market`: `tax_percent`, `min_price`, `max_price`, `max_listings`,
  `listings` (`id`, `item`, `price`, `seller`, `mine`; за річчю, тоді від найдешевшої, тоді від найстарішої; до 500,
  свої завжди серед них) і `sold` (10 останніх продажів гравця: `item`, `price`, `tax`, `got`, `buyer`, `sold_at`).
- `POST /market/sell` `{item: "ak47/Riptide", price}` — виставляє свою річ: ціна лише ціле число від 10 до 100000
  (інакше 422), не більше 30 речей одночасно (409); відповідь додає `listed` (id продажу). Чужа чи вже виставлена річ — 404.
- `POST /market/cancel` `{id}` — знімає свій продаж: річ повертається з тією ціною й датою, що були (404 «That sale is over.»).
- `POST /market/buy` `{id}` — купує за ціну продажу; відповідь додає `bought`. 404 — уже продано; 409 — свій продаж,
  така річ уже є, або не вистачає Tokens.

Покупець платить ціну, продавець отримує ціну мінус податок 10%, округлений угору до цілих Tokens:
`tax = (price * 10 + 99) // 100` (100 → 10 → 90, 15 → 2 → 13, 10 → 1 → 9); податок не отримує ніхто. Поки річ
виставлена, її немає в `owned_skins`, але вона й далі рахується гравцевою: `POST /tokens/buy` відповідає 409 «You are
selling that on the market. Cancel the sale to get it back.», кейси її не дають (кейс із шансами дає замість неї
Tokens), а `GET /tokens` для всіх версій має список `selling`. Кожен крок — одна транзакція, яка читає продаж наново,
тож двоє покупців одного продажу не отримають його обидва, а Tokens не підуть у мінус. Ліміти на гравця: `GET /market`
60 на хвилину, кожна дія 60 на годину. Продажі пишуться в журнал сервера рядками `[market] …`. Адмін, який «дає»
виставлену річ, нічого не змінює, а якщо «забирає» — знімає й продаж. Гра до 1.22.8 отримує 426 «Update Low Strike to
use the market.». Перевірка: `.venv\Scripts\python.exe tests\test_market.py`.

**Повернення до сервера старішого за 1.22.8.** Старий код не знає ринку: виставлені речі для нього зникають з
інвентарів, і старі магазин та кейси можуть видати їх знову (а 1.22.8 потім побачить річ і в гравця, і на ринку). Тож
ПЕРЕД тим, як повертати старий код, при зупиненому сервері поверніть усі виставлені речі власникам (одна транзакція):

```sql
BEGIN;
INSERT OR IGNORE INTO owned_skins (user_id, weapon, skin, price, bought_at)
    SELECT seller_id, weapon, skin, bought_price, bought_at FROM market_listings;
DELETE FROM market_listings;
COMMIT;
```

Якщо так усе ж сталося, 1.22.8 на продаж речі, яку гравець і має, і вже продає, відповідає 409 «You are selling that
already.» (а не помилкою); такий гравець знімає старий продаж (CANCEL SALE) і може продавати знову.

## Мапа Christmas у кімнатах (з 1.22.8)

`MAPS` має "christmas", а `MAP_FROM` каже, що вона потрібна грі від 1.22.8. Гра старша (за `X-Game-Version`) не може
створити кімнату на ній (426 «Update Low Strike to play on the Christmas map.»), увійти в таку кімнату (те саме) чи
перевести кімнату на цю мапу. Кімнату на Christmas можна створити лише на слоті, чий ігровий хост (його heartbeat,
`version`) теж 1.22.8 чи новіший (інакше 503 «The game servers do not have the Christmas map yet. Pick another
map.»); перевести кімнату на Christmas можна, лише коли її хост і всі, хто в ній, мають 1.22.8 (409). Для цього
`room_members` зберігає версію гри кожного учасника (`game_version`, міграція 14). Отже, після оновлення гри треба
оновити й збірку ігрових хостів у `game\`. LAN-ігри сервер не бачить: там захищає сама гра (стара гра не має цієї
мапи й виходить із гри на ній).

## Адмін-панель (з 1.20)

`admin.py`. Адміни — акаунти з `ADMIN_NICKS` у `.env` (через кому; за замовчуванням `001,pups183,pups183mobile`). У грі
в них є кнопка **ADMIN** у головному меню: знайти гравця за ніком, дати чи забрати Tokens, дати чи забрати
скіни магазину. Сервер сам перевіряє кожен запит (`GET /admin/player`, `POST /admin/tokens`, `POST /admin/skins`,
`GET /admin/log`; не адмін отримує 403). `POST /admin/lan-pass` дає адміну перепустку на годину для LAN-ігор: його гра передає її LAN-хосту, а той перевіряє через `POST /admin/lan-pass/check`, перш ніж виконувати чити гостя і записує кожну дію в таблицю `admin_log` (міграція 9) та в лог сервера
(`[admin] хто -> кому: що`). Ніхто не може зареєструвати нік зі списку, якого ще немає: щоб створити такий акаунт,
приберіть нік зі списку, зареєструйтеся, поверніть нік і перезапустіть сервер.

## Відновлення пароля через email

`recovery.py`, міграція 10. Гравець додає email в **ACCOUNT** (з паролем) і підтверджує його кодом із листа. Якщо пароль
забуто: **FORGOT PASSWORD?** на екрані входу → нік → код приходить на підтверджений email → код і новий пароль у грі
(усі інші пристрої виходять з акаунта). Коди — 8 цифр, 30 хвилин, 5 спроб; на сервері лише їхній хеш. Відповідь на
`POST /auth/forgot` однакова для будь-якого ніка, тож вона не видає, які акаунти існують.

Щоб це працювало, серверу потрібна поштова скринька, з якої він надсилає листи (наприклад `noreply@lokvetia.com` в
Infomaniak). Допишіть у `.env` і перезапустіть сервер (`stop.ps1`, `start.ps1`):

```
SMTP_HOST=mail.infomaniak.com
SMTP_PORT=587
SMTP_USER=noreply@lokvetia.com
SMTP_PASSWORD=пароль скриньки
MAIL_FROM=Low Strike <noreply@lokvetia.com>
```

Без цих рядків усе інше працює, а email і FORGOT PASSWORD відповідають, що пошту ще не налаштовано. Лог сервера пише
`[mail] sent ...` або чому лист не пішов.

Без email (або поки пошту не налаштовано): адмін (`ADMIN_NICKS`) в адмін-панелі знаходить гравця і тисне **RECOVERY CODE**
(`POST /admin/recovery-code`). Сервер показує адміну одноразовий код на 24 години; адмін передає його гравцеві, а той на
екрані входу тисне **FORGOT PASSWORD? → I HAVE A CODE** і сам задає новий пароль. Адмін пароля не бачить; у журналі
адмінів лише «made a recovery code», без коду.

## Сервер на Linux (з 1.20)

Той самий сервер працює й на Linux (64-bit x86). Пакет: `powershell -ExecutionPolicy Bypass -File
Tools\make_server_package.ps1 -Linux` → `Builds\LowStrike-Server-Linux.tar.gz` (у `game/` — безголова збірка гри для
серверів, **Low Strike > Build Linux Server**). На сервері:

    tar -xzf LowStrike-Server-Linux.tar.gz && sudo mv LowStrike-Server /opt/lowstrike
    sh /opt/lowstrike/online-server/scripts/linux/setup.sh      (.venv, пакети, .env із секретами)
    sh /opt/lowstrike/online-server/scripts/linux/start.sh      (у фоні; stop.sh, status.sh)

Потрібен Python 3.10+ з модулем venv (`sudo apt install python3 python3-venv`). Щоб сервер стартував разом із
машиною: `scripts/linux/lowstrike.service` (systemd; у ньому вказати користувача й шляхи). Кроки 2–6 (playit.gg,
Cloudflare Tunnel, `.env`, сайт) такі самі; cloudflared і playit на Linux працюють як свої служби.

## Нова версія гри

`stop.ps1` → замініть папку `game\` новою збіркою Windows → `GAME_BUILD_VERSION` у `.env` → `start.ps1`. Гравцям зі
старою версією гра покаже «Update Low Strike to version …».

## Якщо щось не так

| Що видно | Що перевірити |
| --- | --- |
| У грі «Server unavailable» | cloudflared працює? `status.ps1` → рядок Internet; адреса в `online.json` |
| «The game servers are offline right now» | `UNITY_SERVER_EXECUTABLE` у `.env`, журнал `logs\unity-room-1.log` |
| Кімната є, але «The game server does not answer» | playit запущений? адреса й порт у `ROOM_SLOTS_JSON` — саме ті, що дав playit |
| «All rooms are busy» | усі слоти зайняті: додайте слот (див. вище) |
