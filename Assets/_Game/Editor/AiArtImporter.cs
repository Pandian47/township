using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace TownBuilder.EditorTools
{
    /// <summary>
    /// Turns raw AI-generated images (one object on a flat magenta background, any size) into game-ready sprites:
    /// removes the background, trims, scales to the exact footprint width, puts the footprint's bottom corner at the
    /// sprite pivot, and overwrites the matching placeholder PNG (so every reference and import setting is kept).
    /// Square top-down ground textures are converted into 128x64 isometric diamond tiles.
    ///
    /// Menu: Greenly > Art > Import AI Art Folder...
    /// Command line: -executeMethod TownBuilder.EditorTools.AiArtImporter.ImportFromCommandLine -artSource "D:\path"
    /// Expected file names: see <see cref="Specs"/> and Documentation/ArtPrompts.md.
    /// </summary>
    public static class AiArtImporter
    {
        private enum Kind
        {
            /// <summary>Building: footprint width measured on the lower walls (roof eaves may overhang).</summary>
            Building,
            /// <summary>Flat footprint object (field): width measured on the whole object.</summary>
            Flat,
            /// <summary>Plants drawn on top of a field: fitted inside the field's soil, same canvas as the field.</summary>
            Crop,
            /// <summary>Item icon: fitted into a square.</summary>
            Icon,
            /// <summary>Square top-down texture converted into an isometric diamond tile.</summary>
            Tile,
            /// <summary>Small standing prop (sign): fitted to <see cref="Spec.Width"/> pixels tall, pivot at the bottom centre.</summary>
            Prop,
            /// <summary>
            /// A straight isometric railway drawn diagonally (any length): a one-cell segment is cut along the track
            /// (a whole number of sleepers, so tiles join without seams) into a 128x64 tile along the grid Y axis.
            /// </summary>
            IsoRail,
            /// <summary>
            /// UI art (signs, buttons, ribbons, card pictures, icons): background removed, only the biggest shape kept
            /// (bits of neighbouring objects at the edges are dropped), trimmed, at most <see cref="Spec.Width"/> px.
            /// </summary>
            Ui,
            /// <summary>
            /// One of several pictures drawn on the SAME canvas (a wagon with and without its lid): background removed, nothing trimmed,
            /// the whole canvas scaled to <see cref="Spec.Width"/> px wide, so the layers still line up when drawn on top of each other.
            /// The pivot is the wagon's ground centre.
            /// </summary>
            Layer,
        }

        private sealed class Spec
        {
            public string Source;
            public string Target;
            public Kind Kind;
            public int Width; // footprint width (Building/Flat), canvas width (Crop), square size (Icon)
            public int FootprintX = 1, FootprintY = 1;
            /// <summary>
            /// Moves the drawn picture by this many grid cells (X = screen up-right, Y = screen up-left) without moving the
            /// building itself, for art whose base is a little deeper than its footprint (e.g. a platform over the railway).
            /// </summary>
            public Vector2 NudgeCells;
            /// <summary>
            /// Tiles only: how much of the texture one tile shows (1 = all of it). Smaller = bigger features, e.g. 0.25 shows
            /// a quarter of the width, so pattern details are 4x bigger. Tile edges are blended so tiles still join.
            /// </summary>
            public float TileZoom = 1f;
            /// <summary>
            /// Pixels kept per pixel of the usual 128 px per cell (1 = the standard size). 3 makes the picture three times as detailed:
            /// it is written 3x as big and imported with 3x the pixels per unit, so it covers the same ground but stays sharp when the
            /// camera is zoomed in (v0.42.0, for big pictures such as the Train Station).
            /// </summary>
            public int Detail = 1;
            /// <summary>
            /// v0.45.57: share of the footprint's width the picture is drawn at, centred on the plot (1 = fills it). Homes are 0.7, so
            /// they look small next to the 3 x 3 factories (owner's size reference) while keeping a 2 x 2 yard.
            /// </summary>
            public float VisualScale = 1f;

            /// <summary>Skip the magenta-fringe cleanup (for art that is itself pink, like the pink ribbon).</summary>
            public bool NoFringeFix;
            /// <summary>
            /// The art has no pinks or purples of its own: every purple pixel left after keying (magenta seen through a dark opening,
            /// such as a tunnel floor) becomes a neutral shadow of the same brightness.
            /// </summary>
            public bool PurgeMagenta;
            /// <summary>
            /// v0.45.11: the picture stands on a magenta panel that does not reach the edges (the edges are already see-through, so
            /// normal keying would keep the magenta). Strong magenta becomes see-through, the purple fringe loses its magenta, and
            /// only the largest shape is kept (stray marks beside it go).
            /// </summary>
            public bool KeyMagenta;
            /// <summary>
            /// The picture sits on a plain (white) background that is NOT transparent: only the background connected to the picture's edge is
            /// removed, so white parts inside the art (the letters of a button) stay.
            /// </summary>
            public bool FloodKey;
            /// <summary>Mirror the picture left to right before processing (art drawn facing the other way).</summary>
            public bool MirrorX;
            /// <summary>Set by processing: sprite pivot (bottom corner of the footprint for buildings).</summary>
            public Vector2 Pivot = new Vector2(0.5f, 0f);

            /// <summary>The same picture's settings for its rotated (right-facing) version: footprint X and Y swapped.</summary>
            public Spec Rotated() => new Spec(Source + "_r", Target.Replace(".png", "_r.png"), Kind, Width, FootprintY, FootprintX)
                { NudgeCells = new Vector2(NudgeCells.y, NudgeCells.x), NoFringeFix = NoFringeFix, Detail = Detail };

            public Spec(string source, string target, Kind kind, int width, int footprintX = 1, int footprintY = 1)
            {
                Source = source;
                Target = target;
                Kind = kind;
                Width = width;
                FootprintX = footprintX;
                FootprintY = footprintY;
            }
        }

        private const string Art = "Assets/_Game/Art";

        /// <summary>v0.45.57: homes are drawn smaller than their picture (see <see cref="Spec.VisualScale"/>).</summary>
        public const float HomeScale = 0.5f; // v0.45.59: a 1 x 1 home (the picture is 2 cells wide)

        /// <summary>
        /// v0.45.62: the silo is drawn at this share of its 1 x 1 cell. Its base is round, so at full width it reaches past the
        /// diamond's sides; at 75% the base ellipse fits inside the cell.
        /// </summary>
        public const float SiloScale = 0.75f;

        /// <summary>
        /// v0.45.62: lift for the silo (cells along both axes). <see cref="ApplyVisualScale"/> keeps a scaled picture on its bottom
        /// corner, so this both centres the 75% silo on its cell and, because a round base's lowest point is not a corner, moves it
        /// up a little more to put the base's centre on the cell's centre. (Gives the same pivot as the tested v0.45.62 branch.)
        /// </summary>
        public const float SiloLift = 0.2767f;

        /// <summary>Draws the picture smaller (<see cref="Spec.VisualScale"/>) so it fits a footprint smaller than the picture was drawn for.</summary>
        private static void ApplyVisualScale(Spec spec, int h, ref float pixelsPerUnit, ref Vector2 pivot)
        {
            if (spec.VisualScale >= 0.999f || spec.VisualScale <= 0f) return;
            // v0.45.59: the footprint itself is smaller now (not a small picture centred on a big plot), so the picture keeps its
            // bottom corner on the footprint's bottom corner: only its size changes.
            pixelsPerUnit /= spec.VisualScale;
        }

        // Footprint widths follow AssetImportGuide.md: (w + h) * 64 px. v0.45.56: the Barn, factories and animal farms are 3 x 3 (384 px).
        private static readonly Spec[] Specs =
        {
            // v0.45.59 (owner): a home is 1 x 1 (a field's size) and the Town Hall 2 x 2 (four homes). Their pictures keep their
            // pixel widths (256 and 384 px) and are drawn smaller to fit: half and two thirds.
            new Spec("cottage", Art + "/Buildings/Residential/PH_Building_cottage.png", Kind.Building, 256) { VisualScale = HomeScale },
            new Spec("town_hall", Art + "/Buildings/Community/PH_Building_town_hall.png", Kind.Building, 384) { VisualScale = 2f / 3f },
            new Spec("barn", Art + "/Buildings/Production/PH_Building_barn.png", Kind.Building, 384),
            new Spec("bakery", Art + "/Buildings/Production/PH_Building_bakery.png", Kind.Building, 256) /* v0.45.60: 2 x 2 */,
            // The platform deck is a little deeper than the 2x3 footprint: shift the picture away from the railway (grid +X).
            new Spec("train_station", Art + "/Buildings/Community/PH_Building_train_station.png", Kind.Flat, 400, 2, 3) { NudgeCells = new Vector2(0.45f, 0f), Detail = 3 }, // 400 px wide at 128 px per cell: 25% bigger than its 2 x 3 footprint (320)
            // Vehicles are long diagonal shapes: measure the whole object (Flat), not the lower 40% (Building).
            new Spec("train", Art + "/Vehicles/PH_Vehicle_train.png", Kind.Flat, 384, 1, 5),
            // v0.42.0: the mountain at the end of the railway, a 3 x 3 landmark. The picture is wider than its footprint (road stubs
            // run out of its tunnel on both sides), so it is measured at 430 px wide to get the rock itself onto the footprint.
            new Spec("rail_mountain_v2", Art + "/Buildings/Community/PH_Building_rail_mountain.png", Kind.Flat, 430, 3, 3) { Detail = 3, KeyMagenta = true, PurgeMagenta = true, NudgeCells = new Vector2(-0.17f, -0.64f) }, // v0.45.16 (measured): v2 picture (big road arch) on a magenta panel; rail arches on the tracks, road arch on the road's row; // tunnel arch on the road's row;
            // v0.42.0: the locomotive on its own (the wagons are drawn per crate). 1 x 2 cells; the pivot is its rear corner.
            // v0.43.1 pictures, named by the side of the engine they show:
            // * going away (up-left, towards the mountain), seen from behind: train_engine_back.png → the engine sprite;
            // * coming back (down-right, its front towards the camera): train_engine_front.png → the way-back sprite. It is drawn
            //   heading down-left (across the rails), so it is mirrored left to right, which lines it up with the railway.
            // (The older train_engine.png is no longer used.)
            // v0.45.11: the v2 pictures. The going-away one is on a magenta panel; the coming-back one already faces down-right.
            new Spec("train_engine_back_v2", Art + "/Vehicles/PH_Vehicle_train_engine.png", Kind.Flat, 192, 1, 2) { KeyMagenta = true },
            new Spec("train_engine_front_v2", Art + "/Vehicles/PH_Vehicle_train_engine_back.png", Kind.Flat, 192, 1, 2),
            // v0.42.0: the train's wagons, one picture per state, all on the same canvas (see TrainMover).
            new Spec("train_wagon_empty", Art + "/Vehicles/PH_Vehicle_wagon_empty.png", Kind.Layer, 213),
            new Spec("train_wagon_available", Art + "/Vehicles/PH_Vehicle_wagon_available.png", Kind.Layer, 213),
            new Spec("train_wagon_loaded", Art + "/Vehicles/PH_Vehicle_wagon_loaded.png", Kind.Layer, 213),
            new Spec("train_wagon_cap", Art + "/Vehicles/PH_Vehicle_wagon_cap.png", Kind.Layer, 213),
            // v0.45.62: the round silo fits inside its 1 x 1 cell: drawn at 75% (height too, so it is not squeezed) and lifted so its
            // round base sits in the middle of the diamond instead of spilling onto the neighbouring cells.
            new Spec("silo", Art + "/Buildings/Production/PH_Building_silo.png", Kind.Building, 128) { VisualScale = SiloScale, NudgeCells = SiloLift * Vector2.one },
            new Spec("feed_mill", Art + "/Buildings/Production/PH_Building_feed_mill.png", Kind.Building, 256) /* v0.45.60: 2 x 2 */,
            // 2027-01-01: the Feed Mill V4 render (3D modal/Feed_Mill_V4_Style, v003), the art the game uses now. The old picture above is kept.
            new Spec("feed_mill_v4", Art + "/Buildings/Production/Building_feed_mill_v4.png", Kind.Building, 256),
            new Spec("sugar_mill", Art + "/Buildings/Production/PH_Building_sugar_mill.png", Kind.Building, 256) /* v0.45.60: 2 x 2 */,
            new Spec("creamery", Art + "/Buildings/Production/PH_Building_creamery.png", Kind.Building, 256) /* v0.45.60: 2 x 2 */,
            new Spec("chicken_coop", Art + "/Buildings/Farming/PH_Building_chicken_coop.png", Kind.Building, 256) /* v0.45.60: 2 x 2 */,
            new Spec("dairy_shed", Art + "/Buildings/Farming/PH_Building_dairy_shed.png", Kind.Building, 256), // v0.45.59: 2 x 2
            new Spec("tree", Art + "/Buildings/Decorations/PH_Building_tree.png", Kind.Building, 128),
            new Spec("flower_bed", Art + "/Buildings/Decorations/PH_Building_flower_bed.png", Kind.Flat, 128),
            new Spec("bench", Art + "/Buildings/Decorations/PH_Building_bench.png", Kind.Building, 128),
            new Spec("fence", Art + "/Buildings/Decorations/PH_Building_fence.png", Kind.Building, 128),
            new Spec("fountain", Art + "/Buildings/Decorations/PH_Building_fountain.png", Kind.Building, 256),
            // Tall, thin decorations: sized by height (about a tree), pivot at the bottom centre like other 1x1 objects.
            new Spec("scarecrow", Art + "/Buildings/Decorations/PH_Building_scarecrow.png", Kind.Prop, 170),
            new Spec("festival_lantern", Art + "/Buildings/Decorations/PH_Building_festival_lantern.png", Kind.Prop, 165),
            new Spec("tulip_planter", Art + "/Buildings/Decorations/PH_Building_tulip_planter.png", Kind.Building, 128),
            new Spec("sunflower_patch", Art + "/Buildings/Decorations/PH_Building_sunflower_patch.png", Kind.Prop, 160),
            new Spec("pumpkin_pile", Art + "/Buildings/Decorations/PH_Building_pumpkin_pile.png", Kind.Building, 128),
            new Spec("snowman", Art + "/Buildings/Decorations/PH_Building_snowman.png", Kind.Prop, 160),
            new Spec("field", Art + "/Buildings/Farming/PH_Building_field.png", Kind.Flat, 128)
                { NudgeCells = -2f * ArtConventions.FieldSoilDrop * Vector2.one }, // v0.45.50: soil top on the cell, not the rim below it
            // Milestone 7 step 3: the orchard. Trees are drawn from tree.png by setup; these names replace them if supplied.
            new Spec("juice_press", Art + "/Buildings/Production/PH_Building_juice_press.png", Kind.Building, 384) { VisualScale = 2f / 3f } /* v0.45.60: 2 x 2 (the picture is 384 px, 3 cells) */,
            new Spec("truck_depot", Art + "/Buildings/Community/PH_Building_truck_depot.png", Kind.Building, 384) { VisualScale = 2f / 3f } /* v0.45.60: 2 x 2 (the picture is 384 px, 3 cells) */,
            new Spec("delivery_truck", Art + "/UI/PH_Icon_Truck.png", Kind.Icon, 128),
            new Spec("collections_chest", Art + "/UI/PH_Icon_Chest.png", Kind.Icon, 128),
            new Spec("lucky_clover", Art + "/Collectibles/PH_Collectible_lucky_clover.png", Kind.Icon, 128),
            new Spec("golden_acorn", Art + "/Collectibles/PH_Collectible_golden_acorn.png", Kind.Icon, 128),
            new Spec("blue_feather", Art + "/Collectibles/PH_Collectible_blue_feather.png", Kind.Icon, 128),
            new Spec("smooth_pebble", Art + "/Collectibles/PH_Collectible_smooth_pebble.png", Kind.Icon, 128),
            new Spec("dewdrop_bead", Art + "/Collectibles/PH_Collectible_dewdrop_bead.png", Kind.Icon, 128),
            new Spec("brass_cog", Art + "/Collectibles/PH_Collectible_brass_cog.png", Kind.Icon, 128),
            new Spec("copper_button", Art + "/Collectibles/PH_Collectible_copper_button.png", Kind.Icon, 128),
            new Spec("glass_marble", Art + "/Collectibles/PH_Collectible_glass_marble.png", Kind.Icon, 128),
            new Spec("silver_thimble", Art + "/Collectibles/PH_Collectible_silver_thimble.png", Kind.Icon, 128),
            new Spec("lucky_horseshoe", Art + "/Collectibles/PH_Collectible_lucky_horseshoe.png", Kind.Icon, 128),
            new Spec("old_coin", Art + "/Collectibles/PH_Collectible_old_coin.png", Kind.Icon, 128),
            new Spec("postage_stamp", Art + "/Collectibles/PH_Collectible_postage_stamp.png", Kind.Icon, 128),
            new Spec("ribbon_bow", Art + "/Collectibles/PH_Collectible_ribbon_bow.png", Kind.Icon, 128),
            new Spec("pocket_watch", Art + "/Collectibles/PH_Collectible_pocket_watch.png", Kind.Icon, 128),
            new Spec("glass_star", Art + "/Collectibles/PH_Collectible_glass_star.png", Kind.Icon, 128),
            new Spec("apple_tree", Art + "/Buildings/Farming/PH_Building_apple_tree.png", Kind.Building, 128),
            new Spec("cherry_tree", Art + "/Buildings/Farming/PH_Building_cherry_tree.png", Kind.Building, 128),
            new Spec("apple_1", Art + "/Crops/PH_Crop_apple_1.png", Kind.Building, 128),
            new Spec("apple_2", Art + "/Crops/PH_Crop_apple_2.png", Kind.Building, 128),
            new Spec("cherry_1", Art + "/Crops/PH_Crop_cherry_1.png", Kind.Building, 128),
            new Spec("cherry_2", Art + "/Crops/PH_Crop_cherry_2.png", Kind.Building, 128),
            new Spec("apple", Art + "/Products/PH_Product_apple.png", Kind.Icon, 128),
            new Spec("cherry", Art + "/Products/PH_Product_cherry.png", Kind.Icon, 128),
            new Spec("apple_juice", Art + "/Products/PH_Product_apple_juice.png", Kind.Icon, 128),
            new Spec("cherry_juice", Art + "/Products/PH_Product_cherry_juice.png", Kind.Icon, 128),
            // wheat_1..5: drawn at 512 px per unit since v0.45.41 (Sources/wheat_stage1..5.svg); not imported, so an art import can not bring the old ones back.
            // corn_1..5: drawn at 512 px per unit since v0.45.42 (Sources/corn_stage1..5.svg); not imported either.
            // soybean_1..5: drawn at 512 px per unit since v0.45.48 (Sources/soybean_stage1..3.svg, Sources/crop_plants); not imported either.
            // sugarcane_1..5: drawn at 512 px per unit since v0.45.44 (Sources/sugarcane_stage1..3.svg, Sources/crop_plants); not imported either.
            new Spec("bread", Art + "/Products/PH_Product_bread.png", Kind.Icon, 128),
            new Spec("corn_bread", Art + "/Products/PH_Product_corn_bread.png", Kind.Icon, 128),
            new Spec("chicken_feed", Art + "/Products/PH_Product_chicken_feed.png", Kind.Icon, 128),
            new Spec("cow_feed", Art + "/Products/PH_Product_cow_feed.png", Kind.Icon, 128),
            new Spec("egg", Art + "/Products/PH_Product_egg.png", Kind.Icon, 128),
            new Spec("milk", Art + "/Products/PH_Product_milk.png", Kind.Icon, 128),
            new Spec("sugar", Art + "/Products/PH_Product_sugar.png", Kind.Icon, 128),
            new Spec("cookies", Art + "/Products/PH_Product_cookies.png", Kind.Icon, 128),
            new Spec("cake", Art + "/Products/PH_Product_cake.png", Kind.Icon, 128),
            new Spec("butter", Art + "/Products/PH_Product_butter.png", Kind.Icon, 128),
            new Spec("cheese", Art + "/Products/PH_Product_cheese.png", Kind.Icon, 128),
            new Spec("planks", Art + "/Materials/PH_Material_planks.png", Kind.Icon, 128),
            new Spec("bricks", Art + "/Materials/PH_Material_bricks.png", Kind.Icon, 128),
            new Spec("nails", Art + "/Materials/PH_Material_nails.png", Kind.Icon, 128),
            // v0.44.2 expansion tools (axe.png, shovel.png, saw.png on magenta).
            new Spec("axe", Art + "/Materials/PH_Material_axe.png", Kind.Icon, 128),
            new Spec("shovel", Art + "/Materials/PH_Material_shovel.png", Kind.Icon, 128),
            new Spec("saw", Art + "/Materials/PH_Material_saw.png", Kind.Icon, 128),
            // Car: 1.3 x 0.7 cells along X; footprint 13x7 only sets the pivot ratio (bottom corner at 7/20 across).
            // v0.44.5 / v0.44.8: vehicles are about half a road cell wide on screen (the car was a full cell, 128 px). Width = the whole picture on screen; the
            // footprint ratio (length 13 : width 7, the fire engine 15 : 7) places the pivot under the vehicle's rear corner.
            new Spec("car_front", Art + "/Vehicles/PH_Vehicle_car_front.png", Kind.Flat, 52, 13, 7) { Detail = 2 },
            new Spec("car_back", Art + "/Vehicles/PH_Vehicle_car_back.png", Kind.Flat, 52, 13, 7) { Detail = 2 },
            new Spec("ambulance_front_transparent_1600", Art + "/Vehicles/PH_Vehicle_ambulance_front.png", Kind.Flat, 56, 13, 7) { Detail = 2 },
            new Spec("ambulance_back_transparent_1600", Art + "/Vehicles/PH_Vehicle_ambulance_back.png", Kind.Flat, 56, 13, 7) { Detail = 2 },
            new Spec("fire_front_transparent_1600", Art + "/Vehicles/PH_Vehicle_fire_engine_front.png", Kind.Flat, 64, 15, 7) { Detail = 2 },
            new Spec("fire_back_transparent_1600", Art + "/Vehicles/PH_Vehicle_fire_engine_back.png", Kind.Flat, 64, 15, 7) { Detail = 2 },
            new Spec("shopvan_front_transparent_1600", Art + "/Vehicles/PH_Vehicle_shop_van_front.png", Kind.Flat, 56, 13, 7) { Detail = 2 },
            new Spec("shopvan_back_transparent_1600", Art + "/Vehicles/PH_Vehicle_shop_van_back.png", Kind.Flat, 56, 13, 7) { Detail = 2 },
            new Spec("van_front_transparent_1600", Art + "/Vehicles/PH_Vehicle_van_front.png", Kind.Flat, 56, 13, 7) { Detail = 2 },
            new Spec("van_back_transparent_1600", Art + "/Vehicles/PH_Vehicle_van_back.png", Kind.Flat, 56, 13, 7) { Detail = 2 },
            new Spec("coin", Art + "/UI/PH_Icon_Coin.png", Kind.Icon, 64),
            new Spec("gem", Art + "/UI/PH_Icon_Gem.png", Kind.Icon, 64),
            new Spec("xp_star", Art + "/UI/PH_Icon_Xp.png", Kind.Icon, 64),
            new Spec("for_sale_sign", Art + "/Environment/PH_Sign_ForSale.png", Kind.Prop, 96),
            new Spec("rail", Art + "/Environment/Tiles/PH_Tile_Rail.png", Kind.IsoRail, 128),
            new Spec("grass", Art + "/Environment/Tiles/PH_Tile_Grass.png", Kind.Tile, 128),
            new Spec("sand", Art + "/Environment/Tiles/PH_Tile_Sand.png", Kind.Tile, 128),
            new Spec("water", Art + "/Environment/Tiles/PH_Tile_Water.png", Kind.Tile, 128),
            new Spec("road", Art + "/Environment/Tiles/PH_Tile_Road.png", Kind.Tile, 128),
            new Spec("pavement", Art + "/Environment/Tiles/PH_Tile_Pavement.png", Kind.Tile, 128),
            // v0.36.0 landscape styles (top-down textures, turned into diamonds like the grass).
            new Spec("dirt_path", Art + "/Environment/Tiles/PH_Tile_DirtPath.png", Kind.Tile, 128),
            new Spec("brick_lane", Art + "/Environment/Tiles/PH_Tile_BrickLane.png", Kind.Tile, 128),
            new Spec("boardwalk", Art + "/Environment/Tiles/PH_Tile_Boardwalk.png", Kind.Tile, 128),
            // v0.36.2: show part of the texture per tile so the squares / flowers read at tile size.
            // The checker image has 8x8 squares: a quarter = 2x2 big squares per tile (pattern period, so no seams).
            new Spec("checker_tiles", Art + "/Environment/Tiles/PH_Tile_CheckerTiles.png", Kind.Tile, 128) { TileZoom = 0.25f },
            new Spec("stone_slabs", Art + "/Environment/Tiles/PH_Tile_StoneSlabs.png", Kind.Tile, 128),
            new Spec("meadow", Art + "/Environment/Tiles/PH_Tile_Meadow.png", Kind.Tile, 128) { TileZoom = 0.4f },
            new Spec("landscape", Art + "/Buildings/Decorations/PH_Building_landscape.png", Kind.Flat, 128),
            new Spec("roads_tool", Art + "/Buildings/Decorations/PH_Building_roads_tool.png", Kind.Flat, 128),
            new Spec("paving_tool", Art + "/Buildings/Decorations/PH_Building_paving_tool.png", Kind.Flat, 128),

            // v0.27.4: Build window and top bar art.
            new Spec("build_sign", Art + "/UI/Build/UI_BuildSign.png", Kind.Ui, 1024),
            new Spec("close_button", Art + "/UI/Build/UI_CloseButton.png", Kind.Ui, 256),
            new Spec("corner_leaves", Art + "/UI/Build/UI_CornerLeaves.png", Kind.Ui, 256),
            new Spec("ribbon_blue", Art + "/UI/Build/UI_Ribbon_Blue.png", Kind.Ui, 400),
            new Spec("ribbon_yellow", Art + "/UI/Build/UI_Ribbon_Yellow.png", Kind.Ui, 400),
            // v0.43.3: the Build button in the bottom bar (a cream tile with a hard hat; already on a transparent background).
            new Spec("build", Art + "/UI/Hud/UI_BuildButton.png", Kind.Ui, 256),
            new Spec("ribbon_orange", Art + "/UI/Build/UI_Ribbon_Orange.png", Kind.Ui, 400),
            new Spec("ribbon_green", Art + "/UI/Build/UI_Ribbon_Green.png", Kind.Ui, 400),
            new Spec("ribbon_pink", Art + "/UI/Build/UI_Ribbon_Pink.png", Kind.Ui, 400) { NoFringeFix = true },
            new Spec("card_houses", Art + "/UI/Build/UI_Card_Houses.png", Kind.Ui, 400),
            new Spec("card_town", Art + "/UI/Build/UI_Card_Town.png", Kind.Ui, 400),
            new Spec("card_factories", Art + "/UI/Build/UI_Card_Factories.png", Kind.Ui, 400),
            new Spec("card_farm", Art + "/UI/Build/UI_Card_Farm.png", Kind.Ui, 400),
            new Spec("card_decorations", Art + "/UI/Build/UI_Card_Decorations.png", Kind.Ui, 400),
            new Spec("icon_level", Art + "/UI/PH_Icon_Level.png", Kind.Ui, 160),
            new Spec("icon_barn", Art + "/UI/PH_Icon_Barn.png", Kind.Ui, 160),
            // v0.41.0 production window baskets (optional; setup draws simple ones).
            new Spec("production_basket", Art + "/UI/Production/PH_UI_Basket.png", Kind.Ui, 180),
            new Spec("production_basket_locked", Art + "/UI/Production/PH_UI_BasketLocked.png", Kind.Ui, 180),
            // v0.42.0 daily reward window (sources in Sources/daily-rewards). The window has a see-through hole; the scene picture goes behind it.
            new Spec("reward-bg", Art + "/UI/Daily/PH_UI_RewardWindow.png", Kind.Ui, 1400),
            new Spec("reward-banner", Art + "/UI/Daily/PH_UI_RewardScene.png", Kind.Ui, 1600),
            new Spec("reward-plain", Art + "/UI/Daily/PH_UI_RewardCard.png", Kind.Ui, 420),
            new Spec("reward-today", Art + "/UI/Daily/PH_UI_RewardToday.png", Kind.Ui, 520),
            new Spec("reward-tick", Art + "/UI/Daily/PH_UI_RewardTick.png", Kind.Ui, 260),
            new Spec("reward-locked", Art + "/UI/Daily/PH_UI_RewardLocked.png", Kind.Ui, 360),
            new Spec("reward-close", Art + "/UI/Daily/PH_UI_RewardClose.png", Kind.Ui, 256),
            new Spec("reward-box", Art + "/UI/Daily/PH_UI_RewardChest.png", Kind.Ui, 400),
            new Spec("reward-claim", Art + "/UI/Daily/PH_UI_RewardClaim.png", Kind.Ui, 420),
            // v0.42.0 Barn window (sources in Sources/modal/barn): the frame has a see-through hole for the items and a slot for the capacity.
            new Spec("modal-barn", Art + "/UI/Barn/PH_UI_BarnWindow.png", Kind.Ui, 1500),
            new Spec("modal-upgrade", Art + "/UI/Barn/PH_UI_BarnUpgrade.png", Kind.Ui, 440) { FloodKey = true },
            new Spec("modal-close", Art + "/UI/Barn/PH_UI_BarnClose.png", Kind.Ui, 128) { FloodKey = true },
        };

        // Crop plants sit inside the field's soil: narrower than the field and lifted by the field's border height.
        private const float CropWidthFraction = 0.74f;
        private const int CropBottomOffset = 14;

        // Background keying (0..1 colour distance from the magenta background).
        private const float KeyInner = 0.14f;
        private const float KeyOuter = 0.32f;

        [MenuItem("Greenly/Art/Import AI Art Folder...", priority = 30)]
        public static void ImportMenu()
        {
            string folder = EditorUtility.OpenFolderPanel("Folder with AI images (cottage.png, field.png...)", "", "");
            if (string.IsNullOrEmpty(folder)) return;
            var report = Import(folder);
            EditorUtility.DisplayDialog("AI art import", report, "OK");
        }

        /// <summary>
        /// Makes <c>PH_Vehicle_train_engine_back.png</c> (the locomotive facing down-right, for the way back) from the up-left one, so the
        /// locomotive leads in both directions until there is a drawn picture (<c>train_engine_front.png</c> through the importer replaces it).
        /// The picture shows the side of the locomotive that faces the camera, so it is mirrored along the track: flipped left to right and
        /// sheared along the slope of its wheel line so it still sits on the same rails.
        /// The pivot (the footprint's lower corner) stays where it is, so the picture sits on the same cells. The roof and the front face
        /// are only approximately right (they were not on that side), the long side is exact.
        /// </summary>
        [MenuItem("Greenly/Art/Make Back-Facing Engine From The Front One", priority = 31)]
        public static void MakeEngineBackFromCommandLine()
        {
            try
            {
                const string frontPath = "Assets/_Game/Art/Vehicles/PH_Vehicle_train_engine.png";
                const string backPath = "Assets/_Game/Art/Vehicles/PH_Vehicle_train_engine_back.png";
                var importer = (TextureImporter)AssetImporter.GetAtPath(frontPath);
                if (importer == null) throw new InvalidOperationException("No locomotive picture yet: import train_engine_back.png (the engine going away) first.");
                var src = Load(Path.Combine(Directory.GetCurrentDirectory(), frontPath));
                float px = importer.spritePivot.x * src.W, py = importer.spritePivot.y * src.H;

                // Where the locomotive is and how its wheels slope: the lower edge of the picture (a line through the wheels) rises or falls
                // by this much per pixel. The mirrored picture must slope the same way (it runs along the same rails), so it is sheared.
                int minX = src.W, maxX = -1;
                for (int x = 0; x < src.W; x++)
                for (int y = 0; y < src.H; y++)
                    if (src[x, y].a > 0.5f) { minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x); break; }
                if (maxX <= minX) throw new InvalidOperationException("The locomotive picture is empty.");
                float centre = (minX + maxX + 1) * 0.5f;
                int from = minX + (maxX - minX) / 5, to = minX + (maxX - minX) * 85 / 100;
                double sx = 0, sy = 0, sxx = 0, sxy = 0;
                int count = 0;
                for (int x = from; x <= to; x++)
                {
                    int low = -1;
                    for (int y = 0; y < src.H; y++)
                        if (src[x, y].a > 0.78f) { low = y; break; }
                    if (low < 0) continue;
                    sx += x; sy += low; sxx += (double)x * x; sxy += (double)x * low; count++;
                }

                float slope = count > 2 ? (float)((count * sxy - sx * sy) / (count * sxx - sx * sx)) : -0.5f;  // rows per pixel, rows go up
                float shear = -2f * slope;                                   // old row = new row + shear * (x - centre)

                // The sheared picture needs room above and below (one end moves up, the other down).
                int pad = Mathf.CeilToInt(Mathf.Abs(shear) * 0.5f * src.W) + 4;
                var dst = new Img(src.W, src.H + 2 * pad);
                for (int y = 0; y < dst.H; y++)
                for (int x = 0; x < dst.W; x++)
                {
                    float xx = x + 0.5f;
                    float ox = 2f * centre - xx - 0.5f;                       // flipped along the locomotive
                    float oy = (y - pad + 0.5f) + shear * (xx - centre) - 0.5f;
                    if (ox < 1f || oy < 1f || ox > src.W - 2f || oy > src.H - 2f) continue;
                    var c = Bilinear(src, ox, oy);
                    dst[x, y] = c.a > 0.001f ? new Color(c.r / c.a, c.g / c.a, c.b / c.a, c.a) : Color.clear;
                }

                var spec = new Spec("train_engine_back", backPath, Kind.Flat, 192, 1, 2) { Pivot = new Vector2(importer.spritePivot.x, (pad + py) / dst.H) };
                Debug.Log($"[AiArt] locomotive wheel line slope {slope:0.###} rows per pixel, centre {centre:0.#}, shear {shear:0.###}");
                WritePng(dst, backPath);
                ConfigureImporter(spec);
                Debug.Log($"[AiArt] Back-facing locomotive made from the front one: {backPath} ({dst.W}x{dst.H}).");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        public static void ImportFromCommandLine()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-artSource");
                if (i < 0 || i + 1 >= args.Length) throw new ArgumentException("Pass -artSource <folder>");
                // Optional -only a,b: import just these source names (leaves every other picture in the project alone).
                int o = Array.IndexOf(args, "-only");
                var only = o >= 0 && o + 1 < args.Length
                    ? new HashSet<string>(args[o + 1].Split(',').Select(n => n.Trim()), StringComparer.OrdinalIgnoreCase)
                    : null;
                Debug.Log("[AiArt] " + Import(args[i + 1], only));
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>Processes every known file found in <paramref name="folder"/>. Returns a short report.</summary>
        public static string Import(string folder, ICollection<string> only = null)
        {
            if (!Directory.Exists(folder)) throw new DirectoryNotFoundException(folder);
            var rotated = new List<(Spec spec, string path, string id)>();
            var done = new List<string>();
            var missing = new List<string>();

            foreach (var spec in Specs)
            {
                if (only != null && !only.Contains(spec.Source)) continue;
                // Buildings may come in two facings (v0.40.0): <name>_l = normal, <name>_r = rotated. A plain <name> still works.
                string source = (spec.Kind == Kind.Building ? FindSource(folder, spec.Source + "_l") : null) ?? FindSource(folder, spec.Source);
                if (source == null) { missing.Add(spec.Source); continue; }
                if (spec.Kind == Kind.Building)
                {
                    var right = FindSource(folder, spec.Source + "_r");
                    if (right != null) rotated.Add((spec.Rotated(), right, spec.Source));
                }

                var image = Load(source);
                if (spec.MirrorX) image = MirrorLeftRight(image);
                var output = Process(image, spec);
                if (spec.NudgeCells != Vector2.zero)
                {
                    // One grid cell along X is (0.5, 0.25) world units, along Y (-0.5, 0.25). Moving the picture by w = moving
                    // the pivot by -w (in pixels, as a share of the sprite size).
                    var world = spec.NudgeCells.x * new Vector2(0.5f, 0.25f) + spec.NudgeCells.y * new Vector2(-0.5f, 0.25f);
                    float ppu = ArtConventions.PixelsPerUnit * spec.Detail;
                    spec.Pivot -= new Vector2(world.x * ppu / output.W, world.y * ppu / output.H);
                }
                WritePng(output, spec.Target);
                ConfigureImporter(spec);
                done.Add($"{spec.Source} -> {Path.GetFileName(spec.Target)} ({output.W}x{output.H})");
                Debug.Log($"[AiArt] {spec.Source}: {image.W}x{image.H} -> {spec.Target} ({output.W}x{output.H})");
            }

            // Joined roads (v0.36.0): redraw the kerbed pictures of every road style whose texture was just imported.
            var roadSources = new System.Collections.Generic.Dictionary<string, TownBuilder.Domain.Terrain>
            {
                { "road", TownBuilder.Domain.Terrain.Road }, { "dirt_path", TownBuilder.Domain.Terrain.DirtPath },
                { "brick_lane", TownBuilder.Domain.Terrain.BrickLane }, { "boardwalk", TownBuilder.Domain.Terrain.Boardwalk },
            };
            var redraw = done.Select(d => d.Split(' ')[0]).Where(roadSources.ContainsKey).Select(n => roadSources[n]).ToList();
            RoadTileBuilder.BuildAll(redraw);

            // App icon (v0.35.0): a full square picture, kept as drawn (no background removal).
            if (AppIconTools.ImportFromSource(folder))
            {
                AppIconTools.EnsureAndApply();
                done.Add(AppIconTools.SourceFileName + " -> AppIcon.png (1024x1024)");
            }

            // v0.45.20: the open yellow wagon the train comes back with.
            if ((only == null || only.Contains("train_return")) && TrainReturnArt.ImportFromSource(folder))
                done.Add(TrainReturnArt.SourceFileName + " -> PH_Vehicle_wagon_return.png");

            // Loading screen (v0.45.0): a full scene, kept as drawn.
            if ((only == null || only.Contains("loading_screen")) && LoadingScreenArt.ImportFromSource(folder))
                done.Add(LoadingScreenArt.SourceFileName + " -> UI_LoadingScreen.png");
            // v0.45.8: the loading video (the same scene animated).
            if ((only == null || only.Contains("loading_screen") || only.Contains("loading_video")) && LoadingScreenArt.ImportVideoFromSource(folder))
                done.Add(LoadingScreenArt.VideoSourceFileName + " -> UI_LoadingVideo.mp4");

            // Rotated pictures: same processing with the footprint turned; set as the building's right-facing picture.
            foreach (var (rspec, path, id) in rotated)
            {
                var image = Load(path);
                var output = Process(image, rspec);
                if (rspec.NudgeCells != Vector2.zero)
                {
                    var world = rspec.NudgeCells.x * new Vector2(0.5f, 0.25f) + rspec.NudgeCells.y * new Vector2(-0.5f, 0.25f);
                    rspec.Pivot -= new Vector2(world.x * ArtConventions.PixelsPerUnit / output.W, world.y * ArtConventions.PixelsPerUnit / output.H);
                }

                WritePng(output, rspec.Target);
                ConfigureImporter(rspec);
                var content = AssetDatabase.LoadAssetAtPath<GameContent>(ProjectSetup.ContentPath);
                if (content != null && content.TryGetBuilding(id, out var def))
                {
                    def.EditorSetFlippedSprite(AssetDatabase.LoadAssetAtPath<Sprite>(rspec.Target));
                    EditorUtility.SetDirty(def);
                }

                done.Add($"{rspec.Source} -> {Path.GetFileName(rspec.Target)} ({output.W}x{output.H})");
                Debug.Log($"[AiArt] {rspec.Source}: {image.W}x{image.H} -> {rspec.Target} ({output.W}x{output.H}), rotated facing of {id}");
            }

            AssetDatabase.SaveAssets();
            var unknown = Directory.GetFiles(folder, "*.png").Select(Path.GetFileNameWithoutExtension)
                .Select(n => n.EndsWith("_l") || n.EndsWith("_r") ? n.Substring(0, n.Length - 2) : n)
                .Where(n => !string.Equals(n + ".png", AppIconTools.SourceFileName, StringComparison.OrdinalIgnoreCase))
                .Where(n => Specs.All(s => !string.Equals(s.Source, n, StringComparison.OrdinalIgnoreCase))).ToList();

            return $"Imported {done.Count}: {string.Join(", ", done.Select(d => d.Split(' ')[0]))}." +
                   (missing.Count > 0 ? $" Not found (placeholders kept): {string.Join(", ", missing)}." : "") +
                   (unknown.Count > 0 ? $" Ignored unknown files: {string.Join(", ", unknown)}." : "");
        }

        // ------------------------------------------------------------------ Processing

        /// <summary>Straight (non-premultiplied) RGBA float image, row 0 = bottom (Unity texture order).</summary>
        private sealed class Img
        {
            public readonly int W, H;
            public readonly Color[] P;

            public Img(int w, int h)
            {
                W = w;
                H = h;
                P = new Color[w * h];
            }

            public Color this[int x, int y]
            {
                get => P[y * W + x];
                set => P[y * W + x] = value;
            }
        }

        /// <summary>Ground centre of the wagon on its 426 x 401 canvas (share of width from the left, share of height from the bottom).</summary>
        private static readonly Vector2 WagonPivot = new Vector2(0.52f, 0.29f);

        private static Img Process(Img src, Spec spec)
        {
            if (spec.Kind == Kind.Tile) return MakeIsoTile(src, spec.Width, spec.TileZoom);
            if (spec.Kind == Kind.IsoRail) return MakeRailTile(KeyBackground(src), spec.Width);

            var keyed = spec.FloodKey ? KeyBackgroundFromEdge(src) : KeyBackground(src, !spec.NoFringeFix);
            if (spec.KeyMagenta)
            {
                KeyMagentaPixels(keyed);
                KeepLargestShape(keyed);
            }
            if (spec.PurgeMagenta) PurgeMagentaPixels(keyed);
            if (spec.Kind == Kind.Layer)
            {
                int outW = spec.Width, outH = Mathf.RoundToInt(src.H * (outW / (float)src.W));
                spec.Pivot = WagonPivot;
                return Resample(keyed, 0, 0, src.W, src.H, outW, outH);
            }

            if (spec.Kind == Kind.Ui) KeepLargestShape(keyed);
            if (!FindBounds(keyed, out int minX, out int maxX, out int minY, out int maxY))
                throw new InvalidOperationException($"{spec.Source}: no object found on the background");

            switch (spec.Kind)
            {
                case Kind.Prop:
                {
                    float scale = spec.Width / (float)(maxY - minY + 1);
                    float cx = (minX + maxX + 1) * 0.5f;
                    int outW = Mathf.CeilToInt((maxX - minX + 1) * scale) + 2;
                    float srcW = outW / scale;
                    spec.Pivot = new Vector2(0.5f, 0f);
                    return Resample(keyed, cx - srcW * 0.5f, minY, srcW, spec.Width / scale, outW, spec.Width);
                }

                case Kind.Ui:
                {
                    const int pad = 2;
                    float w = maxX - minX + 1 + 2 * pad, h = maxY - minY + 1 + 2 * pad;
                    float scale = Mathf.Min(1f, spec.Width / Mathf.Max(w, h));
                    int outW = Mathf.Max(1, Mathf.RoundToInt(w * scale)), outH = Mathf.Max(1, Mathf.RoundToInt(h * scale));
                    return Resample(keyed, minX - pad, minY - pad, w, h, outW, outH);
                }

                case Kind.Icon:
                {
                    int margin = Mathf.RoundToInt(spec.Width * 0.05f);
                    float size = Mathf.Max(maxX - minX + 1, maxY - minY + 1);
                    float scale = (spec.Width - 2 * margin) / size;
                    float cx = (minX + maxX + 1) * 0.5f, cy = (minY + maxY + 1) * 0.5f;
                    float half = spec.Width * 0.5f / scale;
                    return Resample(keyed, cx - half, cy - half, half * 2f, half * 2f, spec.Width, spec.Width);
                }

                case Kind.Crop:
                {
                    float plantWidth = spec.Width * CropWidthFraction;
                    float scale = plantWidth / (maxX - minX + 1);
                    float cx = (minX + maxX + 1) * 0.5f;
                    int outH = Mathf.CeilToInt((maxY - minY + 1) * scale) + CropBottomOffset;
                    float srcW = spec.Width / scale;
                    float srcBottom = minY - CropBottomOffset / scale;
                    return Resample(keyed, cx - srcW * 0.5f, srcBottom, srcW, outH / scale, spec.Width, outH);
                }

                default: // Building, Flat
                {
                    int left = minX, right = maxX;
                    if (spec.Kind == Kind.Building) MeasureBase(keyed, minY, maxY, out left, out right);
                    float scale = spec.Width * spec.Detail / (float)(right - left + 1);
                    float cx = (left + right + 1) * 0.5f;
                    // Symmetric canvas around the footprint centre so the pivot (0.5, 0) stays the bottom corner.
                    float halfSrc = Mathf.Max(cx - minX, maxX + 1 - cx);
                    int outW = 2 * Mathf.CeilToInt(halfSrc * scale);
                    int outH = Mathf.CeilToInt((maxY - minY + 1) * scale);
                    float srcW = outW / scale;
                    // Bottom corner of a w×h footprint sits h/(w+h) of the way across the base (0.5 for square ones).
                    float cornerShare = spec.FootprintY / (float)(spec.FootprintX + spec.FootprintY);
                    spec.Pivot = new Vector2(0.5f + spec.Width * spec.Detail * (cornerShare - 0.5f) / outW, 0f);
                    return Resample(keyed, cx - srcW * 0.5f, minY, srcW, outH / scale, outW, outH);
                }
            }
        }

        /// <summary>Background colour = median of the border pixels; alpha from the distance to it; colour unmixed at edges.</summary>
        /// <summary>v0.45.11: magenta (red and blue both well above green) becomes see-through; part-magenta edge pixels fade and lose it.</summary>
        private static void KeyMagentaPixels(Img img)
        {
            const float solid = 0.45f, start = 0.10f;
            for (int i = 0; i < img.P.Length; i++)
            {
                var c = img.P[i];
                if (c.a <= 0f) continue;
                float excess = Mathf.Min(c.r, c.b) - c.g;
                if (excess <= start) continue;
                if (excess >= solid)
                {
                    img.P[i] = new Color(0f, 0f, 0f, 0f);
                    continue;
                }

                float keep = (solid - excess) / (solid - start);
                img.P[i] = new Color(Mathf.Clamp01(c.r - excess), c.g, Mathf.Clamp01(c.b - excess), c.a * keep);
            }
        }

        private static void PurgeMagentaPixels(Img img)
        {
            for (int i = 0; i < img.P.Length; i++)
            {
                var c = img.P[i];
                if (c.a <= 0f) continue;
                float excess = Mathf.Min(c.r, c.b) - c.g;
                if (excess <= 0.06f) continue;
                // Same brightness, no colour, a touch cool and dark: shadow inside an opening.
                float lum = Mathf.Min(0.35f, 0.3f * c.r + 0.59f * c.g + 0.11f * c.b) * 0.8f;
                img.P[i] = new Color(lum * 0.95f, lum, lum * 1.05f, c.a);
            }
        }

        private static Img KeyBackground(Img src, bool fixFringe = true)
        {
            var border = new List<Color>();
            for (int x = 0; x < src.W; x += 4) { border.Add(src[x, 0]); border.Add(src[x, src.H - 1]); }
            for (int y = 0; y < src.H; y += 4) { border.Add(src[0, y]); border.Add(src[src.W - 1, y]); }

            // A picture saved with a see-through background (alpha) needs no keying: its own alpha is the cut-out.
            if (border.OrderBy(c => c.a).ElementAt(border.Count / 2).a < 0.1f) return src;

            float Median(Func<Color, float> f) => border.Select(f).OrderBy(v => v).ElementAt(border.Count / 2);
            var bg = new Color(Median(c => c.r), Median(c => c.g), Median(c => c.b), 1f);

            var dst = new Img(src.W, src.H);
            for (int i = 0; i < src.P.Length; i++)
            {
                var c = src.P[i];
                float d = Mathf.Max(Mathf.Abs(c.r - bg.r), Mathf.Abs(c.g - bg.g), Mathf.Abs(c.b - bg.b));
                float a = Mathf.Clamp01((d - KeyInner) / (KeyOuter - KeyInner));
                a *= c.a; // a picture that already has see-through parts (the daily reward window's hole) keeps them
                if (a <= 0.02f) { dst.P[i] = new Color(0f, 0f, 0f, 0f); continue; }

                if (a < 1f)
                {
                    // Remove the background's share from blended edge pixels.
                    c.r = Mathf.Clamp01((c.r - (1f - a) * bg.r) / a);
                    c.g = Mathf.Clamp01((c.g - (1f - a) * bg.g) / a);
                    c.b = Mathf.Clamp01((c.b - (1f - a) * bg.b) / a);
                }

                dst.P[i] = new Color(c.r, c.g, c.b, a);
            }

            if (!fixFringe) return dst;

            // Magenta fringe on pixels touching the background: pull red/blue down to green (keeps real pinks inside).
            var copy = (Color[])dst.P.Clone();
            for (int y = 1; y < dst.H - 1; y++)
            for (int x = 1; x < dst.W - 1; x++)
            {
                var c = copy[y * dst.W + x];
                if (c.a <= 0f) continue;
                bool edge = c.a < 1f;
                for (int oy = -2; oy <= 2 && !edge; oy++)
                for (int ox = -2; ox <= 2 && !edge; ox++)
                {
                    int nx = Mathf.Clamp(x + ox, 0, dst.W - 1), ny = Mathf.Clamp(y + oy, 0, dst.H - 1);
                    edge = copy[ny * dst.W + nx].a < 0.5f;
                }

                if (!edge) continue;
                float excess = Mathf.Min(c.r, c.b) - c.g;
                if (excess <= 0.04f) continue;
                c.r -= excess * 0.85f;
                c.b -= excess * 0.85f;
                dst[x, y] = c;
            }

            return dst;
        }

        /// <summary>
        /// Removes the plain background that touches the picture's edge (4-connected flood fill from the border over pixels close to the
        /// background colour), with a soft one-or-two pixel edge. Colour pixels and white pixels enclosed by the art are kept.
        /// </summary>
        private static Img KeyBackgroundFromEdge(Img src)
        {
            var bg = new Color(1f, 1f, 1f, 1f);
            var dst = new Img(src.W, src.H);
            for (int i = 0; i < src.P.Length; i++) dst.P[i] = new Color(src.P[i].r, src.P[i].g, src.P[i].b, 1f);

            float Dist(Color c) => Mathf.Max(Mathf.Abs(c.r - bg.r), Mathf.Abs(c.g - bg.g), Mathf.Abs(c.b - bg.b));
            var outside = new bool[dst.P.Length];
            var stack = new Stack<int>();
            void Seed(int x, int y)
            {
                int i = y * dst.W + x;
                if (outside[i] || Dist(dst.P[i]) > KeyInner) return;
                outside[i] = true;
                stack.Push(i);
            }

            for (int x = 0; x < dst.W; x++) { Seed(x, 0); Seed(x, dst.H - 1); }
            for (int y = 0; y < dst.H; y++) { Seed(0, y); Seed(dst.W - 1, y); }
            while (stack.Count > 0)
            {
                int p = stack.Pop();
                int x = p % dst.W, y = p / dst.W;
                if (x > 0) Seed(x - 1, y);
                if (x < dst.W - 1) Seed(x + 1, y);
                if (y > 0) Seed(x, y - 1);
                if (y < dst.H - 1) Seed(x, y + 1);
            }

            var result = new Img(dst.W, dst.H);
            for (int y = 0; y < dst.H; y++)
            for (int x = 0; x < dst.W; x++)
            {
                int i = y * dst.W + x;
                if (outside[i]) continue; // stays clear
                var c = dst.P[i];
                bool nearOutside = false;
                for (int oy = -2; oy <= 2 && !nearOutside; oy++)
                for (int ox = -2; ox <= 2 && !nearOutside; ox++)
                {
                    int nx = x + ox, ny = y + oy;
                    nearOutside = nx >= 0 && ny >= 0 && nx < dst.W && ny < dst.H && outside[ny * dst.W + nx];
                }

                float a = nearOutside ? Mathf.Clamp01((Dist(c) - KeyInner) / (KeyOuter - KeyInner)) : 1f;
                if (a <= 0.02f) continue;
                if (a < 1f)
                {
                    c.r = Mathf.Clamp01((c.r - (1f - a) * bg.r) / a);
                    c.g = Mathf.Clamp01((c.g - (1f - a) * bg.g) / a);
                    c.b = Mathf.Clamp01((c.b - (1f - a) * bg.b) / a);
                }

                result.P[i] = new Color(c.r, c.g, c.b, a);
            }

            return result;
        }

        /// <summary>Clears every opaque region except the biggest one (4-connected, alpha &gt;= 0.5 seeds).</summary>
        private static void KeepLargestShape(Img img)
        {
            var label = new int[img.P.Length];
            var sizes = new List<int> { 0 };
            var stack = new Stack<int>();
            for (int i = 0; i < img.P.Length; i++)
            {
                if (label[i] != 0 || img.P[i].a < 0.5f) continue;
                int id = sizes.Count, count = 0;
                label[i] = id;
                stack.Push(i);
                while (stack.Count > 0)
                {
                    int p = stack.Pop();
                    count++;
                    int x = p % img.W, y = p / img.W;
                    void Visit(int q)
                    {
                        if (label[q] != 0 || img.P[q].a < 0.5f) return;
                        label[q] = id;
                        stack.Push(q);
                    }

                    if (x > 0) Visit(p - 1);
                    if (x < img.W - 1) Visit(p + 1);
                    if (y > 0) Visit(p - img.W);
                    if (y < img.H - 1) Visit(p + img.W);
                }

                sizes.Add(count);
            }

            int best = 0;
            for (int k = 1; k < sizes.Count; k++)
                if (sizes[k] > sizes[best]) best = k;

            // Keep the biggest shape plus its soft edge (semi-transparent pixels next to it).
            for (int y = 0; y < img.H; y++)
            for (int x = 0; x < img.W; x++)
            {
                int i = y * img.W + x;
                if (label[i] == best) continue;
                if (label[i] == 0)
                {
                    bool nearBest = false;
                    for (int oy = -2; oy <= 2 && !nearBest; oy++)
                    for (int ox = -2; ox <= 2 && !nearBest; ox++)
                    {
                        int nx = x + ox, ny = y + oy;
                        nearBest = nx >= 0 && ny >= 0 && nx < img.W && ny < img.H && label[ny * img.W + nx] == best;
                    }

                    if (nearBest) continue;
                }

                img.P[i] = new Color(0f, 0f, 0f, 0f);
            }
        }

        /// <summary>Bounding box of the object, ignoring stray specks (rows/columns need a few opaque pixels).</summary>
        private static bool FindBounds(Img img, out int minX, out int maxX, out int minY, out int maxY)
        {
            const int minCount = 3;
            var rows = new int[img.H];
            var cols = new int[img.W];
            for (int y = 0; y < img.H; y++)
            for (int x = 0; x < img.W; x++)
            {
                if (img[x, y].a < 0.5f) continue;
                rows[y]++;
                cols[x]++;
            }

            minY = Array.FindIndex(rows, r => r >= minCount);
            maxY = Array.FindLastIndex(rows, r => r >= minCount);
            minX = Array.FindIndex(cols, c => c >= minCount);
            maxX = Array.FindLastIndex(cols, c => c >= minCount);
            return minX >= 0 && minY >= 0;
        }

        /// <summary>A picture this many times wider than its spec counts as a large picture put in the Art folder directly.</summary>
        public const float DroppedSizeFactor = 1.5f;

        /// <summary>
        /// v0.40.2: a building (or flat object) picture put straight into the Art folder at a large size, not through this
        /// importer, is fitted by its import settings instead of being rewritten: <paramref name="pixelsPerUnit"/> makes the
        /// footprint as wide as <see cref="Process"/> would (lower walls for buildings, ignoring faint background haze), and
        /// <paramref name="pivot"/> puts the footprint's bottom corner under the building. False when the file is not a
        /// known building picture or is already about the right size.
        /// </summary>
        /// <param name="pixels">Bottom row first, as <c>Texture2D.GetPixels32</c> returns them.</param>
        public static bool TryMeasureDropped(string assetPath, Color32[] pixels, int w, int h, out float pixelsPerUnit, out Vector2 pivot)
        {
            pixelsPerUnit = ArtConventions.PixelsPerUnit;
            pivot = new Vector2(0.5f, 0f);
            var spec = FindSpec(assetPath);
            if (spec == null || (spec.Kind != Kind.Building && spec.Kind != Kind.Flat)) return false;
            if (w <= spec.Width * DroppedSizeFactor || pixels == null || pixels.Length != w * h) return false;

            var img = new Img(w, h);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                img[x, y] = pixels[y * w + x];
            if (!FindBounds(img, out int minX, out int maxX, out int minY, out int maxY)) return false;

            int left = minX, right = maxX;
            if (spec.Kind == Kind.Building) MeasureBase(img, minY, maxY, out left, out right);
            if (right <= left) return false;
            float baseWidth = right - left + 1;
            pixelsPerUnit = baseWidth / (spec.Width / ArtConventions.PixelsPerUnit);
            float cornerShare = spec.FootprintY / (float)(spec.FootprintX + spec.FootprintY);
            float cornerX = left + baseWidth * cornerShare;
            pivot = new Vector2(cornerX / w, minY / (float)h);
            if (spec.NudgeCells != Vector2.zero)
            {
                var world = spec.NudgeCells.x * new Vector2(0.5f, 0.25f) + spec.NudgeCells.y * new Vector2(-0.5f, 0.25f);
                pivot -= new Vector2(world.x * pixelsPerUnit / w, world.y * pixelsPerUnit / h);
            }

            ApplyVisualScale(spec, h, ref pixelsPerUnit, ref pivot);
            return true;
        }

        /// <summary>
        /// v0.41.1: the normal settings of a building picture that is about the importer's size (128 px per cell, the
        /// footprint's bottom corner as <see cref="Process"/> places it). Used to undo a fit left over from a large
        /// picture that was later replaced by a normal one. False when the file is not a known building picture.
        /// </summary>
        public static bool TryStandardSettings(string assetPath, int w, int h, out float pixelsPerUnit, out Vector2 pivot)
        {
            pixelsPerUnit = ArtConventions.PixelsPerUnit;
            pivot = new Vector2(0.5f, 0f);
            var spec = FindSpec(assetPath);
            if (spec == null || (spec.Kind != Kind.Building && spec.Kind != Kind.Flat) || w <= 0 || h <= 0) return false;
            float cornerShare = spec.FootprintY / (float)(spec.FootprintX + spec.FootprintY);
            pivot = new Vector2(0.5f + spec.Width * (cornerShare - 0.5f) / w, 0f);
            if (spec.NudgeCells != Vector2.zero)
            {
                var world = spec.NudgeCells.x * new Vector2(0.5f, 0.25f) + spec.NudgeCells.y * new Vector2(-0.5f, 0.25f);
                pivot -= new Vector2(world.x * pixelsPerUnit / w, world.y * pixelsPerUnit / h);
            }

            ApplyVisualScale(spec, h, ref pixelsPerUnit, ref pivot);
            return true;
        }

        /// <summary>The import spec whose target is this asset (its <c>_r</c> rotated picture too), or null.</summary>
        private static Spec FindSpec(string assetPath)
        {
            string path = assetPath.Replace('\\', '/');
            foreach (var s in Specs)
            {
                if (string.Equals(s.Target, path, StringComparison.OrdinalIgnoreCase)) return s;
                if (s.Kind == Kind.Building && string.Equals(s.Target.Replace(".png", "_r.png"), path, StringComparison.OrdinalIgnoreCase))
                    return s.Rotated();
            }

            return null;
        }

        /// <summary>
        /// Footprint corners of a building: the widest point of its lower 40% (walls stand on the footprint; the roof
        /// higher up may overhang and must not count).
        /// </summary>
        private static void MeasureBase(Img img, int minY, int maxY, out int left, out int right)
        {
            int top = minY + Mathf.RoundToInt((maxY - minY) * 0.4f);
            left = int.MaxValue;
            right = int.MinValue;
            for (int y = minY; y <= top; y++)
            {
                int l = -1, r = -1, count = 0;
                for (int x = 0; x < img.W; x++)
                {
                    if (img[x, y].a < 0.5f) continue;
                    if (l < 0) l = x;
                    r = x;
                    count++;
                }

                if (count < 3) continue;
                left = Mathf.Min(left, l);
                right = Mathf.Max(right, r);
            }
        }

        /// <summary>Area-averaging resample of a source rectangle (premultiplied, so edges don't darken).</summary>
        private static Img Resample(Img src, float sx, float sy, float sw, float sh, int ow, int oh)
        {
            // Horizontal pass: src.H rows x ow columns.
            var tmp = new Color[ow * src.H];
            float stepX = sw / ow;
            for (int y = 0; y < src.H; y++)
            for (int ox = 0; ox < ow; ox++)
                tmp[y * ow + ox] = Integrate(sx + ox * stepX, stepX, x => Premul(src, x, y));

            var dst = new Img(ow, oh);
            float stepY = sh / oh;
            for (int oy = 0; oy < oh; oy++)
            for (int ox = 0; ox < ow; ox++)
            {
                var c = Integrate(sy + oy * stepY, stepY, y => y >= 0 && y < src.H ? tmp[y * ow + ox] : Color.clear);
                dst[ox, oy] = c.a > 0.0001f ? new Color(c.r / c.a, c.g / c.a, c.b / c.a, Mathf.Clamp01(c.a)) : Color.clear;
            }

            return dst;
        }

        private static Color Premul(Img img, int x, int y)
        {
            if (x < 0 || x >= img.W) return Color.clear;
            var c = img[x, y];
            return new Color(c.r * c.a, c.g * c.a, c.b * c.a, c.a);
        }

        /// <summary>Average of sample(i) over the continuous interval [start, start + length) with fractional end pixels.</summary>
        private static Color Integrate(float start, float length, Func<int, Color> sample)
        {
            if (length <= 1f)
            {
                // Upscaling or 1:1: bilinear between the two nearest pixels.
                float center = start + length * 0.5f - 0.5f;
                int i0 = Mathf.FloorToInt(center);
                float t = center - i0;
                return Color.Lerp(sample(i0), sample(i0 + 1), t);
            }

            float end = start + length;
            var sum = Color.clear;
            for (int i = Mathf.FloorToInt(start); i < Mathf.CeilToInt(end); i++)
            {
                float w = Mathf.Min(end, i + 1) - Mathf.Max(start, i);
                if (w > 0f) sum += sample(i) * w;
            }

            return sum / length;
        }

        /// <summary>Square, tileable top-down texture -> isometric diamond (width x width/2), slightly oversized to avoid seams.</summary>
        /// <summary>Fraction of a cell's width the railway bed (gravel + sleepers) should cover.</summary>
        private const float RailBandShare = 0.85f;

        private static Img MakeRailTile(Img src, int width)
        {
            // 1) Track direction = principal axis of the opaque pixels.
            double sx = 0, sy = 0, n = 0;
            for (int y = 0; y < src.H; y += 2)
            for (int x = 0; x < src.W; x += 2)
                if (src[x, y].a > 0.5f) { sx += x; sy += y; n++; }
            if (n < 10) throw new InvalidOperationException("rail: no track found on the background");
            double mx = sx / n, my = sy / n, cxx = 0, cyy = 0, cxy = 0;
            for (int y = 0; y < src.H; y += 2)
            for (int x = 0; x < src.W; x += 2)
            {
                if (src[x, y].a <= 0.5f) continue;
                double dx = x - mx, dy = y - my;
                cxx += dx * dx; cyy += dy * dy; cxy += dx * dy;
            }

            double angle = 0.5 * Math.Atan2(2 * cxy, cxx - cyy);
            var along = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));
            if (along.x > 0f) along = -along; // grid +Y on screen = up-left (texture rows go up)

            // A track drawn straight up or sideways (top-down, with two rails and loose sleepers) is mapped onto the diamond as it is:
            // its "across" axis is the true perpendicular. A track already drawn along an isometric diagonal uses the mirror image
            // of its direction as the other isometric axis.
            bool topDown = Mathf.Abs(along.x) < 0.25f || Mathf.Abs(along.y) < 0.25f;
            var across = topDown ? new Vector2(-along.y, along.x) : new Vector2(-along.x, along.y);
            var centre = new Vector2((float)mx, (float)my);

            // 2) Width of the track bed along the "across" axis. Rails and sleepers leave gaps, so look past them and take the widest row.
            float gapTolerance = Mathf.Max(6f, Mathf.Min(src.W, src.H) * 0.15f);
            float Extent(Vector2 from, Vector2 dir)
            {
                int gap = 0;
                float last = 0f;
                for (float t = 0; t < src.W; t += 1f)
                {
                    var p = from + dir * t;
                    int x = Mathf.RoundToInt(p.x), y = Mathf.RoundToInt(p.y);
                    if (x < 0 || y < 0 || x >= src.W || y >= src.H) break;
                    if (src[x, y].a > 0.5f) { last = t; gap = 0; }
                    else if (++gap > gapTolerance) break;
                }

                return last;
            }

            float plus = Extent(centre, across), minus = Extent(centre, -across);
            for (float off = -Mathf.Min(src.W, src.H) * 0.45f; off <= Mathf.Min(src.W, src.H) * 0.45f; off += 6f)
            {
                var from = centre + along * off;
                plus = Mathf.Max(plus, Extent(from, across));
                minus = Mathf.Max(minus, Extent(from, -across));
            }

            centre += across * ((plus - minus) * 0.5f);
            float cell = (plus + minus) / RailBandShare;

            // 3) Sleeper period along the track (autocorrelation of brightness on a line off the centre), so one tile
            //    holds a whole number of sleepers and neighbouring tiles join seamlessly.
            var offset = across * ((plus + minus) * 0.12f);
            float span = cell * 2.5f;
            int samples = Mathf.Max(64, (int)span);
            var lum = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                var p = centre + offset + along * (i - samples * 0.5f);
                int x = Mathf.Clamp(Mathf.RoundToInt(p.x), 0, src.W - 1), y = Mathf.Clamp(Mathf.RoundToInt(p.y), 0, src.H - 1);
                var c = src[x, y];
                lum[i] = c.a > 0.5f ? c.r * 0.3f + c.g * 0.59f + c.b * 0.11f : 0f;
            }

            float mean = 0f;
            foreach (var v in lum) mean += v;
            mean /= samples;
            int bestLag = 0;
            float best = float.MinValue;
            for (int lag = Mathf.Max(8, (int)(cell * 0.1f)); lag < cell * 0.6f && lag < samples / 2; lag++)
            {
                float s = 0f;
                for (int i = 0; i + lag < samples; i++) s += (lum[i] - mean) * (lum[i + lag] - mean);
                s /= samples - lag;
                if (s > best) { best = s; bestLag = lag; }
            }

            float alongLength = bestLag > 0 ? Mathf.Max(1, Mathf.Round(cell / bestLag)) * bestLag : cell;

            // Slide the cut along the track so the tile's two ends fall in the gap between two sleepers (no sliver of a sleeper at the
            // edge). Both ends have the same phase because the segment is a whole number of sleepers long.
            if (bestLag > 0)
            {
                int half = samples / 2, window = Mathf.Max(2, bestLag / 6), bestShift = 0;
                float bestScore = float.MaxValue;
                for (int shift = 0; shift < bestLag; shift++)
                {
                    float score = 0f;
                    int index = half - (int)(alongLength * 0.5f) + shift;
                    for (int w = -window; w <= window; w++)
                    {
                        int k = index + w;
                        if (k >= 0 && k < samples && lum[k] > 0f) score += 1f;
                    }

                    if (score < bestScore) { bestScore = score; bestShift = shift; }
                }

                centre += along * bestShift;
            }

            // 4) Sample the diamond: tile pixel → grid (gx across, gy along) → source point.
            int height = width / 2;
            var tile = new Img(width, height);
            const int ss = 3;
            float halfW = width * 0.5f, halfH = height * 0.5f;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var sum = Color.clear;
                int inside = 0;
                for (int sy2 = 0; sy2 < ss; sy2++)
                for (int sx2 = 0; sx2 < ss; sx2++)
                {
                    float dx = (x + (sx2 + 0.5f) / ss - halfW) / halfW, dy = (y + (sy2 + 0.5f) / ss - halfH) / halfH;
                    if (Mathf.Abs(dx) + Mathf.Abs(dy) > 1f + 1.5f / halfW) continue;
                    float gx = (dx + dy) * 0.5f, gy = (dy - dx) * 0.5f;
                    var p = centre + across * (gx * cell) + along * (gy * alongLength);
                    sum += Bilinear(src, p.x, p.y);
                    inside++;
                }

                if (inside == 0) continue;
                var c = sum / (ss * ss);
                tile[x, y] = c.a > 0.001f ? new Color(c.r / c.a, c.g / c.a, c.b / c.a, c.a) : Color.clear;
            }

            // 5) Magenta fringe: the background key leaves a purple tint on soft edges and in the pink drop shadow. Pull the tint out
            //    (a pixel more red and blue than green loses the excess) and drop the faintest pixels.
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var c = tile[x, y];
                if (c.a < 0.35f) { tile[x, y] = Color.clear; continue; }
                float tint = Mathf.Min(c.r, c.b) - c.g;
                if (tint > 0f) tile[x, y] = new Color(c.r - tint, c.g, c.b - tint, c.a);
            }

            Debug.Log($"[AiArt] rail: direction {along}, bed {plus + minus:0} px, cell {cell:0} px, sleeper period {bestLag} px, segment {alongLength:0} px");
            return tile;
        }

        /// <summary>Premultiplied bilinear sample (transparent outside the image).</summary>
        private static Color Bilinear(Img img, float fx, float fy)
        {
            fx -= 0.5f;
            fy -= 0.5f;
            int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
            float tx = fx - x0, ty = fy - y0;
            Color P(int x, int y) => Premul(img, x, Mathf.Clamp(y, 0, img.H - 1)) * (y < 0 || y >= img.H ? 0f : 1f);
            return Color.Lerp(Color.Lerp(P(x0, y0), P(x0 + 1, y0), tx), Color.Lerp(P(x0, y0 + 1), P(x0 + 1, y0 + 1), tx), ty);
        }

        private static Img MakeIsoTile(Img src, int width, float zoom = 1f)
        {
            int height = width / 2;
            zoom = Mathf.Clamp(zoom, 0.05f, 1f);
            int prescale = Mathf.Min(1024, Mathf.RoundToInt(256 / zoom)); // keep detail when zoomed in
            var small = Resample(src, 0, 0, src.W, src.H, prescale, prescale);
            var tile = new Img(width, height);
            const int ss = 4; // supersamples per axis
            float halfW = width * 0.5f, halfH = height * 0.5f;
            float grow = 1f + 1.5f / halfW; // ~1.5 px overlap with neighbouring tiles

            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var sum = Color.clear;
                int inside = 0;
                for (int sy = 0; sy < ss; sy++)
                for (int sx = 0; sx < ss; sx++)
                {
                    float dx = (x + (sx + 0.5f) / ss) - halfW;
                    float dy = (y + (sy + 0.5f) / ss) - halfH;
                    if (Mathf.Abs(dx) / halfW + Mathf.Abs(dy) / halfH > grow) continue;
                    float a = 0.5f + (dx / halfW + dy / halfH) * 0.5f;
                    float b = 0.5f + (dy / halfH - dx / halfW) * 0.5f;
                    sum += zoom >= 1f ? SampleWrap(small, a, b) : SampleZoomed(small, a, b, zoom);
                    inside++;
                }

                if (inside == 0) continue;
                var c = sum / inside;
                tile[x, y] = new Color(c.r, c.g, c.b, inside / (float)(ss * ss));
            }

            return tile;
        }

        /// <summary>
        /// Samples a <paramref name="zoom"/>-sized part of a seamless texture for one tile. Near the tile's far edges it
        /// cross-fades towards the texture just before the part's start, so the far edge matches the near edge of the
        /// next tile (no seam), whatever the texture.
        /// </summary>
        private static Color SampleZoomed(Img img, float a, float b, float zoom)
        {
            const float blend = 0.25f;
            float wa = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f - blend, 1f, a));
            float wb = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f - blend, 1f, b));
            var c00 = SampleWrap(img, a * zoom, b * zoom);
            var c10 = SampleWrap(img, (a - 1f) * zoom, b * zoom);
            var c01 = SampleWrap(img, a * zoom, (b - 1f) * zoom);
            var c11 = SampleWrap(img, (a - 1f) * zoom, (b - 1f) * zoom);
            return Color.Lerp(Color.Lerp(c00, c10, wa), Color.Lerp(c01, c11, wa), wb);
        }

        private static Color SampleWrap(Img img, float u, float v)
        {
            float fx = u * img.W - 0.5f, fy = v * img.H - 0.5f;
            int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
            float tx = fx - x0, ty = fy - y0;
            Color P(int x, int y) => img[((x % img.W) + img.W) % img.W, ((y % img.H) + img.H) % img.H];
            return Color.Lerp(Color.Lerp(P(x0, y0), P(x0 + 1, y0), tx), Color.Lerp(P(x0, y0 + 1), P(x0 + 1, y0 + 1), tx), ty);
        }

        // ------------------------------------------------------------------ IO

        private static string FindSource(string folder, string name)
        {
            foreach (var ext in new[] { ".png", ".jpg", ".jpeg", ".webp" })
            {
                var path = Path.Combine(folder, name + ext);
                if (File.Exists(path)) return path;
            }

            return null;
        }

        private static Img MirrorLeftRight(Img src)
        {
            var dst = new Img(src.W, src.H);
            for (int y = 0; y < src.H; y++)
            for (int x = 0; x < src.W; x++)
                dst[src.W - 1 - x, y] = src[x, y];
            return dst;
        }

        private static Img Load(string path)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(File.ReadAllBytes(path))) throw new InvalidOperationException($"Can't read image {path}");
            var img = new Img(tex.width, tex.height);
            var pixels = tex.GetPixels();
            Array.Copy(pixels, img.P, pixels.Length);
            UnityEngine.Object.DestroyImmediate(tex);
            return img;
        }

        private static void WritePng(Img img, string assetPath)
        {
            var tex = new Texture2D(img.W, img.H, TextureFormat.RGBA32, false);
            tex.SetPixels(img.P);
            tex.Apply();
            PlaceholderArtGenerator.EnsureFolder(Path.GetDirectoryName(assetPath).Replace('\\', '/'));
            File.WriteAllBytes(Path.Combine(Directory.GetCurrentDirectory(), assetPath), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
        }

        private static void ConfigureImporter(Spec spec)
        {
            bool centred = spec.Kind == Kind.Tile || spec.Kind == Kind.Icon || spec.Kind == Kind.Ui;
            var pivot = centred ? new Vector2(0.5f, 0.5f) : spec.Pivot;
            var mesh = spec.Kind == Kind.Building ? SpriteMeshType.Tight : SpriteMeshType.FullRect;
            PlaceholderArtGenerator.ConfigureSpriteImporter(spec.Target, pivot, mesh, ArtConventions.PixelsPerUnit * spec.Detail);
        }
    }
}
