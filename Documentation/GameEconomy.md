# Game Economy (placeholder values)

All values live in ScriptableObjects (`GameContent`, `BuildingDefinition`, and later crop and recipe definitions).
Nothing is hard-coded in C#. The numbers below are **examples to start balancing from**. They are not taken from any existing game.

## New game

| Value | Amount | Where |
|---|---|---|
| Starting coins | 1,500 | GameContent.startingCoins |
| Starting gems | 20 | GameContent.startingGems |
| Starter buildings | Town Hall at (18, 18) | GameContent.starterBuildings |

## Buildings (Milestone 1)

| Id | Name | Footprint | Unlock level | Cost (coins) | Removable |
|---|---|---|---|---|---|
| town_hall | Town Hall | 3×3 | 1 | 0 | No |
| cottage | Cottage | 2×2 | 1 | 150 | Yes |
| barn | Barn | 2×2 | 1 | default building (v0.42.0): every town starts with one, not sold | No |
| bakery | Bakery | 2×2 | 1 | 450 | Yes |
| silo | Silo | 1×1 | 3 | 250 | Yes |
| feed_mill | Feed Mill | 2×2 | 4 | 600 | Yes |
| chicken_coop | Chicken Coop | 2×2 | 5 | 800 | Yes |
| dairy_shed | Dairy Shed | 2×2 | 6 | 1,000 | Yes |
| sugar_mill | Sugar Mill | 2×2 | 7 | 1,000 | Yes |
| creamery | Creamery | 2×2 | 8 | 1,400 | Yes |
| train_station | Train Station | 2×3 | 5 | — (landmark: every town has it, fixed place, not movable/removable) | No |

Removing a building does not refund coins (yet).

### Construction (`BuildingDefinition.buildSeconds`, `buildXp`)

| Building | Build time | XP on completion |
|---|---|---|
| Cottage | 30 s | 5 |
| Barn | 1 min | 8 |
| Silo | 1.5 min | 6 |
| Bakery | 2 min | 10 |
| Feed Mill | 2.5 min | 12 |
| Chicken Coop | 3 min | 14 |
| Dairy Shed | 4 min | 18 |
| Sugar Mill | 5 min | 20 |
| Creamery | 6 min | 24 |
| Town Hall, Field | instant | 0 |

Finish early: a rewarded ad, or 1 gem per started minute left.

| field | Field | 1×1 | 1 | 20 | Yes (max 12, crop lost) |

Storage: base barn capacity 50 (`GameContent.baseStorageCapacity`). Barn +50, Silo +30 (`storageCapacityBonus`). Since v0.42.0 the Barn is a default building (like the Town Hall, never sold or removed, one only), so a new town starts at 100.
Paid expansion: +25 per level, level N costs N × 200 coins, up to 10 levels (`storageExpansion*` in GameContent).

Sell prices (`ItemDefinition.sellPrice`): Wheat 2 coins, Corn 4, Soybean 6, Bread 12, Corn Bread 22, Chicken Feed 16, Cow Feed 34, Egg 26, Milk 52, Sugarcane 8, Sugar 40, Cookies 62, Butter 72, Cheese 140, Cake 205.

## Bakery (implemented, `Data/Recipes`, 3 queue slots)

| Recipe | Ingredients | Time | XP | Product sells for |
|---|---|---|---|---|
| bake_bread → Bread | 2 Wheat | 3 min | 3 | 12 coins |
| bake_corn_bread → Corn Bread | 2 Corn + 1 Wheat | 6 min | 5 | 22 coins |

Value check: 2 Wheat sells for 4 coins, but as Bread it's worth 12 (+3 XP). Processing should always beat selling raw crops.

## Feed Mill (Milestone 4 step 1, 3 queue slots)

| Recipe | Ingredients (raw value) | Time | XP | Product sells for | Unlock |
|---|---|---|---|---|---|
| make_chicken_feed → Chicken Feed | 2 Wheat + 1 Corn (8) | 4 min | 3 | 16 coins | 4 |
| make_cow_feed → Cow Feed | 2 Corn + 2 Soybean (20) | 7 min | 5 | 34 coins | 5 |

## Animal buildings (Milestone 4 step 2, 3 queue slots each)

Animal buildings are factories: queue a feeding, the animals produce while you're away, tap to collect.

| Building | Recipe | Feed (value) | Time | XP | Product sells for | Unlock |
|---|---|---|---|---|---|---|
| Chicken Coop | collect_eggs → Egg | 1 Chicken Feed (16) | 6 min | 4 | 26 coins | 5 |
| Dairy Shed | collect_milk → Milk | 1 Cow Feed (34) | 10 min | 6 | 52 coins | 6 |

Full chain value: 2 Wheat + 1 Corn (8 coins raw) → Chicken Feed (16) → Egg (26).

## Sugar Mill (Milestone 4 step 3, 3 queue slots)

| Recipe | Ingredients (raw value) | Time | XP | Product sells for | Unlock |
|---|---|---|---|---|---|
| make_sugar → Sugar | 3 Sugarcane (24) | 8 min | 5 | 40 coins | 7 |

## Sweets and dairy (Milestone 4 step 4)

| Factory | Recipe | Ingredients (raw value) | Time | XP | Sells for | Unlock |
|---|---|---|---|---|---|---|
| Bakery | bake_cookies → Cookies | 2 Wheat + 1 Sugar (44) | 10 min | 7 | 62 | 8 |
| Bakery | bake_cake → Cake | 2 Wheat + 2 Egg + 1 Milk + 1 Sugar (148) | 20 min | 14 | 205 | 10 |
| Creamery | churn_butter → Butter | 1 Milk (52) | 8 min | 6 | 72 | 8 |
| Creamery | make_cheese → Cheese | 2 Milk (104) | 15 min | 10 | 140 | 9 |

Cake is the first product that needs three production chains (eggs, milk, sugar), so it pays the most.
Setup adds new seed recipes to existing factories (the Bakery got cookies and cake) without touching recipes
already there or their slot count.

**Automatic checks** (`ContentEconomyTests`, run with the EditMode tests): every recipe's product is worth more than
its ingredients, every recipe belongs to exactly one factory, and no recipe unlocks before its factory or any of
its ingredients.

## Roads, paving and landscape (v0.36.0, Build → Decorations, first three cards)

* Three free tool cards: **Roads & Paths** (Stone road, Dirt path, Brick lane, Boardwalk), **Paving** (Patio tiles,
  Checker tiles, Stone slabs) and **Landscape** (Grass, Meadow, Sand, Soil, Water).
* **Roads:** tap where the road starts and drag the flag to where it ends. The road follows the grid with at most one
  corner (**Flip corner** puts the corner on the other side). Green = can be built; red = it crosses a building or land
  you don't own. **Build** lays it, **X** removes the pending road. Roads join up: kerbs only where a road ends or turns.
* **Paving and Landscape:** drag a finger (or tap) over your land, as before.
* **Eraser** (every tool) turns tiles back into grass; **Undo** takes back the last road, drag or tap. With nothing
  pending, **Done** keeps everything and **X** undoes the whole session.
* All roads block building (like water); paving and ground don't. Townsfolk and cars use every road style.

## Landscape painting (v0.34.0, Build → Decorations → Landscape)

* The **Landscape** card is free and always first in Decorations. It opens paint mode: pick Grass, Sand, Soil,
  Pavement, Water or Road, then drag a finger (or tap) over your own land. **Done** keeps it, **X** undoes the session.
* Only on owned land, never on the railway. **Water and Road** can't be built on, so they never go under a building;
  painting another ground over them makes the cell buildable again. Painted roads are used by townsfolk.
* Free and unlimited: it's for the look of the town, not the economy. Painted grass follows the seasons.

## Seasons (Milestone 8 step 4)

The town follows the phone's local month: **spring** (Mar–May), **summer** (Jun–Aug), **autumn** (Sep–Nov),
**winter** (Dec–Feb). Grass, decoration trees and falling effects change; water, sand and roads don't.

| Season | Grass | Trees | Falling | Seasonal decoration (sold only this season, 1×1) |
|---|---|---|---|---|
| Spring | fresh green | green | petals | Tulip Planter, 60 coins, +8 happy |
| Summer | sunny | green | – | Sunflower Patch, 60 coins, +8 happy |
| Autumn | golden | golden | leaves | Pumpkin Pile, 60 coins, +8 happy |
| Winter | snowy | snowy | snowflakes | Snowman, 80 coins, +10 happy |

* Seasonal decorations unlock at level 2. Once built they stay all year (only the shop hides them out of season).
* A toast announces a new season the first time the player opens the game in it.
* No economy effect beyond the decorations (same prices and happiness as normal ones).

## Collections (Milestone 8 step 3, `Data/Collections`, chest button under the menu)

Rare items, kept apart from the barn. Each action has a chance to find one item of the matching collection
(every item equally likely); finding all five lets you **Complete** the set, which uses one of each and pays its
reward. Sets can be completed again and again.

| Collection | Found while | Chance per action | Items | Reward |
|---|---|---|---|---|
| Meadow Treasures | harvesting (fields and fruit trees) | 6 % per harvest | Lucky Clover, Golden Acorn, Blue Feather, Smooth Pebble, Dewdrop Bead | 150 coins + 3 gems |
| Workshop Curios | collecting factory products | 6 % per collect | Brass Cog, Copper Button, Glass Marble, Silver Thimble, Lucky Horseshoe | 200 coins + 3 gems |
| Market Mementos | delivering orders | 20 % per order | Old Coin, Postage Stamp, Ribbon Bow, Pocket Watch, Glass Star | 250 coins + 4 gems |

* Five different items take on average ~11.4 finds (duplicates happen): ~190 harvests, ~190 factory collects or
  ~57 orders per completion, i.e. roughly one completed set every few hours of play. A small, steady gem source.

## Town happiness and home coins (Milestone 8 step 2, `GameContent` → Happiness and home coins)

* Every **home** (Houses tab, e.g. Cottage) slowly collects coins: **4 coins an hour**, up to **3 hours' worth**.
  A coin bubble shows over a home with 5+ coins; tap the home to collect.
* **Happiness** (0–100 %) = the sum of the decorations within **3 tiles** of the home. 100 % **doubles** its coins
  (8 an hour). Shown in the home's panel and on the decoration cards in the shop.

| Decoration | Happiness |
|---|---|
| Fence | +2 |
| Tree | +5 |
| Bench | +6 |
| Flower Bed | +8 |
| Scarecrow, Festival Lantern (event prizes) | +12 |
| Fountain (2×2) | +20 |

* Model: level ÷ 3 homes at 50 % happiness, emptied twice a day, adds ~36 coins a day per home. Bonus coins (daily +
  events + homes) stay at **12–25 %** of normal income from level 2 on (guard rail: at most 25 %).

## Delivery truck (Milestone 8 step 1, `GameContent` → Delivery truck)

* **Truck Depot**: Build → Town, level 11, 2,500 coins, 10 min to build, one per town. When it's finished the truck parks
  there (a truck badge bobs above the depot).
* The truck asks for **3 loads**; each load is **2 different items** in bigger amounts than train crates
  (cheap goods 5–8, mid 3–5, valuable 2–3). A load is put on the truck all at once.
* Send it with **at least one load**; it goes on a **1-hour trip** and pays when it comes back:
  load value × **1.6** in coins, value ÷ 4 in XP, **1 building material per load**, plus **+30 %** for a full truck.
  Materials that don't fit in the barn are paid as coins (2× their sell price).
* Call it back early with a rewarded ad, or with gems (1 gem per minute left).
* Different rhythm from the train (30-min trips, paid per crate right away): the truck is a slow, big payout that also
  keeps building materials coming for land ring 2.
* Model: a full truck every trip + 15 min loading adds ~6 coins/min at level 11. The depot is affordable on arrival
  (3,706 coins left); levels 11–12 take ~67–79 min.

## Weekend events (Milestone 7 step 4, `Data/Events`, GameContent → Weekend events)

Every **Saturday and Sunday** (phone's local time, Saturday 00:00 to Monday 00:00) one event runs. The events take
turns week by week. An orange event button appears on the left of the town; it has a red "!" when a prize is ready.

| Event | Points from | Prize 1 | Prize 2 | Prize 3 |
|---|---|---|---|---|
| Harvest Festival | every crop harvested (fields and fruit trees) | 30 → 150 coins | 80 → 3 gems | 150 → 100 coins + **Scarecrow** |
| Market Weekend | every order delivered | 4 → 150 coins | 10 → 3 gems | 18 → 100 coins + **Festival Lantern** |

* Prizes are claimed in order. A new weekend starts again from 0 points.
* The decoration prize unlocks it in Build → Decorations **for good** (80 coins each, like any decoration). Before
  that it's hidden in the shop (`BuildingDefinition.eventOnly`).
* A full event pays 250 coins + 3 gems + a decoration: a small extra, not a new income source.
* Offline: changing the phone's date could start an event early (same accepted risk as the daily reward).

## Orchard and juice (Milestone 7 step 3)

Fruit trees are 1×1 buildings (Build shop → Farm, placed instantly, up to 8 of each). The fruit grows by itself,
with no seeds and no planting. Tap a ripe tree to pick it; it starts growing again straight away. Trees can be moved;
removing one loses its fruit.

| Tree | Price | Unlock | Fruit | Grows | Per pick | XP | Fruit sells for |
|---|---|---|---|---|---|---|---|
| Apple Tree | 250 coins | 8 | Apple | 30 min | 2 | 3 | 18 |
| Cherry Tree | 400 coins | 10 | Cherry | 1 h | 2 | 5 | 26 |

| Factory | Recipe | Ingredients (raw value) | Time | XP | Sells for | Unlock |
|---|---|---|---|---|---|---|
| Juice Press (1,200 coins, level 9, 5 min to build) | press_apple_juice → Apple Juice | 3 Apple (54) | 7 min | 6 | 80 | 9 |
| Juice Press | press_cherry_juice → Cherry Juice | 3 Cherry + 1 Sugar (118) | 10 min | 9 | 150 | 10 |

* A tree earns less per minute than a field (apples 1.2 coins/min) but needs no attention: it's for players who check
  in now and then. Its fruit is worth most as juice.
* Fruit and juice appear in orders and train crates once unlocked. Tasks: "Plant an Apple Tree" (level 8), "Build a
  Juice Press" (level 9, 1 gem), and repeatable "Pick 4 Apples", "Make 2 Apple Juice", "Pick 4 Cherries".
* Picking fruit counts for Green Fingers; juice counts for Busy Workshops. Trees don't count for Town Planner.
* Cherry Juice was first priced at 170; the balance check (no recipe earns more than 2× the average) flagged it, so 150.

## Levels (`GameContent` → Levels)

| Level-up | XP needed | Total XP | Unlocks |
|---|---|---|---|
| 1 → 2 | 15 | 15 | Corn, Corn Bread |
| 2 → 3 | 30 | 45 | Silo |
| 3 → 4 | 50 | 95 | Feed Mill, Soybean, Chicken Feed |
| 4 → 5 | 80 | 175 | Cow Feed, Chicken Coop, Egg |
| 5 → 6 | 120 | 295 | Dairy Shed, Milk |
| 6 → 7 | 170 | 465 | Sugarcane, Sugar Mill, Sugar |
| 7 → 8 | 230 | 695 | Creamery, Butter, Cookies |
| 8 → 9 | 300 | 995 | Cheese |
| 9 → 10 | 380 | 1,375 | Cake |
| then | 470, then +100 per level | | |

Reward per level-up: 100 × new level coins + 1 gem (`levelUpCoinsPerLevel`: 50 → 75 in v0.13, → 100 in v0.18). The save stores TOTAL XP, so the curve can be rebalanced safely.

## Orders (`OrderGenerator`)

* 3 slots. Items come from unlocked crops and products of unlocked recipes.
* 1 line at level 1, up to 3 lines from level 4. Raw crops: 1 to (2 + level/2) each. Products: 1 to 2 each.
* Reward = sell value × 1.6 + 5 coins, and XP = sell value / 4 (at least 1). Orders always pay more than the barn.
* Skip: the slot waits 60 s, then a new order appears.

## Crops (implemented, `Data/Crops`)

| Id | Growth | Yield | Seed cost | XP | Unlock |
|---|---|---|---|---|---|
| wheat | 2 min | 2 | free | 1 | 1 |
| corn | 5 min | 3 | 3 coins | 2 | 2 |
| soybean | 8 min | 3 | 4 coins | 2 | 4 |
| sugarcane | 12 min | 3 | 5 coins | 3 | 7 |

## Planned (examples)

| Crop | Growth | Yield | Seed cost |
|---|---|---|---|
| Carrot | 10 min | 4 | 4 |

| Bakery product | Ingredients | Time |
|---|---|---|
| Bread | 2 Wheat | 5 min |
| Cookie | 2 Wheat + 1 Sugar | 10 min |
| Cake | 2 Wheat + 2 Sugar + 1 Egg | 20 min |

## Train (Milestone 5 step 2, `GameContent` → Train)

* The Train Station is a **landmark**: every town has it beside the railway (grid column 9, the full map length) at a
  fixed spot (10, 18). It shows a padlock until **level 5**; the first train arrives as soon as it opens.
  The railway cells can't be built on.
* A train brings **6 crates**. Each asks for an item the player can already make (same pool as orders):
  cheap items (value ≤ 10) 3–6 per crate, mid (≤ 40) 2–3, valuable 1–2.
* Crate reward: item value × amount × **1.4** coins and value × amount / **4** XP (selling to the barn = 1×).
* The train waits at the station with no time limit. **Send train**: a completely loaded train pays a bonus of
  **50 %** of all crate coins; a partly loaded one leaves without bonus. It returns after **30 minutes** with new crates
  (also while the app is closed). "Call now" with a rewarded ad skips the wait.

## Population (v0.44.0)

* The town's **population** is the number of people living in its finished buildings: the **Town Hall houses 30**, every
  **Cottage 20** (once built; a Cottage still under construction doesn't count). Shown in the top bar (people icon).
* Population is a requirement only (land expansion will check it); it is never spent. Residents per building:
  `BuildingDefinition → Residents` (set by setup; example values).

## Expansion tools (v0.44.2)

* **Axe, Shovel, Saw**: materials (kept in the barn) that land expansion will need (step 3). Gem price each when missing:
  Axe 3, Shovel 3, Saw 4 (`Material asset → Gem Price`; example values). Sell price 12 / 12 / 14.
* Where they come from: train crates and truck loads (like every material), day 3 of the daily calendar (a Shovel), the
  2nd and last prize of every weekend event (Axe, Saw), and every collection chest (Axe, Shovel, Saw in turn). A full barn
  pays twice the tool's sell price in coins instead.
* Own pictures: put `axe.png`, `shovel.png`, `saw.png` (magenta background) in Sources and run the art importer.

## Land expansion (Milestone 5 step 4, `GameContent` → Land expansion)

* The 36×36 map is split into **3×3-cell plots** (12×12 plots; v0.43.4, were 6×6 cells). A new town owns the
  **4×4 plots in the middle** (cells 12–23, the same ground as before).
* **Prices (v0.44.3):** a plot needs coins and expansion tools (spent) and a minimum town population (checked, never
  spent), from our own table by the player's level (interpolated, rounded). A plot's price is fixed when it is first
  offered: levelling up never makes it dearer; plots newly for sale get the price of that day. Land opens at level 3.
  Single plots can have a fixed price (`GameContent → Land expansion requirements → Plot Overrides`).

| Level | Coins | Population | Axe | Shovel | Saw |
|---|---|---|---|---|---|
| 3 | 40 | 30 | – | – | – |
| 5 | 80 | 40 | – | – | – |
| 8 | 200 | 70 | 1 | – | – |
| 12 | 500 | 110 | 1 | 1 | – |
| 16 | 900 | 160 | 1 | 1 | 1 |
| 20 | 1,400 | 220 | 2 | 1 | 1 |
| 25 | 2,200 | 300 | 2 | 2 | 1 |
| 30 | 3,200 | 400 | 2 | 2 | 2 |
| 40 | 5,200 | 600 | 3 | 3 | 2 |
| 50 | 7,600 | 850 | 4 | 4 | 3 |
| 60 | 10,500 | 1,100 | 5 | 5 | 3 |
| 75 | 15,000 | 1,500 | 6 | 6 | 4 |
| 90 | 21,000 | 1,900 | 7 | 7 | 5 |
| 100 | 26,000 | 2,200 | 8 | 8 | 6 |

* **Expansion Conditions window (v0.44.4):** tapping land for sale opens it: one card per requirement (coins, axe, shovel,
  saw, people; none for a zero need), have/need with a tick when met or the amount in red. Missing tools have a **BUY**
  button: exactly the missing ones for gems (price per tool), after a confirmation, and only if the barn has room. People
  can't be bought (the window says to build houses). **EXPAND** checks everything again and buys the plot in one step.
* The ring tiers below are now used only for the clearing XP (their coin and material prices are no longer charged).
  Previous ring prices (A plot is a quarter of the old 6×6 size):

| Ring | Unlock level | Price |
|---|---|---|
| 1 (touching the start area) | 3 | 100 coins + 1 Planks |
| 2 | 3 | 120 coins + 1 Nails |
| 3 | 9 | 300 coins + 1 Planks + 1 Bricks |
| 4 (and beyond, to the map edge) | 9 | 320 coins + 1 Bricks + 1 Nails |

* **Fixed railway side (v0.44.1):** plot columns 0–3 (cells 0–11, the whole map: railway, Train Station, mountain) and
  the strip left of the north road above the start are scenery, never for sale (`GameContent → Land reserved plots`).
* While a building is placed or moved (edit mode) dashed lines outline the plots not bought yet (v0.43.5: owned land has no lines).
* **Clearing (v0.43.8).** A bought plot is not usable at once: workers clear it first (a building site with a countdown bar).
  The price is paid once, at purchase. Time = base time for the player's level × the plot's difficulty, rounded to the nearest
  5 minutes, at most 120 h, frozen at purchase (levelling up later doesn't change it). Several plots can clear at once, each
  with its own timer; the timers run on UTC, also while the game is closed. When done: the site goes, the plot is yours, and
  you get the ring's clearing XP (5 / 6 / 10 / 12). Tap a site to finish it for gems (4 gems per hour left, at least 1).
  Land next to a plot being cleared can already be bought. All numbers: `GameContent → Land clearing`.

| Level | Base time | | Level | Base time |
|---|---|---|---|---|
| 1–5 | 5–20 min | | 46–50 | 14–18 h |
| 6–10 | 20–60 min | | 51–55 | 18–24 h |
| 11–15 | 1–2 h | | 56–60 | 24–30 h |
| 16–20 | 2–3 h | | 61–70 | 30–36 h |
| 21–25 | 3–4 h | | 71–80 | 36–48 h |
| 26–30 | 4–6 h | | 81–90 | 48–72 h |
| 31–35 | 6–8 h | | 91–100 | 72–96 h |
| 36–40 | 8–10 h | | 101+ | 96–120 h |
| 41–45 | 10–14 h | | | |

  Difficulty: Easy ×1.0, Medium ×1.15, Hard ×1.3, the same for a plot every time (its own fixed roll plus 0.12 per ring
  beyond the first; Medium from 0.45, Hard from 0.8). Harder sites show more rocks and trees.
* Saves made with 6×6 plots (save v1) are converted when loaded: every old plot becomes the four new plots on the same ground.
* Buildings can only be placed or moved onto owned land. Saves from before land existed keep the start area plus every
  plot that has a building on it.
* Guide task "Buy a plot of land" (level 3): 50 coins, 6 XP, 1 Planks.

## Daily reward (Milestone 7 step 1, `GameContent` → Daily reward)

One claim per day (phone's local calendar day). Claiming on consecutive days walks through the calendar; after day 5
it starts again at day 1; **missing a day restarts at day 1**. The calendar opens by itself when a reward is waiting.

| Day | Reward |
|---|---|
| 1 | 50 coins |
| 2 | 80 coins |
| 3 | 60 coins + 1 Planks |
| 4 | 120 coins |
| 5 (main reward, a chest) | 250 coins + 2 gems + 1 Bricks |

* v0.42.0: five days, as the new "Daily bonus!" window says ("Play 5 days in a row to get the main reward"). A full cycle pays **560 coins, 2 gems and
  2 materials** (about 112 coins a day, small next to orders and the train).
* If the barn is full, a material is paid as coins instead (2× its sell price).

## Achievements (Milestone 7 step 2, `Data/Achievements`, Goals button)

Long-term goals in 3 tiers. Each tier pays gems when claimed: **2 / 4 / 8 gems** (14 per achievement, 98 for all).

| Achievement | Counts | Tier goals |
|---|---|---|
| Green Fingers | crops harvested | 50 / 300 / 1,500 |
| Busy Workshops | products collected (factories and animals) | 30 / 200 / 1,000 |
| Trusted Trader | orders delivered | 10 / 60 / 250 |
| Freight Master | train crates loaded | 10 / 50 / 200 |
| Town Planner | town buildings owned (not fields, decorations or the Town Hall/station) | 5 / 12 / 25 |
| Land Owner | plots of land bought | 8 / 32 / 80 (v0.43.4: 4× for the smaller plots) |
| Rising Star | level reached | 5 / 10 / 15 |

* Counters are per kind, so a new achievement of an existing kind sees the progress already made.
* Existing saves: level, buildings and bought land count from the start; harvests, products, orders and crates count
  from this version on.

## Building materials (Milestone 5 step 3, `Data/Materials`)

| Material | Sells for | Where from |
|---|---|---|
| Planks | 10 | train crates, tasks (Deliver 2 orders, Load 3 crates) |
| Bricks | 14 | train crates, tasks (Harvest 12 Corn, Load 4 crates) |
| Nails | 8 | train crates, task (Make 4 Bread) |

* Each train crate has a **35 %** chance (`trainMaterialChance`) to also pay 1 random material.
* Materials are never requested by orders or the train and no factory makes them. They use barn space.
* Selling them is possible but cheap: they're meant for land expansion (step 4).
* Material tasks start at level 3 (orders, bread) and 4 (corn), so materials exist before the train (level 6).

## Decorations (Milestone 6 step 5, Build shop → Decorations)

Purely for looks: instant (no construction), no limit, movable and removable, no XP. Example prices:

| Decoration | Footprint | Level | Coins |
|---|---|---|---|
| Tree | 1×1 | 1 | 30 |
| Flower Bed | 1×1 | 2 | 40 |
| Bench | 1×1 | 3 | 60 |
| Fence | 1×1 | 4 | 15 |
| Fountain | 2×2 | 6 | 400 |

Guide task "Build a Flower Bed" (level 2): 30 coins, 4 XP. The balance model ignores decorations (optional spending).

## Town tasks (Milestone 5 step 1, `Data/Tasks`, 3 on screen)

One-off **guide** tasks appear first, in GameContent order, as soon as their level is reached; after that a random
unlocked **repeatable** task fills the slot. A one-off "Build X" task is skipped if X is already built.

| Task | Goal | Level | Reward |
|---|---|---|---|
| guide_harvest_wheat | Harvest 4 Wheat | 1 | 20 coins, 3 XP |
| guide_build_bakery | Build a Bakery | 1 | 40 coins, 5 XP |
| guide_bake_bread | Make 2 Bread | 1 | 30 coins, 4 XP |
| guide_deliver_orders | Deliver 2 orders | 1 | 40 coins, 5 XP |
| guide_build_barn | Build a Barn | 1 | 40 coins, 5 XP (skipped now: every town already owns a Barn) |
| guide_harvest_corn | Harvest 6 Corn | 2 | 30 coins, 4 XP |
| guide_build_silo | Build a Silo | 3 | 40 coins, 5 XP |
| guide_build_feed_mill / chicken_coop | Build it | 4 / 5 | 60 coins, 8 XP, 1 gem |
| guide_collect_eggs | Make 3 Egg | 5 | 60 coins, 6 XP |
| guide_build_dairy_shed / sugar_mill | Build it | 6 / 7 | 80 coins, 10 XP, 1 gem |
| guide_build_creamery | Build a Creamery | 8 | 100 coins, 12 XP, 1 gem |
| guide_bake_cake | Make 1 Cake | 10 | 150 coins, 15 XP, 2 gems |
| Repeatable (12) | Harvest 10 Wheat, Make 3 Bread, Deliver 3 orders, Harvest 9 Corn, Make 3 Chicken Feed, Harvest 6 Soybean, Make 4 Egg, Make 3 Milk, Make 2 Sugar, Make 2 Cookies, Make 2 Butter, Make 1 Cheese | 1–9 | 25–120 coins, 4–10 XP |

Task rewards are extra income on top of the balance model (it ignores them, like orders), so they only make levels
a little faster and richer. `ContentEconomyTests.Tasks_AreValid_AndAchievableAtTheirLevel` checks every task can be
done at its level.

## Factory queue upgrades (Milestone 4 step 5)

Every factory (including animal buildings) starts with 3 queue slots. In its panel, the blue **+1 slot** card buys an
extra slot for that building: the n-th extra slot costs n × 250 coins (250, 500, 750), up to 3 extra (6 in total).
Values: `GameContent.queueSlotUpgradeBaseCost`, `maxExtraQueueSlots`. Saved per building (`BuildingSaveData.extraQueueSlots`);
removing the building loses its upgrades. Coins only: gems stay reserved for speed-ups.

## Balance model (v0.13 balance pass)

`Assets/_Game/Editor/EconomyReport.cs` estimates, level by level, how long a level takes and whether the player can afford
the new key buildings (factories and storage) when they unlock. **TownBuilder → Debug → Write Economy Report** writes
the tables to `Documentation/EconomyReport.md`.

Assumptions: 3 fields at level 1 plus one per level (max 12), always growing the best-paying crop; one of each
unlocked factory, always making its best recipe; players at 50% of perfect efficiency; orders ignored (they pay ~60% more,
so real play is richer than the model).

What the reports showed, and what changed:

| Problem (before) | Change |
|---|---|
| At levels 6, 7 and 8 the new building cost more than the player had (down to −1,442 coins at level 8) | Level-up coins 50 → 75 per level; Dairy Shed 1,200 → 1,000, Sugar Mill 1,500 → 1,200, Creamery 2,000 → 1,600 |
| v0.15: the Train Station (600) at level 6 made levels 7–8 short again (−61 / −267); train income (now in the model) makes levels faster, so they earn less per level | Sugar Mill 1,200 → 1,000, Creamery 1,600 → 1,400 |
| v0.18: with land in the model (first plot of each ring bought when it unlocks), levels 6–8 went negative (down to −1,432): ring 1's 400 coins at level 3 carry through, and ring 2's 1,200 at level 7 competed with the Sugar Mill | Level-up coins 75 → 100 per level; land ring 2 unlocks at level 9 instead of 7 |

Now every level's new key buildings and first land plots are affordable on arrival (tightest: 130 coins left at level 6
after the Dairy Shed and Train Station), and levels take from ~12 minutes (level 1) to ~1.2 hours (level 10) of active
play. The model includes train income from level 6 (one visit per 30 min travel + 15 min loading) and building materials
from the train (35 % of crates) and repeatable tasks (3 slots, one task per ~12 minutes, picked evenly). The materials for
the first plot of ring 1 are earned during level 3, those for ring 2 during level 9.

`BalanceTests` (EditMode) keep it that way: every new key building and first land plot affordable on arrival, the first
plot's materials earned within one level of the ring unlocking, every land material obtainable at the first ring's
level, every level between 5 minutes and 2 hours, every crop and recipe earns coins and XP, and no recipe earns more
than twice the average per minute.

### v0.29 balance pass (Milestone 7 step 5): bonus income and gems

The model now also follows **bonus income**: a player who plays ~45 active minutes a day, claims the daily reward
every day and reaches the first two prizes of each weekend event (spread evenly over the week), and **Goals** that pay
their tier gems when the model's counters (crops, products, crates, buildings, land, level) reach them. Bonus coins are
reported separately and not added to the coin balance (the affordability checks stay on the poor side).

What it shows (EconomyReport.md, "Bonus income and gems"):

| Question | Answer | Verdict |
|---|---|---|
| Do daily rewards + events replace normal play? | After the first minutes they add **8–21 %** on top of normal coins | OK: a bonus, not a shortcut. No change. |
| Are Goals reached early enough to feel alive? | First tier (Green Fingers) during level 2, then one every level or two | OK. No change. |
| Can a weekend event be finished? | Harvest Festival's last prize takes ~60 min of play at level 3 (2 weekend days ≈ 90 min) | OK. Market Weekend counts orders, which the model ignores. |
| Are gems scarce enough to matter? | **~71 free gems by level 10**, while skipping every construction costs only ~31 | Too many for one use: solved in v0.29.1 (below). |

**Gems decision (owner, v0.29.1): a second use.** Gems now also finish a **growing crop or fruit** and the **product a
factory is making**, at the same price as construction: **1 gem per started minute left** (`TimeSkip.GemCost`). The
blue "Finish now · N gems" button sits next to the ad button in the field and factory panels. Gem income stays as it
is; 71 gems by level 10 ≈ 71 minutes of waiting skipped, so gems stay worth saving.

New guard rails in `BalanceTests`: bonus coins at most 25 % of normal income from level 2 on; free gems never fewer than
needed to skip every build; a Goal tier within the first three levels; every harvest/product event finishable within one
weekend of play at level 3.

## Rules

* All currency changes go through `Wallet` (domain), never through UI code.
* Every timer stores a UTC start timestamp from `IClock`.
* Once online features exist, the server must validate premium currency and rewards.
