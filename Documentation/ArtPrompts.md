# Art prompts (copy and paste, one at a time)

Ready-made prompts for the v0.1 art set. They work in free tools: **ChatGPT**, **Gemini**, **Microsoft Designer /
Bing Image Creator**, **Adobe Firefly** (free credits).

How to use:
1. Open **one new chat** for the whole set (so the style stays consistent).
2. Copy **one** block below, paste it, generate. Do **not** paste the whole ArtStyleGuide.md; it's a document for us,
   not a prompt.
3. Start with **1. Cottage**. Regenerate until you like the look. Every later prompt says "same art style as the
   cottage", which only works in the same chat.
4. Download the largest version of each image. Don't resize or edit anything: background removal, trimming,
   exact pixel size and alignment to the grid are done afterwards by a script.
5. Save each file with the name shown (for example `cottage.png`) into one folder, e.g. `D:\TownBuilderArt\`.

The magenta background is on purpose: it can be removed perfectly, while white or a fake checkerboard can't.
If the tool shades the object pink or purple, add: "The object itself must contain no pink or magenta."

---

## 1. Cottage (do this first: it sets the style) → `cottage.png`

```
Create an original 2D isometric mobile farming game asset: a small cozy cottage with a red roof, cream walls, a wooden door and two small windows, on a 2x2 tile footprint.
Style: colorful premium cartoon game art, bright warm natural colors, clean shapes with a thin darker outline, soft shading, not pixel art, not photorealistic.
View: exact 2:1 isometric angle, orthographic, no perspective. Light from the upper left: left walls lit, right walls about 25% darker, roof brightest.
Composition: one single building, centered, fully visible, nothing cropped. The base is an isometric diamond. No grass, ground or path around it, no shadow outside the base. No text, letters or watermark.
Background: plain solid flat magenta (#FF00FF), no gradient.
```

## 2. Town Hall → `town_hall.png`

```
Same art style, angle, lighting and outline as the cottage. Create a friendly village town hall with a small clock tower, a blue roof and cream stone walls, on a larger 3x3 tile footprint (about 1.5 times the cottage width).
One single building, centered, fully visible, nothing cropped. No ground around it, no shadow outside the base, no text.
Background: plain solid flat magenta (#FF00FF).
```

## 3. Barn → `barn.png`

```
Same art style, angle, lighting and outline as the cottage. Create a red wooden farm barn with white trim and a big double door, on a 2x2 tile footprint (same width as the cottage).
One single building, centered, fully visible, nothing cropped. No ground around it, no shadow outside the base, no text.
Background: plain solid flat magenta (#FF00FF).
```

## 4. Bakery → `bakery.png`

```
Same art style, angle, lighting and outline as the cottage. Create a warm village bakery with an orange striped awning, a chimney and a display window, on a 2x2 tile footprint (same width as the cottage). No signs or lettering.
One single building, centered, fully visible, nothing cropped. No ground around it, no shadow outside the base, no text.
Background: plain solid flat magenta (#FF00FF).
```

## 5. Silo → `silo.png`

```
Same art style, angle, lighting and outline as the cottage. Create a tall metal grain silo with a domed top, light grey and blue, on a small 1x1 tile footprint (half the cottage width, but taller).
One single object, centered, fully visible, nothing cropped. No ground around it, no shadow outside the base, no text.
Background: plain solid flat magenta (#FF00FF).
```

## 6. Field (empty) → `field.png`

```
Same art style, angle and lighting as the cottage. Create an empty tilled farm field plot seen from the same 2:1 isometric angle: a flat diamond of dark brown soil with neat rows and a low wooden border, 1x1 tile footprint. Flat, no plants.
Single object, centered, fully visible. No grass around it, no text.
Background: plain solid flat magenta (#FF00FF).
```

## 7–10. Wheat, 4 growth stages → `wheat_1.png` … `wheat_4.png`

> Not used since v0.45.41: wheat is drawn by hand in five stages (`Sources/wheat_stage1..5.svg`), and the art importer skips these files.

Generate four times, changing only the stage text.

```
Same art style, angle and lighting as the cottage. Create wheat plants growing in a 1x1 isometric diamond area, seen from the same 2:1 isometric angle, growth stage [STAGE]. Plants only: NO soil, NO field, NO border; the space between plants is background.
Single object, centered, fully visible, no text.
Background: plain solid flat magenta (#FF00FF).
```

Stages:
* `wheat_1`: "1 of 4: tiny green sprouts"
* `wheat_2`: "2 of 4: short green stalks"
* `wheat_3`: "3 of 4: tall yellow-green stalks"
* `wheat_4`: "4 of 4: ripe golden wheat with full ears"

## 11–14. Corn, 4 growth stages → `corn_1.png` … `corn_4.png`

> Not used since v0.45.42: corn is drawn by hand (`Sources/corn_stage1..5.svg`), and the art importer skips these files.

Same prompt as wheat, replacing "wheat" with "corn". Stages:
* `corn_1`: "1 of 4: tiny green sprouts"
* `corn_2`: "2 of 4: young green corn plants"
* `corn_3`: "3 of 4: tall green corn plants with tassels"
* `corn_4`: "4 of 4: tall corn plants with ripe yellow cobs"

## 15–16. Item icons → `bread.png`, `corn_bread.png`

```
Same cartoon art style and lighting as the cottage. Create a game item icon: [ITEM], front three-quarter view (not isometric), centered, filling most of the image, thin darker outline. No text.
Background: plain solid flat magenta (#FF00FF).
```

Items:
* `bread`: "a single loaf of fresh golden bread"
* `corn_bread`: "a square piece of golden corn bread"

## 17–20. Ground textures → `grass.png`, `sand.png`, `water.png`, `road.png`

AI tools are bad at exact isometric tiles, so ask for a flat **square top-down texture**. The script turns it into the
isometric diamond tile.

```
Create a seamless tileable square texture seen straight from above (top-down, flat, no perspective): [GROUND]. Cartoon game style matching the cottage, bright natural colors, soft detail, no objects, no text, edges must tile seamlessly.
```

Grounds:
* `grass`: "short lush green grass"
* `sand`: "warm light beach sand"
* `water`: "calm clear blue lake water with soft highlights"
* `road`: "light grey cobblestone road"

---

## Milestone 4 step 1: Feed Mill, Soybean, feeds

Use the **same chat** as the first set (or upload `cottage.png` and say "match this art style").

### Feed Mill → `feed_mill.png`

```
Same art style, angle, lighting and outline as the cottage. Create a rustic farm feed mill: a wooden mill building with a green roof, a small grain hopper and a chute, a few grain sacks by the door, on a 2x2 tile footprint (same width as the cottage). No signs or lettering.
One single building, centered, fully visible, nothing cropped. No ground around it, no shadow outside the base, no text.
Background: plain solid flat magenta (#FF00FF).
```

### Soybean, 4 growth stages → `soybean_1.png` … `soybean_4.png`

> Not used since v0.45.48: soybean is drawn by hand (`Sources/soybean_stage1..3.svg`, `Sources/crop_plants`), and the art importer skips these files.

Same prompt as wheat (section 7–10), replacing "wheat" with "soybean". Stages:
* `soybean_1`: "1 of 4: tiny green sprouts with two round leaves"
* `soybean_2`: "2 of 4: small leafy green soybean bushes"
* `soybean_3`: "3 of 4: full bushy green soybean plants"
* `soybean_4`: "4 of 4: ripe soybean plants with yellowing leaves and tan bean pods"

### Feed icons → `chicken_feed.png`, `cow_feed.png`

Same icon prompt as bread (section 15–16). Items:
* `chicken_feed`: "a small burlap sack of chicken feed with a yellow band, a few grains spilling out, no lettering"
* `cow_feed`: "a burlap sack of cattle feed with a green band, a few pellets spilling out, no lettering"

## Milestone 4 step 2: animal buildings, egg, milk

### Chicken Coop → `chicken_coop.png`

```
Same art style, angle, lighting and outline as the cottage. Create a cute wooden chicken coop with a small ramp, a nesting box with straw, a low fenced run and three white chickens around it, on a 2x2 tile footprint (same width as the cottage). No signs or lettering.
One single object, centered, fully visible, nothing cropped. No grass or ground outside the coop's own fenced base, no shadow outside the base, no text.
Background: plain solid flat magenta (#FF00FF).
```

### Dairy Shed → `dairy_shed.png`

```
Same art style, angle, lighting and outline as the cottage. Create a small white dairy shed with a dark grey roof, an open stall with hay, a milk churn by the door and one friendly black-and-white cow standing beside it, on a 2x2 tile footprint (same width as the cottage). No signs or lettering.
One single object, centered, fully visible, nothing cropped. No ground around it, no shadow outside the base, no text.
Background: plain solid flat magenta (#FF00FF).
```

### Icons → `egg.png`, `milk.png`

Same icon prompt as bread (section 15–16). Items:
* `egg`: "two fresh cream-colored eggs in a little straw nest"
* `milk`: "a glass bottle of fresh milk with a blue cap, no label text"

## Milestone 4 step 3: Sugar Mill, Sugarcane, sugar

### Sugar Mill → `sugar_mill.png`

```
Same art style, angle, lighting and outline as the cottage. Create a small brick sugar mill with a plum-red roof, a short chimney, a big wooden press wheel on the side and bundles of sugarcane by the door, on a 2x2 tile footprint (same width as the cottage). No signs or lettering.
One single building, centered, fully visible, nothing cropped. No ground around it, no shadow outside the base, no text.
Background: plain solid flat magenta (#FF00FF).
```

### Sugarcane, 4 growth stages → `sugarcane_1.png` … `sugarcane_4.png`

> Not used since v0.45.46: sugarcane is drawn by hand (`Sources/sugarcane_stage1..3.svg`, `Sources/crop_plants`), and the art importer skips these files.

Same prompt as wheat (section 7–10), replacing "wheat" with "sugarcane". Stages:
* `sugarcane_1`: "1 of 4: short green shoots"
* `sugarcane_2`: "2 of 4: knee-high green canes with long leaves"
* `sugarcane_3`: "3 of 4: tall segmented green canes"
* `sugarcane_4`: "4 of 4: very tall ripe yellow-green segmented canes with leafy tops"

### Icon → `sugar.png`

Same icon prompt as bread (section 15–16). Item: "a small pile of white sugar cubes with a few loose sugar grains"

## Milestone 4 step 4: Creamery, cookies, cake, butter, cheese

### Creamery → `creamery.png`

```
Same art style, angle, lighting and outline as the cottage. Create a small cream-white village creamery with a light blue roof, a big wooden butter churn by the door, milk cans and a round cheese wheel on a bench, on a 2x2 tile footprint (same width as the cottage). No signs or lettering.
One single building, centered, fully visible, nothing cropped. No ground around it, no shadow outside the base, no text.
Background: plain solid flat magenta (#FF00FF).
```

### Icons → `cookies.png`, `cake.png`, `butter.png`, `cheese.png`

Same icon prompt as bread (section 15–16). Items:
* `cookies`: "two round golden chocolate-chip cookies, slightly overlapping"
* `cake`: "a round two-layer strawberry cream cake with pink icing and a cherry on top"
* `butter`: "a block of yellow butter on a small blue dish"
* `cheese`: "a wedge of yellow cheese with round holes"

## Milestone 5 step 2: Train Station

The station is wider than other buildings (1.25× the cottage width). Only the **empty-platform** station is needed:
the train is a separate image (`train.png`, Milestone 6 step 2) that drives in and stands at the platform.

### Train Station, empty → `train_station.png`

```
Same art style, angle, lighting and outline as the cottage. Create a small countryside train station: a cosy station building with a blue roof and a clock, a wooden platform with a bench and a lamp, and a short straight railway track along the front-left side, on a wide 3x2 tile footprint (about 1.25 times the cottage width). The platform is empty, no train. No signs or lettering.
One single object, centered, fully visible, nothing cropped. No ground around it, no shadow outside the base, no text.
Background: plain solid flat magenta (#FF00FF).
```

### ~~Train Station with the train~~ (no longer used)

Since v0.24.2 the station always shows its empty-platform picture and the separate moving train (`train.png`) stands
at the platform, so `train_station_train.png` is not needed any more.

## Milestone 5 step 3: building materials

Same icon prompt as bread (section 15–16). Items:
* `planks`: "a small stack of three light wooden planks"
* `bricks`: "a small stack of red clay bricks"
* `nails`: "three shiny steel nails lying crossed"

## Milestone 5 step 4: land for sale

### "For sale" sign → `for_sale_sign.png`

```
Same art style, lighting and outline as the cottage. Create a small wooden signpost: one post with a rectangular wooden board showing a big golden coin symbol (no letters), seen from the front at a slight isometric angle. Single object, centered, fully visible, no ground, no text.
Background: plain solid flat magenta (#FF00FF).
```

## Railway

### Rail piece, isometric → `rail.png` (v0.42.0, turned into the isometric rail tile)

Draw the track already in the game's isometric view (not top-down) and give it a low gravel bed with many small sleepers, so it
reads as a fine, solid line on the map. The importer cuts one cell (a whole number of sleepers) and tiles it along the grid.

```
Create an original 2D isometric mobile farming game asset: a straight piece of railway track, long enough to show at least 10 small sleepers, entirely visible and not cropped at any edge.
Style: colorful premium cartoon game art, the same style as the cottage, clean shapes with a thin darker outline, soft shading, not pixel art, not photorealistic.
Content: two shiny steel rails on about 10 to 12 small, evenly spaced, dark brown wooden sleepers, on a low strip of light gravel. Nothing else: no grass, no ground, no shadow outside the track, no text.
View: exact 2:1 isometric angle, orthographic. The rails run diagonally from the upper left to the lower right (sloping down to the right at the same angle as an isometric ground diamond edge); the sleepers lie across the rails along the other isometric axis (sloping up to the right).
Background: plain solid flat magenta (#FF00FF), no gradient. The track itself must contain no pink or magenta.
```

### Older version: top-down rail texture → `rail.png` (the importer still accepts it)

```
Create a seamless tileable square texture seen straight from above (top-down, flat, no perspective): a single railway track running exactly vertically through the middle, two steel rails on dark wooden sleepers on a light gravel bed, with short green grass on both sides. Cartoon game style matching the cottage, no text. Top and bottom edges must tile seamlessly.
```

## The locomotive on its own → `train_engine.png` (v0.42.0)

The train is a locomotive plus one drawn wagon per crate (each wagon shows what its crate needs), so the locomotive is a separate
picture. It drives towards the **upper left** and is about two tiles long.

```
Same art style, angle, lighting and outline as the cottage. Create a cartoon steam locomotive on its own, seen from the exact 2:1 isometric angle, pointing towards the upper left, about 2 tiles long: a red boiler with a gold chimney and gold bands, a blue cab roof, big red wheels with a connecting rod, a small coal tender or cab at the back. No wagons, no rails, no ground, no smoke, no shadow outside the object, no text or lettering.
Single object, centered, fully visible, nothing cropped.
Background: plain solid flat magenta (#FF00FF), no gradient. The locomotive itself must contain no pink or magenta.
```

Save it as `train_engine.png` next to the other pictures and run the art importer on that folder (or on a folder holding just this file).

### The same locomotive facing the other way → `train_engine_back.png` (optional)

On the way back to the station (and into the mountain) the train drives down-right. Without this picture the up-left locomotive trails
behind its wagons (it looks like reversing). With it, the locomotive leads in both directions.

```
The exact same locomotive as in train_engine.png (same colours, same size, same style), but turned around to point towards the lower right instead of the upper left: seen from the same exact 2:1 isometric angle, about 2 tiles long, the front (chimney, lamp, cow-catcher) towards the lower right and the cab towards the upper left. No wagons, no rails, no ground, no smoke, no shadow outside the object, no text or lettering.
Single object, centered, fully visible, nothing cropped.
Background: plain solid flat magenta (#FF00FF), no gradient. The locomotive itself must contain no pink or magenta.
```

## Railway end and road bridge (fixed pieces, like the Train Station)

Two fixed, unmovable pieces on the railway: a rocky mountain with a tunnel mouth where the track ends (the train drives into it),
and a stone arch bridge where a road crosses the track (the train goes under the road). Both use the same angle as the station
and the rail: rails run diagonally from the upper left to the lower right.

### Mountain with tunnel → `rail_mountain.png` (footprint 3 x 3)

```
Same art style, angle, lighting and outline as the train station. Create a rocky mountain on a 3x3 tile footprint: grey-tan rock blocks stacked into a mountain with a few green moss patches and tufts of grass, rounded cartoon shapes, a thin darker outline. On the lower-right face of the mountain (the face towards the lower right of the picture) a round-arched stone tunnel mouth with a dark opening and a few track sleepers and two short rails running out of it towards the lower right. The track enters the tunnel along the diagonal that goes from the lower right to the upper left, at the same angle as the platform edge of the train station.
Exact 2:1 isometric angle, orthographic. Light from the upper left. The base is an isometric diamond. No ground, no grass patch around it, no shadow outside the base, no text.
Single object, centered, fully visible, nothing cropped.
Background: plain solid flat magenta (#FF00FF), no gradient. The mountain itself must contain no pink or magenta.
```

### Stone arch road bridge → `rail_bridge.png` (footprint 3 x 1)

```
Same art style, angle, lighting and outline as the train station. Create a short stone arch road bridge on a 3x1 tile footprint: a low brick and stone bridge with a flat grey cobblestone road deck on top, low green-capped parapet walls on both sides, and a round arch underneath through which a railway track passes. The road deck runs along the diagonal that goes from the lower left to the upper right (3 tiles long). The railway passes under the arch along the other diagonal, from the upper left to the lower right: show the dark arch opening and the track (two rails and sleepers) running through it and out of it. Slim ramps at both ends of the deck blend into a flat road.
Exact 2:1 isometric angle, orthographic. Light from the upper left. The base is an isometric parallelogram 3 tiles long and 1 tile wide. No ground around it, no shadow outside the base, no text.
Single object, centered, fully visible, nothing cropped.
Background: plain solid flat magenta (#FF00FF), no gradient. The bridge itself must contain no pink or magenta.
```

Save them as `rail_mountain.png` and `rail_bridge.png` next to the other pictures.

## Milestone 6 step 2: the moving train → `train.png` (older; only used when there is no `train_engine.png`)

The train drives along the railway towards the **upper left**. It must be one straight line of cars seen from the
same 2:1 isometric angle, with the locomotive at the **upper-left** end.

```
Same art style, angle, lighting and outline as the cottage. Create a short cartoon freight train seen from the same 2:1 isometric angle: a red steam locomotive at the upper-left end, followed by a blue wagon and a green wagon loaded with wooden crates, all in one straight line running diagonally from the lower right to the upper left. Wheels visible, no rails, no ground, no smoke, no text or lettering.
Single object, fully visible, nothing cropped.
Background: plain solid flat magenta (#FF00FF).
```

## Milestone 6 step 3: townsfolk and a car

### Townsfolk → `person_1.png` … `person_4.png`

> Removed in v0.45.29: the townsfolk are no longer in the game and the art importer no longer reads these files. Kept for the record.

```
Same cartoon art style, lighting and outline as the cottage. Create one small cheerful townsperson walking, full body, seen from the front at a slight angle from above, [PERSON]. Simple shapes that stay readable when very small. No ground, no shadow, no text.
Background: plain solid flat magenta (#FF00FF).
```

People:
* `person_1`: "a farmer in a red shirt and blue overalls with a straw hat"
* `person_2`: "a woman in a blue dress carrying a basket of bread"
* `person_3`: "a boy in a yellow t-shirt and shorts"
* `person_4`: "an older man in a green jumper with a walking stick"

### Car → `car_front.png`, then `car_back.png` (same chat)

```
Same art style, angle, lighting and outline as the cottage. Create a small cute rounded cartoon car (light blue) seen from the same 2:1 isometric angle, driving towards the lower left, so its front with headlights is visible. Wheels visible, no road, no shadow, no text or number plate.
Background: plain solid flat magenta (#FF00FF).
```

Then: "The exact same car, same angle and size, but now driving away towards the upper right, so its back with red tail lights is visible."

## Milestone 6 step 4: reward icons → `coin.png`, `gem.png`, `xp_star.png`

Same icon prompt as bread (section 15–16). Items:
* `coin`: "a shiny gold coin with a simple embossed wheat symbol, front view"
* `gem`: "a sparkling blue cut gemstone, front view"
* `xp_star`: "a glowing light-blue five-pointed star"

## Milestone 6 step 5: decorations

Same building prompt style as the cottage, one object per image, plain magenta background, no ground around it:
* `tree.png`: "a round leafy cartoon tree with a short brown trunk, on a 1x1 tile footprint (half the cottage width)"
* `flower_bed.png`: "a low square flower bed with a wooden edge and colourful flowers, flat, on a 1x1 tile footprint"
* `bench.png`: "a small wooden park bench with dark iron legs, on a 1x1 tile footprint"
* `fence.png`: "a short white wooden picket fence section running from lower left to upper right, on a 1x1 tile footprint"
* `fountain.png`: "a round stone fountain with a small water jet and blue water, on a 2x2 tile footprint (same width as the cottage)"

## Milestone 7 step 3: orchard and Juice Press

Setup draws the fruit trees from `tree.png` (apples / cherries painted on the leaves), so these are optional upgrades.
Building prompt style as the cottage, plain magenta background:
* `juice_press.png`: "a small cheerful juice press workshop with a big wooden fruit press and barrels, green awning, crates of apples by the door, on a 2x2 tile footprint (same width as the cottage)"
* Trees (1x1, same tree each time, same size and angle as `tree.png`): `apple_tree.png` (ripe red apples), then in the same chat
  `apple_1.png` (small green apples), `apple_2.png` (ripe red apples); `cherry_tree.png`, `cherry_1.png`, `cherry_2.png` the same with cherries.

Icon prompt as bread (section 15–16):
* `apple`: "a shiny red apple with a short stem and one green leaf"
* `cherry`: "two dark red cherries joined by their stems, with a small leaf"
* `apple_juice`: "a glass bottle of golden apple juice with a small apple label and a green cap"
* `cherry_juice`: "a glass bottle of deep red cherry juice with a cherry label and a yellow cap"

## v0.35.0: app icon and store graphic (launch prep)

**App icon → `app_icon.png`** (square, any size from 1024 × 1024; it is NOT cut out, so no magenta background):

```
A square mobile game app icon for a cosy farming and town-building game. Same art style as the cottage.
A single small cottage with a red roof on a round green hill, a little fruit tree beside it, a bright sun and a
fluffy cloud in a clear blue sky. Bright, cheerful colours, soft shading, clean shapes that read well when tiny.
Keep the cottage and tree in the middle of the picture, with only sky and grass near the edges (the phone cuts the
corners into a circle). The background fills the whole square edge to edge. No text, no letters, no border, no frame,
no rounded corners.
```

Put it in the Sources folder and run the art import: it is centre-cropped to a square, scaled to 1024 × 1024 and set
as the Android icon. Until then a simple drawn icon is used.

**Feature graphic → `feature_graphic.png`** (for the Play Store page only, not used in the game):

```
A wide banner, 1024 x 500 pixels, for a cosy farming and town-building mobile game. Same art style as the cottage.
A small cheerful town on green hills seen from a slight isometric angle: cottages with red roofs, a bakery, a wheat
field, fruit trees, a little train at a station. Blue sky with soft clouds. Leave the left third calmer (sky and
grass) so the game name can be added on top later. No text, no letters, no logos, no border.
```

If the tool can't make 1024 × 500 exactly, make a wide image and crop/resize it to 1024 × 500 (JPG or PNG without
transparency).

## v0.36.0: road, paving and ground styles (optional, setup draws simple ones)

Use the **ground texture prompt** from "17–20. Ground textures" (a flat, seamless, top-down square texture). The
script turns each one into a diamond tile, and for roads it also draws the kerbs where roads end or turn, so **don't
draw kerbs or edges** in the texture.

* `dirt_path.png`: "a packed brown dirt path with a few small pebbles"
* `brick_lane.png`: "red clay bricks laid in neat rows with light mortar lines"
* `boardwalk.png`: "warm brown wooden planks laid side by side, small gaps between the planks"
* `checker_tiles.png`: "a checkerboard of cream and terracotta square floor tiles"
* `stone_slabs.png`: "large light grey square stone slabs with thin dark joints"
* `meadow.png`: "short green grass with many tiny white, yellow and pink wildflowers"

The importer shows only part of `checker_tiles.png` (a quarter, i.e. 2 x 2 squares of an 8 x 8 checkerboard) and of
`meadow.png` (40 %) per tile, so squares and flowers are big enough to read (`Spec.TileZoom` in AiArtImporter; edges
are blended so tiles still join).

Shop cards (optional; same style as `landscape.png`): `roads_tool.png` "a single isometric block of ground with a grey
road with a dashed white centre line on top", `paving_tool.png` "a single isometric block with cream and terracotta
checker tiles on top".

## v0.34.0: landscape painting (optional)

* `pavement.png`: same prompt as the grass texture, but "light grey and beige square stone paving slabs, seen from above"
* `landscape.png` (shop card): "a single isometric block of ground: green grass on top and brown earth sides, 1x1 tile"

## Milestone 8 step 4: seasonal decorations (optional, setup draws simple ones)

Same decoration prompt style as `tree.png` (1x1 tile footprint, magenta background, no text):
* `tulip_planter.png`: "a small wooden planter box full of colourful tulips"
* `sunflower_patch.png`: "three tall sunflowers with green leaves growing from a little patch of soil"
* `pumpkin_pile.png`: "a small pile of three orange pumpkins with green stems"
* `snowman.png`: "a cheerful snowman with a black top hat, a carrot nose and a red scarf"

## Milestone 8 step 3: collection items (optional, setup draws simple ones)

Icon prompt as bread (one item per image, magenta background, no text), file name = id:
* Meadow: `lucky_clover` "a four-leaf clover", `golden_acorn` "a shiny golden acorn", `blue_feather` "a soft blue feather",
  `smooth_pebble` "a smooth round grey river pebble", `dewdrop_bead` "a clear light-blue glass bead shaped like a water drop"
* Workshop: `brass_cog` "a small brass cogwheel", `copper_button` "a round copper sewing button with four holes",
  `glass_marble` "a blue glass marble with a swirl inside", `silver_thimble` "a silver sewing thimble",
  `lucky_horseshoe` "an old iron horseshoe"
* Market: `old_coin` "an old worn gold coin with a simple wheat pattern", `postage_stamp` "a red postage stamp with
  perforated edges and a flower picture", `ribbon_bow` "a pink ribbon bow", `pocket_watch` "a silver pocket watch",
  `glass_star` "a small yellow glass star ornament"
* `collections_chest`: "a small wooden treasure chest with gold bands, closed"

## Milestone 8 step 1: delivery truck (optional, setup draws simple ones)

* `truck_depot.png` (building prompt style as the cottage): "a small delivery depot with a wide garage door, a loading
  ramp with stacked crates and a blue roof, on a 2x2 tile footprint (same width as the cottage)"
* `delivery_truck.png` (icon prompt as bread): "a cute small delivery truck with a green cab and a cream cargo box, side view"

## Milestone 7 step 4: event decorations (optional, setup draws simple ones)

Same decoration prompt style as `tree.png` (1x1 tile footprint, magenta background, no text):
* `scarecrow.png`: "a friendly cartoon scarecrow on a wooden pole with a straw hat, a blue patched shirt and straw hands"
* `festival_lantern.png`: "a dark iron lamp post with a hanging round orange paper festival lantern glowing warmly"

## v0.27.4: Build window and top bar → `Art/UI/Build`

Files (owner-made, imported with `AiArtImporter` Kind.Ui; the biggest shape is kept, so crops with bits of neighbours are fine):
`build_sign`, `close_button`, `corner_leaves`, `ribbon_blue/yellow/orange/green/pink`,
`card_houses/town/factories/farm/decorations`, `icon_level`, `icon_barn`. No text in any image (the game writes it).

## v0.41.0: production window baskets (optional, setup draws simple ones) → `Art/UI/Production`

Our own look: woven baskets on a wooden shelf (not cardboard boxes). Same UI prompt style as `close_button`: one object,
flat magenta background, soft cartoon shading, no text.
* `production_basket.png`: "a round woven wicker basket seen from the front, slightly from above, warm honey-brown
  weave, a rolled rim and a dark empty inside, cute cartoon farming game style"
* `production_basket_locked.png`: "the same wicker basket in muted grey, with a small shiny gold padlock hanging on its
  front"
The progress ring and the golden glow are drawn by setup and need no art.
Imported (owner's art, v0.41.0). To import only some pictures without touching the rest, add `-only name1,name2` to
the importer command line.

---

Do a **test set first**: cottage, field, wheat_4, bread and grass. Send those, check them in the game preview, and
only then make the rest.
