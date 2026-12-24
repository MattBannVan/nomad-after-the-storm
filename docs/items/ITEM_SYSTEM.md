# AFTERFALL item system

How AFTERFALL builds a large item catalogue (food, tools, clothing, bags, books, materials and the rest)
from a reference census, how items are described, how they behave at runtime, and how completeness is
measured. Counts and progress are in [ITEM_COVERAGE_REPORT.md](ITEM_COVERAGE_REPORT.md); the reference
inventory is in [REFERENCE_CENSUS.md](REFERENCE_CENSUS.md).

## Reference and licensing stance

The breadth target is the item universe of a well-known survival game (stable build 42.22.2), used as a
**checklist of real-world object kinds**, not as a source of content.

- The census (`tools/item-census/census.py`) reads the locally installed game's scripts for personal
  reference only. The committed census files (`REFERENCE_ITEMS.csv`, `REFERENCE_VARIANTS.csv`,
  `REFERENCE_CENSUS.md`) hold **reference ids, counts and our own classification** (family, concept,
  variant axes, which systems an id touches). They hold no display names, descriptions, stat values,
  recipes, loot weights or art. Full property dumps and names stay in `tools/item-census/out/`, which is
  ignored by Git.
- Every AFTERFALL item is our own: its id, name, wording, values, recipe and loot placement are chosen
  for AFTERFALL from real-world plausibility and AFTERFALL's balance, and its model and icon are generated
  by AFTERFALL's own code (art is code: see "Art" below). No artwork, texture, mesh, icon, sound, text,
  fictional brand or code from the reference game is used. Brand-like reference ids map to generic
  objects (a fictional soda brand becomes "Soda").
- The `Reference` field of an item lists the reference ids it covers: provenance for coverage counting,
  never shown to players.
- Weapons are game objects with game statistics. Nothing in the catalogue describes how to make or
  modify a real weapon; firearm and explosive families are abstracted (parts, ammunition boxes,
  condition) and carry no assembly or manufacturing steps.

## Taxonomy

`ItemDefinition.Family` is one of `ItemFamilies.All`: household, food, drink, cookware, tool,
melee_weapon, clothing, armor, accessory, bag, medical, firearm, weapon_part, ammunition, explosive,
farming, animal_product, fishing_hunting, camping, light_fire, vehicle_part, construction_material,
industrial_material, electronics, literature, security, furniture, salvage, resource.
`Subcategory` refines it (fruit, saw, torso_outer, ...). `Rarity` (common, uncommon, rare, very_rare)
scales loot weights. The original 41 items keep their ids and `ItemCategory`; the catalogue adds
families on top, so saves, recipes and the economy are unchanged.

The census assigns every reference id a family, a subfamily and a **concept** (a variant group: the
same object in other colours, patterns, sizes or states). AFTERFALL defines one item per concept where
the variants only differ in looks, and separate items where they differ in use.

## Capabilities

An item is described by optional capability blocks; systems act on the blocks an item has, never on
its id.

| Block | Type | What it enables | Rules |
|---|---|---|---|
| `consumable` | `ConsumableEffect` | instant effect when used (bandage, medkit; the original food) | `SurvivalRules.Apply` |
| `food` | `FoodStats` | eating, spoiling, cooking, food poisoning; a sealed tin needs a tin opener or a knife; a dish keeps its pot, pan or bowl (see "The kitchen") | `FoodRules` |
| `fluid` | `FluidContainerStats` | holding a fluid; fill, pour, drink, empty, boil | `FluidRules` |
| `wear` | `WearableStats` | worn in an equipment slot (`EquipSlot`: head, face, eyes, ears, neck, torso layers, vest, hands, arm and leg guards, legs, feet, back, belt, finger, wrist, underwear): insulation, wind and rain, scratch and bite protection | `WearRules`: one item per slot in the survivor's worn inventory (saved, dropped on death); felt temperature and protection from infected hits |
| `container` | `ContainerStats` | a bag or case with its own slots and weight limit | `BagRules`: put in, take out, empty; contents live in `ItemState.Contents` (saved and dropped with the bag) and weigh less by the bag's `weightReduction` while carried; never a bag that is not empty inside another |
| `salvage` | `ItemAmount[]` | breaking the item down into base materials (cloth, scrap metal, wire, boards, parts) | `SalvageRules.BreakDown`: all or nothing, never a bag or vessel that is not empty |
| `readable` | `ReadableStats` | reading time, subject, technology and recipes taught | `ReadingRules`: reading takes its game minutes standing still (moving, driving or a hit puts it down; saved mid-read), relaxes (stamina), is remembered as `ReadItem` technology progress, and a manual teaches its technology when the prerequisites are known. Recipes taught are not used yet |
| `tool` | `ToolStats` | gathering, actions (`Can("saw")`), melee: damage, swing style, knockback, critical hits | `HarvestRules`, combat, `ToolActions` (the tools a recipe needs), `SharpenRules` (edged tools) |
| `firearm` | `FirearmStats` | a firearm: the rounds it takes, its magazine or its own capacity, damage, range, accuracy, pellets, how far it is heard, cooldown, reload time, jam chance, accessory slots | `FirearmRules` + `GameSession.Fire/Reload/Unload/Attach/Detach` (see "Firearms" below) |
| `magazine` | `MagazineStats` | a detachable magazine: the rounds it takes and how many | `FirearmRules.LoadMagazine`, swapped in by `Reload` |
| `attachment` | `AttachmentStats` | a firearm accessory: its slot (optic, rail, barrel, stock, sling), the kinds it fits, range, accuracy, cooldown and reload changes, a weapon light | `FirearmRules.Fits/Attach/Detach/Stats` |
| `light` | `LightStats` | a carried light: radius, hours of battery or fuel, power (battery, fuel, flame), refill item, needs a flame to light, burns away | `LightRules` (see "Lights and fire" below) |
| `fireStarter` | `FireStarterStats` | matches, lighters, a blowtorch: uses, reliability, refill item | `FireStartRules`, `GameSession.LightFire` |
| `seed` | `SeedStats` | sowing: the crop it grows, growing time, yield, seeds returned, whether it is reaped (grain), its growing form (leafy, grain, tall, vine, flower) | `FarmingSystem.Plan/Plant/Harvest` (see "Farming" below) |
| `garden` | `GardenStats` | treating a plot: fertiliser (faster growth), mulch (the soil dries at half the pace) or a crop spray, insect repellent or rat poison (one more at the harvest), its uses, what is left when it is used up | `FarmingSystem.Treat` |
| `comfort` | `ComfortStats` | a comfort for a settlement: games, hygiene, sport, decor, tableware, toys, curios or writing | `MoraleRules`: while one is in the settlement's storage, colonists' morale rises by its kind's points, each kind once (see "Comforts" below) |
| `tackle` | `TackleStats` | fishing tackle: a rod or a net (cast from the water's edge), a hook or a lure (a rod's line), a float, bait; the chance each adds to a cast and how often a hook or lure is lost | `FishingRules` (see "The outdoors" below) |
| `trap` | `TrapStats` | a trap: what it catches, the mean game hours to a catch when baited, the structure it becomes when set | `TrapRules`, `TrapSystem` |
| `camp` | `CampStats` | a sleeping bag or a tent: the structure it becomes when laid out or pitched, the morale a colonist sleeping in it gets | `CampRules`, `ConstructionService.PlaceFromItem/PackUp` |
| `animal` | `AnimalSupplyStats` | an animal supply: feed (its servings), a water dish, a leash or something an animal wears (a bow tie) | `LivestockRules` (see "Livestock" below) |
| `art` | `ItemArt` | the shape archetype and parameters of its model and icon | item model kit |
| `loot` | `ItemLoot[]` | where it turns up: loot context (a loot table id), weight, amount | catalogue loot pass |

`CatalogValidator` (called by `ContentValidator`) enforces the rules: vessels, wearables and bags never
stack; values stay in range; returned items, fluids, technologies, recipes and loot contexts exist.

## Item state

`ItemStack.State` is an immutable `ItemState` (null for a plain item):

- `Created`: game hour it was made or found (`ItemClock.Now`, which follows the game clock). Perishable
  food is dated when it first lands in an inventory.
- `Cook`: raw, cooked or burnt.
- `Fluid`, `FluidMl`: the fluid held (`fluids.json`) and how much. Volumes are conserved by pouring.
- `Wet`, `Dirt`: 0..1 for clothing.
- `Contents`: a bag's slots, positions kept; a bag may hold a bag, but not deeper.
- `Name`, `Repairs`.
- `Rounds`, `Magazine`, `Jammed`, `Parts`: a firearm's rounds (in it, or in the magazine inserted), the
  magazine inserted, whether it is jammed, and the accessories fitted; a magazine's rounds.
- `Spent` (0..1 of a light's battery or fuel, of a fire starter's uses, of electric shears' batteries or of a feed
  bag's servings) and `On` (a light switched on).

Stacks merge only when `ItemState.StackKey` matches (everything but the creation time). Merged food takes
the quantity-weighted average age. `Inventory.SpaceFor(id, state)` and `CanFitStacks` count only stacks
that would merge, so transfers and reserved deliveries fail cleanly instead of overflowing.

Food goes stale after `FreshHours` and rotten after `RottenHours` (default twice that). Stale food
nourishes less; rotten food hurts and is likely to make the eater sick. Raw meat, fish and eggs
(`UnsafeRaw`) and untreated water can cause food poisoning: `SurvivalState.Sickness` drains health for
a few game hours. Cooking at a lit campfire or stove (`ItemUseService.Cook`) makes food safe, more
filling and warming.

## Saves

`SlotDto.State` (`ItemStateDto`) stores the state with every field optional. Plain items write exactly
what they wrote before, and older saves load with no state. Unknown fluids and unknown items inside bags
are dropped with a warning, like unknown items elsewhere (`WorldStateMapper.FromDto`). So are an unknown
magazine (with its rounds) and unknown accessories on a firearm; a firearm from an older save loads empty.

## Firearms

Abstract game rules, not real-world gunsmithing: no manufacturing, assembly or modification instructions,
no real makes. A firearm (`FirearmRules`):

- is loaded with `Reload` (R, or the item's Reload button): a jam is cleared first; a weapon that takes
  magazines puts in the fullest magazine carried (the one inside goes back to the backpack), or tops up
  the one inside from loose rounds, or fills an empty magazine and puts it in; a weapon with its own
  capacity (revolvers, shotguns, bolt and lever rifles) takes loose rounds. `Reload(..., checkOnly)` says
  whether it would do something before the hands start the motion. `Unload` takes the magazine out whole,
  or the rounds out loose: no round is ever lost or made.
- fires (`GameSession.Fire`, at the contact moment of `BodyAction.Shoot`): uses one round, wears the weapon
  by one point, and is heard `Noise` metres away (`EmitNoise`, "gunshot"), which brings the infected to
  look. The presentation passes the infected along the crosshair, nearest first and not behind a wall; up to
  `Pellets` of them are hit, each with `HitChance` (accuracy, falling off with distance, nothing past twice
  the range) for `DamageAt` (60 % beyond its range).
- jams by `JamChance`: the weapon's own plus up to 25 % more as it wears out (squared). A jammed weapon
  does not fire until reloaded; the round stays in it.
- takes one accessory per slot that it has, of a kind it fits: optics, rails (a weapon light lights the
  way while the weapon is held), barrels (shotgun chokes), stocks and slings. `Stats` applies them.
- with no rounds it is still the club its `tool` block describes.

## Lights and fire

`LightRules`: a light is switched on and off (the light key L switches the one that is on off, or the held
light, or the first one carried, on); a flame light (candle, torch, oil or propane lantern) is lit with a
flame: a fire starter's use, or another flame light already burning. While on, it drains its `Hours` over
game time (`PlayerSystem` ticks it in the survivor's inventory); when spent it goes out, or burns away
(candles, torches). A battery or fuel light is refilled with its refill item (`Refill`). The brightest
light on, or the weapon light on the held firearm, gives `GameSession.LightRadius`: the presentation shows
it (`CarriedLight`), and the infected see a lit survivor at night as if by day.

`FireStartRules`: each strike uses one of a starter's uses whether or not it catches; rain on an exposed
spot lowers the chance by up to 60 %. An empty box of matches is thrown away; an empty lighter is kept and
refilled. Fires are lit, not switched on: a campfire is built laid but unlit, `GameSession.LightFire`
(crouching at it, `BodyAction.Kindle`) lights it with a flame when it has fuel and the survivor is within
reach, and a fire that burns out goes cold and must be relit. A new game's start cache holds a box of
matches.

## Farming

Every seed grows its own crop. A seed's `seed` block names the crop item, how long it takes to grow at full
water (`growSeconds`), the yield and seeds returned, whether it is reaped and the form it shows while it grows
(`leafy`, `grain`, `tall`, `vine`, `flower`; the plot draws that form and scales it with growth). The bed's own
seed (a planter bed's seed potatoes) keeps the bed's `farm` values, so older games grow as before. `CropPlan`
(`FarmingSystem.Plan/PlanOf`) gives a plot's values for the seed in it.

- **Planting.** E on an empty plot plants what grew there last, else the plot's own seed, else the first seed
  carried; an inventory seed's Plant button sows that seed in the nearest plot within reach
  (`GameSession.UseOnPlot`, `BodyAction.Harvest`, applied at the contact). The plot remembers `LastSeedId`.
- **Tilled plots.** `tilled_plot` is a field broken in the ground: it costs no materials but needs a tool that
  can till or dig (`BuildingDefinition.ToolActions`; hoes, garden forks, spades and shovels): placement and
  each build step say so without one, the build swing is `BodyAction.Mine`, and the tool wears when the plot is
  finished. Colonists leave tilling to the survivor.
- **Fertiliser and sprays** (`garden`). Fertiliser and manure work on a plot with or without a crop and make the
  next crop grow `FarmingSystem.FertileGrowth` (1.5) times as fast; a crop spray needs a planted crop and adds
  one to its harvest. Mulch (a bag of grass cuttings, bagged from cut grass with a rake) goes on a plot with or
  without a crop and its soil dries at `FarmingSystem.MulchedDrying` (half) the pace; the rubbish bag comes back.
  A multi-use item tracks what is used in `ItemState.Spent` and becomes its `empty` item (an empty sprayer) when
  used up. All three flags end with the harvest and are saved.
- **Reaping.** A grain crop (`reap`) harvested by hand gives only half its crop; with a tool that can reap
  (scythe, sickle) it gives the full harvest and the tool wears.
- **Colonists** plant and replant what grew last in a bed (from storage), else the bed's own seed, else any
  seed in storage.

Seed packets are opened (a recipe) for their seeds; sunflower heads and poppies break down into seeds and
pods. Animal feed, leashes and water dishes are for livestock (see "Livestock" below); animal brains tan hides.

## Tools in crafting

A recipe can name the tools it needs (`RecipeDefinition.Tools`), each as a tool action: `saw`, `sew`, `punch`,
`carve`, `cut`, `smith` (an anvil), `hammer`, `grip` (tongs or pliers), `drill`, `measure`, `screw`, `inspect` (a
loupe), `shape` (a clay tool), `scrape` (a fleshing tool), `heading`, `knap`, `press` (an oil press), `draw` (a draw
plate), `stoke` (bellows), `snip`, `grind` (a mortar and pestle), `wrench` (a wrench, ratchet or tire iron turning nuts and
bolts), `pry` (a crowbar or spike puller), `file` or `sharpen`; and in the kitchen `boil` (a
pot or saucepan), `fry` (a frying pan), `bake` (a baking tray or pan), `stir` (a spoon, ladle or whisk), `turn` (a
spatula, tongs or a carving fork), `grate`, `roll`, `strain`, `slice` (a pizza cutter), `skewer` and `baste`.
`carve|cut` means either one will do. `ToolActions` (Domain/Items) finds the tool, describes it to the player ("a chisel or a knife") and
wears it.

- **Where tools are found.** In the backpack first, then in the storage of complete structures within
  `GameSession.StationRange` (5 m): an anvil too heavy to carry sits in a crate by the bench
  (`GameSession.ToolSources`). A tool with no durability left does not count.
- **Checking and crafting.** `CraftingRules.Check` lists the missing tools (`CraftCheck.MissingTools`) and says
  "Needs a saw (carried, or in storage within reach)"; the crafting panel shows the tools a recipe needs and
  marks the missing ones. `CraftingQueue.Enqueue` refuses with `no_tool`, and wears each tool once when the job
  is queued, as the ingredients are taken: a cancelled job refunds the ingredients, not the wear. The tools are
  kept.
- **Only crafts by hand, at a workbench or at a campfire** name tools; machines (furnace, workshop) bring their
  own. `ContentValidator` rejects tools on a machine recipe, an empty requirement and a requirement no item meets.
- **Sharpening.** A blade (a tool or weapon tagged `edged`: knives, axes, machetes, swords, spears, scythes,
  sickles, hoes, cleavers, stone tools and saws) is sharpened from the inventory with a carried whetstone or file
  (`SharpenRules`, `GameSession.Sharpen`, `BodyAction.Saw`, applied at the contact). Each sharpening restores
  35 % of its full durability, never above new, and wears the sharpener; a blade at 95 % or more is "already
  sharp".

## The kitchen

Cooking is crafting at a lit campfire with the kitchen's tools (`catalog_kitchen`, 118 recipes; tools by action, as above):

- **The dish keeps its vessel.** A stew, a soup, a pot of pasta or rice, an omelette or a pan of fried vegetables is
  made in the pot, forged pot, saucepan, pan or bucket it names, and keeps it (`FoodStats.Returns`): eating it gives the
  vessel back. Served into bowls by hand (with a spoon or ladle; pasta through a strainer), a pot fills two bowls, a
  bucket four, and the empty pot comes back. Bowls of stew, soup, pasta and rice keep their bowl or clay bowl the same
  way. Hot dishes warm whoever eats them; a pot holds two servings and a bucket four.
- **Pots** take water and pasta or rice by hand, then simmer at the fire (stirred); stews are meat (beef, venison,
  rabbit or chicken) with potato and carrots, soups are vegetables (cabbage, tomato, mushroom, leek), and a bucket
  holds a double batch. A pot also boils and poaches eggs.
- **Pans** fry eggs (scrambled, folded into an omelette), fish, chicken, shrimp, oysters, squid, tofu, onion rings,
  chips, pancakes, grated potato pancakes, burgers, tacos and a warmed burrito, turned with a spatula or tongs.
- **Baking**: bread, baguette, pie and cake doughs and five cookie doughs are mixed by hand and baked at the fire on a
  baking tray or pan; muffin and biscuit trays are filled by hand and give the tray back with the bake. A meat pie is
  rolled, filled, basted and baked; a sweet pie takes apples, pumpkin, wild berries or strawberries; a pizza is rolled,
  grated and baked. A whole pie cuts into six slices and a pizza into four (a pizza cutter, or a knife). S'mores toast
  on skewers.
- **Cold food**: salads and fruit salads in a bowl and sandwiches, cut with a knife.
- **Tins are sealed** (`FoodStats.Sealed`, `FoodRules.OpenerRequirement`): eating one needs a tin opener or a knife in
  the backpack or in storage within reach. The opener is kept; a knife wears a little. The item's details say so.
- **Colonists eat the catalogue's food** (`ColonySystem.BestConsumable`, `ExecuteEat`): they pick what fills them best
  without waste, judged as it is now (stale food feeds less), and leave rotten food, raw meat and fish that must be
  cooked, and tins nobody can open (an opener or a knife in their hands or the same store). They keep the bowl or pot,
  can get food poisoning from stale food, remember a hot meal, and count the catalogue's food as food in store.

Kitchen names were tidied ("Pot of Water and Pasta", "Bowl of Stew", "Forged Pot", "Slice of Pizza", "Processed
Cheese"); a saucepan is a small pot (it held nothing before), an ice pick is a stabbing weapon, corkscrews and bottle
openers are tableware, and a beer pack opens into six cans. New models: a saucepan, a pizza cutter, a strainer, a
corkscrew, a basting brush, a bottle opener, a muffin tray (empty or filled) and a frying pan set down with a meal in
it. Every dish shows what it holds: an open pot or saucepan of stew, soup, pasta or water, a bucket of soup, a bowl of
stew or salad, a pan of eggs or vegetables, a tray of muffins.

## The outdoors

Fishing, trapping and camping (`Outdoors.cs`; recipes in `catalog_outdoors`, 33 of them):

- **Fishing** (`FishingRules`, `GameSession.CanFish/Fish`): a rod or a net is cast from the water's edge (open water
  within reach, as for filling a bottle). A rod needs a hook or a lure carried for its line; a lure, a float and bait
  each add to the chance of a bite (a rod 35 %, a net 30 %, at most 90 %), and one bait is used per cast. What bites is
  one of the catalogue's 23 whole fish (tagged `catch`), lighter ones far more often (the chance goes as one over the
  weight); a net takes only fish up to 0.8 kg and needs no hook. A fish can take the hook or the lure with it, and the
  rod wears on each catch. Nothing biting, the line now and then drags up rubbish. The roll comes from the world seed
  and the time, so it is the same after a load. In the game the survivor throws the line toward the water and the
  catch comes in a few seconds after it lands (`GameController.Fish`).
- **Whole fish** have realistic weights (from a bait fish of about 50 g to a paddlefish of about 8 kg), which set their length on the
  model, the calories they give and how many stack. They are cleaned with a knife into fillets (about two per kg) and
  guts; guts, roe and chum are bait.
- **Traps** (`TrapRules`, `TrapSystem`): a snare, a stick trap, a mouse trap or a box, crate or cage trap is set on
  the ground from the backpack and becomes a small structure with two slots. Food put in it is bait. Each game hour it
  holds no catch it rolls for one: one in the trap's hours when baited (a catch takes one bait), a third of that bare.
  The catch (a dead rabbit, squirrel, bird, mouse or rat, by trap) waits in it until it is checked; a full trap leaves
  its bait. Hours are rolled from the world seed, the trap and the hour, and the hour reached is saved
  (`Structure.CheckedHour`), so time away still counts and a load rolls the same.
- **Sleeping bags and tents** (`CampRules`): laid out or pitched from the backpack, each becomes a bed: sleeping there
  makes it the respawn point, and a colonist can claim it. A tent (a ridge tent, a hide tent or a lean-to) keeps the
  weather off whoever is inside (`BuildingDefinition.Shelter`, `Climate.IsSheltered`), so a colonist sleeping in one has
  a bed under a roof; one sleeping in a good sleeping bag gets a little more ("a warm sleeping bag").
- **Set up from the backpack, packed up whole** (`ConstructionService.PlaceFromItem`, `PackUp`): such structures
  (`fromItem`, never in the build menu) are aimed like a building and placed at once by hand; the structure keeps the
  item and its wear (`Structure.SourceItem`, `SourceDurability`, saved). Holding X packs it up: what it holds (a catch,
  bait) and the item itself come back. They are gear, not the settlement's storage: colonists neither haul into a trap
  nor count its bait as food in store.
- **Crafting**: a rod from a stick and fishing line, a net from twine; a broken rod mended with new line and a broken
  net with twine; snares, stick, box, crate and cage traps; an improvised tent kit; chum from fish guts.

## The workshop's odds and ends

Hardware, sheet and loose parts that nothing used before get a use (recipes in `catalog_workshop`, 16 of them; item
fixes in `templates.py` → `ODDS`):

- **Hardware**: six nuts and bolts and two small sheets are turned into mechanical parts with a wrench (the `wrench`
  action: a wrench, pipe wrench, ratchet, lug wrench or tire iron); two hinges, a latch and two planks make a wooden
  toolbox; two small iron bands hoop three planks into a large wooden bucket; a loose drawer is pried apart with a
  crowbar for two planks and three nails (the `pry` action). Prying doors and barricades open, and wheel nuts on a car,
  wait for the locks and vehicle-parts batches.
- **Metal**: copper sheet is cut into small copper sheets and those into wire; molten iron from a crucible is poured
  into a ceramic ingot cast that comes out whole (two ingots, the cast and the empty crucible back); a powered workshop
  welds three pieces of scrap into a sheet of metal with a welding rod; silver sheet is snipped and bent into earrings.
- **Fishing and odd jobs**: a paper clip bent with pliers is a hook; a cork with a clip through it is a float; a plastic
  spoon taped over a hook is a lure; epoxy mends a broken rod; tyre pieces (cut from an old tyre) and twine make
  sandals; two leather strips and a buckle make a belt; industrial dye turns a T-shirt tie-dyed.
- **Their own use**: barbecue starter fluid burns as fuel; a grill brush scrapes (`scrape`, like a fleshing tool); a
  small stone wheel sharpens blades; the fire board (a notched board spun with a stick) lights fires, slowly and
  unsurely (30 %), a dozen times; a glazed clay jar holds two litres of water; a dog chew is a keepsake (a comfort).
- **Broken down**: a doorknob and an oxygen tank to scrap, a blower fan to its electric motor and scrap, junk from the
  water to scrap, odds and ends to paper clips and a rubber band.
- **The compass** (`CompassRules`, Domain/Items): carried anywhere in the backpack, it puts the heading to the degree
  ("Heading 047° NE") under the minimap; without one the minimap still marks north.
- **Waiting honestly**: items whose words had made them look like workshop stock are filed under the system their real
  use needs instead: the clay smoking pipe (smoking), gunpowder (explosives), blunt medical scissors (treating wounds),
  credit cards (slipping a spring latch: locks), and video tapes and film discs (a television and player: electronics).
  Clay bricks, tiles, shingles and pipes, glass panels, sandbags, barbed wire, millstones and the folding barricade are
  built with (next section); wallpaper goes on walls (wall finishes, below).

## Masonry, milling and earthworks

The building materials that nothing used before go into ten structures (`buildings.json`, models in
`MeshFactory.Masonry.cs`) and the recipes of `catalog_masonry`:

| Structure | Cost | What it does |
|---|---|---|
| Brick Wall (`brick_wall`) | 20 clay bricks, 2 concrete powder | a wall on a foundation edge, 700 health (a wooden wall has 300) |
| Glazed Window Wall (`glazed_window_wall`) | 3 planks, 6 nails, a glass panel | a window wall whose glass closes the opening to the infected |
| Tiled Roof, Shingled Roof (`tiled_roof`, `shingled_roof`) | 16 clay tiles or shingles, 3 planks, 6 nails | a roof (shelter, support for an upper floor), 450 health |
| Brick Fireplace (`fireplace`) | 16 clay bricks, 3 clay pipe segments, concrete powder | a fire for indoors: 26 °C within 3.5 m fading to none at 7 m (a campfire: 22 °C, 5 m), logs last 11/8 as long, cooks like a campfire |
| Quern (`quern`) | 2 millstones, 4 planks, 4 nails | the `quern` crafting station: ten wheat, barley or rye sheaves to flour, corn to corn flour or cornmeal |
| Sandbag Wall (`sandbag_wall`) | 10 sandbags | a chest-high defensive wall that needs no foundation, 650 health |
| Barbed Wire Fence (`barbed_wire_fence`) | 3 barbed wire, 2 planks, 4 nails | defensive; every blow an infected strikes it cuts that infected (`BuildingDefinition.Thorns`, 6 damage: a lone wanderer dies before the fence falls) |
| Clay Pot Planter (`clay_pot_planter`) | a clay pot, a bag of earth | a one-plant farm that stands indoors, where no rain waters it |
| Folding Barricade (`unfolded_barricade`) | set up from the item | a defensive barrier set up from the backpack (`ItemDefinition.Deploys`, `CampRules.BuildingFor`) and folded up again with Hold X |

By hand, a mortar and pestle grinds twelve wheat sheaves to flour or four corn cobs to cornmeal, four times slower than
the quern. A folding barricade is made at a workbench from planks, hinges and nails with a saw and a hammer. Weights
were fixed on the way: a sandbag weighs 6 kg (was 0.5), bags of earth, clay and gravel 5–5.5 kg, a millstone 12 kg;
sandbags and the bags of earth, clay, gravel and grass cuttings are drawn as filled sacks. The build menu also stops a
second roof or foundation of another kind from being planned in a square that already has one.

## Wall finishes

Paint, wallpaper and plaster go on the inside face of a wall (any wall that snaps to a foundation edge: wooden,
brick, window, glazed or doorway), the face toward its foundation, so the survivor stands inside the room to do it
(`WallFinishRules`, `GameSession.FinishWall`; in the backpack, the item's "Paint / Paper / Plaster the wall" button
when a wall is in reach). Each item carries a `wallFinish` (`WallFinishStats`): the finish it leaves, the tool action
it needs, a paste used up with it and what is left afterwards.

| Item | Needs | Leaves the wall |
|---|---|---|
| Paint, Light Paint (a tin each) | a paintbrush (`paint`: Paintbrush, Crafted Paintbrush, Brush) | painted sage green or cream |
| Spray Paint | nothing | sprayed slate grey |
| Floral, Striped, Chevron and Diamond Wallpaper (a roll each) | a paintbrush and a bucket of wallpaper paste (plain or carved; the bucket comes back) | papered |
| Bucket of Plaster, Carved Bucket of Plaster | a trowel (`plaster`: Plaster Trowel, Masons Trowel, Masons Trowel Wood) | plastered, its cracks filled (mended to full health); the bucket comes back |

The finish is saved with the wall (`Structure.Finish`) and drawn as a lining over the studs or bricks, cut round a
door or window (`FinishLinings`, with wallpaper and painted-plaster textures in `FinishSurfaces` whose UVs run in
metres from the wall's corner, so wallpaper drops hang straight). A colonist whose bed has at least two finished walls
within 3.2 m on its floor counts "a room with finished walls" among their reasons (+4 morale). Painting over a finish
replaces it; the same finish again is refused, unless plaster has cracks to fill.

## Vehicle parts

The catalogue's 33 vehicle parts carry a `vehicleFit` (`VehicleFitStats`): the slot, its factor, the body and tyre
points it puts back, the tools (each a tool requirement: `lift` for a jack, `wrench`, `screw`) and what the vehicle
must have (four doors, a roof, a hood, a cargo floor, a glovebox). `CatalogValidator.CheckVehicleFit` checks the slot,
the figures and the tool requirements. Fitting, the figures they change, the foot pump (`inflate`) and the battery
charger (`charge`) are in docs/VEHICLE_SYSTEM.md → Parts and fittings. The sweep's `VehicleBay` parks one vehicle of
each kind by a fuelled generator and fits every part to one it suits (made to need it first: soft tyres, a battered
body, a smashed window), changes a wheel with every jack, pumps with every foot pump and charges with the charger.

## Wounds and first aid

Wounds live on the survivor's body (`SurvivalState.Wounds`, saved with the vitals; `WoundRules`): a scratch, a cut, a
deep gash, glass in the flesh or a broken bone, each on a named place. The infected's blows that get through clothing
may leave one (the harder the blow, the likelier and worse; rolled from the saved session stream); smashing a car
window bare-handed can leave glass in the hand; a hard crash cuts or breaks a bone.

Over game hours a wound bleeds (a cut 4 health an hour, a deep gash 10, glass 2; dressed, a quarter), an uncleaned open
wound goes bad (infection; past 10 it grows by itself, gives fever through `Sickness` and stops the wound healing; it
shows past 25, or at once to a stethoscope), and a wound heals once nothing holds it back. Bleeding or an infection
stops health regenerating. A broken leg slows the survivor (×0.6, splinted ×0.85); a broken arm or hand makes every
swing cost more stamina (×2, splinted ×1.3).

| Item | Does |
|---|---|
| Bandage, Box of Bandages, Adhesive Bandage (scratches and cuts only), First Aid Kit, Alcohol Bandage and Alcohol Ripped Sheets (they also clean) | dress: a cut stops bleeding, a deep gash bleeds at a quarter until it clots (6 h) |
| Disinfectant, Alcohol Wipes, Cotton Alcohol-Soaked Balls | disinfect: no new infection for 3 h, or as long as the dressing put on after stays fresh (12 h) |
| Antibiotics (and the box), Comfrey, Plantain and Wild Garlic Cataplasm | ease every infected wound (−60, a poultice −25) |
| Suture Needle (used up) with a Suture Needle Holder or Forged Forceps | stitch a cut or gash: the bleeding stops and it heals at full speed |
| Splint; Tongue Depressor (a hand or wrist only) | splint a broken bone so it can knit |
| Tweezers, Forged Tweezers, Forged Forceps (`extract`) | take the glass out (nothing can be dressed over glass) |
| Scalpel (`lance`) | lances an infection that shows: −40, and the wound bleeds again |
| Stethoscope (`examine`) | shows every wound's infection exactly for 6 h |
| Blunt Medical Scissors (`cut_dressing`), or any knife | cut a dirty dressing off (a fresh one cannot go on over it) |

Each item's `firstAid` (`FirstAidStats`: act, strength, cleans, fits) or tool actions say what it does;
`CatalogValidator.CheckFirstAid` checks them. `GameSession.TreatWound(wound, slot)` treats with a backpack item, and
using a supply from the backpack treats the wound that needs it most (bleeding first); with no wound to treat, a supply
that restores health still does. The backpack lists the wounds and offers a button for each wound a selected item can
treat (`GameController.TreatWound`: head bowed over the wound, `BodyAction.Treat`, the treatment at the contact moment).
The boxes of suture needles and tongue depressors are opened into needles and sticks. The sweep's `Clinic` makes a
wound for every supply and instrument action and treats it.

## Locks and keys

`LockRules` (`Domain/Items/Locks.cs`). A **padlock** (`padlock`: keyed or combination, a hardened shackle) goes on a
store (a crate, a chest, a locker) or a door without a lock of its own, from the backpack ("Padlock the crate" for the
door or store in reach; a hand to it, the padlock on at the contact moment). The structure takes a lock name
("padlock 3", counted in `WorldState.PadlocksFitted`) and is locked; a keyed padlock's key, labelled with it, goes into
the backpack, and a combination gets three digits the survivor and the settlement know. The padlock hangs on the door's
leaf above the knob or on the store's front, as its own item model.

| | Keyed padlock | Combination padlock |
|---|---|---|
| The survivor opens the store | with its key in the backpack | always (they know the code) |
| Colonists take from or store in it | no, while it is locked | yes |
| Colonists pass a padlocked door | only one carrying its key (they lock it behind them) | yes |

The backpack shows the padlock on a door or store in reach, with Unlock or Lock and "Take the padlock off" (its key goes
with it) for whoever can open it. **Bolt cutters** (`cut_lock`) cut any padlock off and ruin it, wearing twice on a
hardened shackle; a **crowbar** (`pry`) prises the hasp off, heard 25 m away. A door's own lock has no shackle to cut. A
**credit card** (`latch`, 35 %) slips the spring latch of a locked door with its own lock now and then; each try wears the
card. A **key blank** (`key`, blank) and a file cut a copy of a key in the backpack. Any item with `key` opens the lock its
label names: the plain key, a car key or a copy. **Car keys** come with cars, in the glovebox or with a spawned car
(`VehicleRules.CarKeyItem`); they are not loot. A key found in a flat for a car parked outside is a plain key labelled for it. Padlocks, their codes and their lock names are saved with the structure.

## Radios and portable power

`RadioRules` (`Domain/Items/Radios.cs`), `GameSession.Radios.cs`. A **radio** (`radio`: kind, range, hours, power) is
switched on and off from the backpack like a torch; it runs its own batteries down while on (fresh batteries put it back
on, with the Fresh batteries button), or, for a base set, the fullest **car battery** carried with it (4 % a game hour).
A radio that loses its power goes off and says so.

| Kind | Items | While it is on |
|---|---|---|
| broadcast | Radio, Makeshift Radio | the emergency broadcast: the forecast (HUD, strategic view) knows the next front, a storm and a cold snap up to a day ahead, marked "(radio)", where without one a storm is known two hours out and a cold snap the same evening |
| ham | Ham Radio and Makeshift Ham Radio (on a car battery), Field Radio Pack (batteries) | the broadcast, and **Call out**: the handset raised, up to three survivors not yet met within its range (2–4 km) answer, nearest first; each is marked on the map ("Survivor: name", saved) and answers once. A call takes 2 % of its power |
| walkie | Walkie-Talkie (1 km), Makeshift Walkie-Talkie (500 m) | with another walkie-talkie in the settlement's storage, a colonist within its range calls the survivor when the infected come within 20 m of them, once a game hour: "Name (walkie): Infected on me, two of them! 340 m to the north-west." |

A **car battery** (`car_battery`; its charge is the item's state) is swapped into a vehicle under its open hood with the
battery repair: the vehicle takes its charge and its old battery comes out into the backpack with the old charge. A
**rubber hose** (tool action `siphon`) is needed to siphon a vehicle's tank into a jerrycan. A **funnel** (tool action
`pour`) carried in the backpack makes a jerrycan pour into a tank at `FuelService.FunnelRate` (1.6 L/s), twice the
plain pour (`FuelService.ThroughFunnel`; a pump's hose needs none). Jerrycans come in the trunks of the world's cars
(`WorldSeeding`), and an empty one is filled at a fuel pump. The **portable generator**
(`generator`) is set up from the backpack as gear (`portable_generator`: 1200 W, one fuel slot, a 22 m noise) and
powers what is cabled to it or within its node's reach; hold X to pack it up again.

**Tow chains** (tool action `tow`: the heavy chain, the heavy chain with a hook and the large hook; `TowRules`,
`VehicleService.Hitch/Unhitch`). From the vehicle window's parts page, a vehicle whose engine is off is hitched behind
the vehicle whose back is within `TowRules.HitchReach` (4.5 m) of its front: the chain leaves the backpack, worn once
(a chain worn through snaps and is lost), and is kept on the towed vehicle (`TowChain`, `TowChainDurability`, saved
with `TowedBy`; the tower's `Towing` is rebuilt on load). As the tower drives, `TowRules.Follow` pulls the towed
vehicle after it: its front comes to `ChainLength` (3 m) from the tower's back and it turns about its own back like a
trailer, running up its odometer. Towing burns the tower's fuel at `FuelFactor` (1.6) times and caps its speed at
`MaxKmh` (50 km/h). A towed vehicle cannot be got into, moved from the creative panel or joined to a third vehicle;
unhitching from either end gives the chain back with its wear. In the scene the towed body is kinematic, put on the
ground under its axles where the domain pulls it, and a chain of links hangs between the hitches.

## Comforts

Household odds and ends that have no other use make a settlement feel lived in. An item's `comfort` block names its kind;
while at least one of a kind is in the storage of the settlement's structures, every colonist's morale target rises by
the kind's points and the colonist names it among their reasons (`ComfortStats.Kinds`, `MoraleRules.Target`,
`ColonySystem.UpdateMorale`):

| Kind | Points | Reason colonists give | Items |
|---|---:|---|---|
| games | 3 | games for the evenings | cards, dice, chess, checkers, backgammon, poker chips, tarot cards, a spirit board |
| hygiene | 3 | things to wash and groom with | toothbrushes and toothpaste, combs, razors, sponges, perfume, cologne, hair gel and spray, tissues, a toilet brush |
| sport | 2 | sports gear to play with | balls of every sport, darts, golf tees, a shuttlecock |
| decor | 2 | decorations about the place | ornaments and wreaths, a snow globe, picture frames, ornamental books |
| tableware | 2 | plates and cutlery | plates, forks, spoons, chopsticks, plastic cutlery, a spork, trays, straws, cutting boards |
| toys | 1 | toys about the place | dolls, plush animals, toy cars and planes, a hobby horse, a yo-yo, cap guns and caps, building bricks, sparklers, crayons |
| curios | 1 | curiosities to look at | specimen jars, medals and badges, a meteorite, old skull fragments, a suspicious package |
| writing | 1 | paper and pens | pens, markers, erasers, correction fluid, a clipboard, a stapler, a hole punch, staples |
| screens | 3 | a screen to watch in the evenings | televisions (old, ordinary and widescreen), a handheld console; **only while the settlement has power** |
| films | 2 | films to watch | home videos, films on tape and disc; **with a screen in store and power** |
| music | 2 | music to listen to | a CD player, a speaker; **with power** |
| headphones | 1 | headphones for a quiet hour | headphones, earbuds; **with a player in store and power** |
| grooming | 1 | a hair dryer that works | a hair dryer, a hair iron; **with power** |
| cosmetics | 1 | make-up and a mirror to look their best | lipstick, eyeshadow, foundation, face paints, hair dye, a mirror |
| instruments | 2 | an instrument to play in the evenings | acoustic guitar, banjo, violin, flute, harmonica, saxophone, trumpet |
| band | 2 | an electric guitar and power to plug it in | electric and bass guitars, a keytar; **with power** |
| instrument_kit | 1 | picks, sticks and a tuning fork for the instruments | a guitar pick, a drum stick, a tuning fork; **with an instrument in store** |
| tobacco | 2 | tobacco for the smokers | cigarettes (single, rolled, packs, cartons), cigars, cigarillos, loose, chewing and pipe tobacco, cured leaves |
| pipes | 1 | a pipe to smoke, with tobacco for it | pipes, a tin-can pipe; **with tobacco in store** |
| animals | 2 | animals to look after | no item: a sheep kept at the settlement, within 39 m of one of its stores (see "Livestock") |
| prize_animal | 1 | a prize animal in a bow tie | an animal bow tie on a kept sheep; **with animals** |

The settlement **has power** while any of its power networks has a fuelled generator running or charged batteries
(`ColonySystem.SettlementPowered`); a powered comfort in store without it is not named, and goes again when the fuel runs
out. Devices whose network is gone (a pager, a cordless phone, remotes, a microphone, a power strip, a home alarm,
electronics scrap) are what they are now: boards and wire to break down for parts.

**Whistles** are not instruments for the evenings: a blast is a noise at the survivor that the infected within its
radius come to look at (45 m for a metal whistle, 30 m for a bone one, less in rain), to draw them off a door, a
colonist or a field, or onto a defended line, and then get away (`WhistleStats`, `WhistleRules`, `GameSession.BlowWhistle`;
the backpack's "Blow it" raises it to the lips and the blast comes at the contact moment). It costs a little breath.

Tobacco leaves from the field are cut and cured into loose tobacco (a cutting tool), and loose tobacco with rolling
papers rolls five cigarettes. A **bullhorn** is a whistle with a voice: the infected within 60 m come to a shout.

**Water and food from the backpack.** A vessel's details offer *Fill at the water* (at the water's edge, the survivor
crouches to it), *Boil at the fire* (a heatproof vessel of untreated water, at a lit campfire or stove), *Pour into*
another vessel that takes it and *Empty it*; raw food offers *Cook at the fire*. Each change happens at the motion's
contact moment (`GameController.FillAtWater`, `AtFire`, `PourOut` on `ItemUseService`). **Water purification
tablets** (`PurifierStats`, `PurifyRules`) treat the first vessel of untreated water carried without a fire, one tablet
a litre; a bigger vessel takes more, and the tube is gone with its last tablet.

**Found devices** (`DeviceStats`, `DeviceRules`, `DeviceSystem`). AFTERFALL keeps their workings abstract: they are
found in workshops, never made, and no recipe uses gunpowder for one. Each does one thing when it goes off:

| Device | Effect | Radius | Lasts | Fuse when thrown |
|---|---|---:|---:|---:|
| Pipe Bomb | blast: hurts the infected in reach once, and the survivor if that close; heard 90 m away | 6 m | at once | 4 s |
| Aerosol Bomb | blast | 4 m | at once | 3 s |
| Flame Trap | fire: burns the infected and the survivor standing in it | 4 m | 20 s | 3 s |
| Fire Bottle | fire, breaking where it lands | 3 m | 15 s | none |
| Smoke Bomb | smoke: the infected cannot see through it (`ZombieSystem.Obscured`) | 6 m | 30 s | 2 s |
| Noise Maker | noise: a racket heard for its time, a lure | 60 m | 25 s | 2 s |
| Firecracker, Homemade Firecracker | noise | 40 m, 30 m | 6 s, 5 s | 2 s |

**Made devices.** The found-only rule covers the whole `explosive` family and anything that blasts or burns
(`DeviceRules.CanBeMade`, checked by `ContentValidator` for every recipe output). Outside that family, a device that only
makes noise or smoke may be made. Two are, by registry recipes: the **Alarm Line** (noise, sensor, 30 m for 8 s) has
`resets: true`, so once quiet it arms again instead of being spent; the **Smudge Pot** (smoke, clock, 3 m for 90 s,
5 s to catch) stops like an alarm clock and is picked up to set again. `resets` is only valid on a sensor that makes
noise or smoke. The sensor reacts to the infected only; its smoke chokes the survivor like any other.

The plain kind is **thrown** from the hand like a stone; it lands where it was aimed and goes off after its fuse. The
**(Sensor)** kind is set down from the backpack, arms after 4 s and goes off when one of the infected comes within
2.2 m; the survivor does not set it off. The **(Remote)** kind is set down and goes off when a **Radio Trigger** held out
within 60 m sets it off. A device set down can be picked up again until it goes off. Devices are structures
(`placed_device`) with `FuseAt`, `ArmedAt` and `EndsAt` saved with them; the view shows the device's own model, then a
fireball, flames, a smoke cloud or sparks the size of its radius.

**Smoke masks** (`MaskStats`, `MaskRules`, `GameSession.TickSmoke`). A survivor standing in a live smoke cloud
(`DeviceSystem.SmokeAt`) without a working mask loses `MaskRules.StaminaPerSecond` (6) stamina a second and gets none
back, coughs at once and every `CoughEvery` (3) s (a noise heard 12 m away), and after `GraceSeconds` (4) loses
`HealthPerSecond` (0.5) health a second. A mask (`mask`: the filter items it takes and the seconds of smoke a filter
lasts) worn on the face keeps all of that off while its filter works; the share used is the item's `ItemState.Spent`
(0 fresh, 1 clogged). A clogged filter lets the smoke through and says so. A new filter is fitted from the backpack to
a mask in the backpack ("Fit a filter", `GameSession.FitFilter`): refused while its filter is fresh or with no filter
it takes. The validator requires a face slot, at least 30 s and filters that are catalogue items.

| Mask | Takes | A filter lasts |
|---|---|---:|
| Gas Mask | Gas Mask Filter, Crafted Gas Mask Filter | 10 min |
| Builders Respirator | Respirator Filters | 6.7 min |
| Improvised Gas Mask | Rag Filter, Crafted Gas Mask Filter | 4 min |

A rag filter is cloth packed round charcoal by hand (`craft_rag_filter`); a crafted gas mask filter is a tin can packed
with charcoal and cloth, cut with a knife (`craft_gasmask_filter`).

**Cameras** (`CameraStats`, `CameraRules`, `GameSession.TakePhoto`). A shot gives a photograph to keep and spends a
share of the roll (`ItemState.Spent`). A film camera takes 24 (a good one 36) to a roll and is loaded with a new roll of
film like a light with its refill (`LightRules.Refill`); a disposable camera has 27 on its own roll and is used up with
it. Held, a camera takes a photograph on an attack; the item window has "Take a photo" and "Load film".

**Umbrellas** (tag `umbrella`, `UmbrellaRules`). Held in the hand (the selected hotbar slot), an umbrella keeps the
rain's chill off like a waterproof coat (`WearRules.FeltTemperature`); a storm's wind turns it, so it does nothing then.

**Alarm clocks** are devices with the `clock` trigger (`DeviceRules.Clock`): set down from the backpack, one rings 30 s
later, a racket heard 35 m away for 15 s that lures the infected, then stops and stays where it is, to be picked up
(packed up, even while ticking or ringing) and set again.

**Furniture** (`FurnitureStats`, `FurnitureRules`, building `placed_furniture`). A chair, stool, bench or futon (`seat`),
a table (`table`), a kitchen counter (`counter`) or a potted plant (`plant`) is carried whole, one piece at a time, set
down from the backpack where it is aimed ("Set down"; the ghost is the piece itself, its footprint the piece's size) and
packed up whole again (hold X). Set down within 30 m of a storage the colonists use, it makes the settlement more of a
home: each kind cheers them once (`seating` and `tables` 2 points, `counters` and `plants` 1); kept in a crate it cheers
nobody. The view shows the item's own model at its real size; a piece at least 0.35 m high and across is solid, so the
survivor walks round it and the infected's paths are carved round it. Wooden, upholstered and metal pieces are built
at the workbench from planks, nails, cloth and steel; the rest are found in shops, offices, barns and workshops. The
reference's colour variants of one piece are one AFTERFALL item with its own colours; pieces not yet modelled
(storage, appliances, lamps, beds and the rest) stay deferred to later batches.

**Yard, street and display pieces.** Garden ornaments (a birdbath, a flamingo, a gnome, a scarecrow, a doghouse) and
display pieces (a mannequin, a teaching skeleton, a trophy) are decorations; a brick planter is a plant. Headstones and
a grave (`memorial`) give a settlement a place to remember the dead (1 point, the `memorials` comfort). Fixtures
(`fixture`: bins, barrels and drums, hay bales, a salt lick, coffins, a hydrant, mailboxes, road barriers, cones and
blocks, pallets, a moving box, a laundry basket, a clothes rack) cheer nobody (`FurnitureRules.ComfortOf` is null)
but are set down, packed up and, when big enough, solid like any piece: a road block or a dumpster is something the
infected must path round. A scarecrow, a doghouse, a grave and the headstones, the coffins, pallets, a wooden barrel, a
street bin and a street mailbox are made at the workbench. Every piece of furniture is carried to where it stands, so
the validator refuses one heavier than the survivor can carry (`PlayerState.CarryMaxKg`, 55 kg): the road block is the
hollow plastic kind and the dumpster a plastic four-wheeled bin.

**Storage furniture** (`storage`, `FurnitureStats.Slots`). Chests of drawers and a dresser with its mirror, cabinets, a
tool chest, a small chest, an army footlocker and a supply crate, a filing cabinet, a steel locker, shelves, a magazine
rack, shop shelving, a standing safe and a stack of shopping baskets are set down as `placed_storage`; a first-aid box,
a wall cabinet and wall shelves hang on a wall as `hung_storage`. Set down, a piece holds as many stacks as its item
says (`StructureFactory.InitializeComponents` sizes the store from the item, under the item's name, and a save keeps
both) and is the settlement's storage like a crate, not the survivor's gear (`Structure.IsGear`): colonists keep goods
in it, it can be designated, and a padlock fits it. It cheers nobody, and it is packed up only when empty and
unpadlocked ("Empty the filing cabinet first."). A small chest, a pine cabinet, a chest of drawers, a bookcase, wall
shelves and a supply crate are made at the workbench.

**Lamps** (`lamp`, `FurnitureStats.Lamp`). A floor lamp, a garden globe lamp and a bollard light (`small`) are set down
as `placed_lamp` (40 W, lighting 8 m about it); a lantern post and a globe post lamp (`post`) as `placed_post_lamp`
(60 W, 14 m), which also carries the grid's cable 8 m on; a builder's work light (`work`) as `placed_work_light`
(150 W, 22 m). Set down, a lamp is a light on the grid like a built lamp: it is wired to the nearest electrical
structure within a cable's reach (`PowerLinker.AutoConnect`), lights at night while there is power, and is switched on
and off with E under its own name ("[E] Switch off Lantern Post"); by day it is "Off (daylight)". While it is lit its
glass glows and a point light shines from near its top. A lit lamp at night draws the infected's attention like any
other. Near the settlement's storage, lamps give the `lamps` comfort (1 point, "lamplight in the evenings"), which counts
only while the settlement has power. Packed up, its cable comes away with it. A floor lamp and a work light are made at
the workbench.

**Fridges and freezers** (`storage` with `FurnitureStats.Cold`). A kitchen fridge, a larder fridge, a camper fridge and
a glass-door display fridge (`fridge`) are set down as `placed_fridge` (150 W); a chest freezer and a shop freezer
(`freezer`) as `placed_freezer` (200 W). Each is storage furniture like a chest of drawers (the settlement's, holding
the stacks its item says, padlockable, packed up only when empty) and a consumer on the grid (`CoolerSpec`): wired to
the nearest electrical structure within a cable's reach, it draws its watts day and night at power priority 2. Food's
freshness is reckoned from the hour it was made (`ItemState.Created`), so cold moves that hour on:
`ColdStorageSystem` goes by the game clock (time slept through counts) and, every 0.05 game hours, takes `keep` of the
time gone by off the age of the perishable stacks in every cold store that has power (`ColdStorage.Chill`, never making
food younger than now): a fridge 0.75, so food in it spoils at a quarter of the pace, a freezer 1, so it does not spoil.
The age is saved with the food. Colonists put away food that spoils in a cold store before designated or general
storage, and carry it there out of other storage; food already in the cold stays. Looked at, a cold store says whether
it is keeping its food ("[E] Open Kitchen Fridge — cold", or "— not cold:" and why).

**Cookers, fires and kitchen gadgets** (`cooker`, `fire` and `appliance`). A kitchen range, a ceramic-top range, a
catering range and a deep fryer (`FurnitureStats.Cooker` = `range`) are set down as `placed_cooker` (1200 W), a
microwave (`small`) as `placed_small_cooker` (700 W). Each is a `campfire` crafting station and a consumer on the grid
(`CookerSpec`), wired in like a lamp; it draws its watts at priority 2 only while the survivor stands within
`CraftingRules.StationRange` (5 m) of it, and `GameSession.StationsInRange` counts it only while it has power. Idle, its
power reason is "Idle: it draws power only while someone cooks at it". Looked at, it says "[E] Use Kitchen Range —
powered", "— stand at it to cook" or "— no power:" and why, and E opens crafting. A brazier, a kettle grill and a wood
stove (`FurnitureStats.Fire` = `brazier`, `grill`, `stove`) are set down as `placed_brazier`, `placed_grill` and
`placed_wood_stove`: heaters (`HeaterSpec`) and `campfire` stations that, like any new fire, are laid unlit, take logs
or charcoal, are lit with a flame and put out from the window E opens. The brazier warms 18 °C over 4 m, the grill 8 °C over
2.5 m on one fuel slot, the stove 26 °C over 7 m and burns its fuel twelve times slower than a furnace. Set down, the
view adds flames over the brazier's basket and the grill's coals, or a glow behind the stove's door, which dance and
shine while it burns; it and its window are named for the piece. Burning, a fire is not packed up ("Put the brazier out
first"); put out, what fuel is left in it goes back in the backpack. A toaster, a drip coffee maker, an espresso
machine, a hot-dog roller and a popcorn machine (`appliance`) are set down as `placed_furniture` and give the
`appliances` comfort (1 point, "toast and hot coffee in the mornings"), which counts only while the settlement has power.
The brazier is made at the workbench from scrap metal and pipe.

**Washrooms and laundry** (`washroom`, `latrine` and `laundry`). Sink units, utility and catering sinks, porcelain and
low-level toilets (`washroom`) are set down as `placed_furniture`; wall basins, a urinal, a shower set and a paper towel
dispenser hang on the wall (`hung_decor`). They give the `washroom` comfort (2 points, "a washroom with running water"),
whose `Needs` is not another comfort but `ComfortStats.RunningWater`: the colony adds that token to the settlement's
comforts while a complete, switched-on, unbroken electric water pump (machine station `water_pump`) stands within
`FurnitureRules.Reach` of its storage on a grid with a running generator or stored charge
(`FurnitureRules.HasRunningWater`, `ColonySystem.PumpRuns`, the same test as the pump's irrigation). A camper's chemical
toilet (`latrine`) gives `latrine` (1 point, "a proper toilet") with no water. Dishwashers and a washer-dryer
(`laundry`) give `laundry` (1 point, "dishes and clothes washed by machine"), which needs power and running water. A
water cooler is a kitchen gadget (`appliance`) and a napkin dispenser a fixture.

**Amusements, instruments, a stage, a screen and a gym** (`amusement`, `instrument`, `stage`, `screen`, `fitness`). An
arcade cabinet, a pinball table and a jukebox (`amusement`) give `amusements` (2 points, "an arcade machine or a jukebox
to play", powered). A bass drum, a snare drum and a floor tom (`instrument`) give the `instruments` comfort a guitar in
the crate gives. Two speaker cabinets, a guitar amplifier and a microphone stand (`stage`) give `stage` (1 point, "a
stage set up with amplifiers"), which is powered and `Needs` `instruments`. A film projector (`screen`) gives `screens`,
as a television in the crate does. A multi-gym and a folding gym mat (`fitness`) give `fitness` (1 point, "somewhere to
keep fit"). All are set down as `placed_furniture`. Two drinks machines and a bottle vending machine are cold stores
(`placed_fridge`, 16 or 20 stacks) and a snack machine is plain storage (16 stacks).

**Beds and a sickbay** (`bed`, `infirmary`). A single mattress, a folding camp cot and a hospital gurney (`bed`) are set
down as `placed_bed` (`isBed`, `fromItem`): a bed the colony gives a new recruit (`ColonySystem.FreeBed`) and a respawn
point once the survivor rests on it. `FurnitureStats.Rest` (0 to `FurnitureRules.MaxRest`, 3) is the morale a colonist
sleeping in it gets, named "a proper bed to sleep in" (`CampRules.BedComfort`, which also gives camping gear's). A bed
is at least `FurnitureRules.BedLength` (1.7 m) long and gives no settlement comfort of its own. A microscope, a drip
stand and a medical scale (`infirmary`) give `infirmary` (1 point, "a sickbay with proper equipment"). A cash register
is storage of 2 stacks; a turnstile and a satellite dish are fixtures.

**Workshop machines, screens and fans** (`machine`, `screen`, `ventilation`). A workshop machine's
`FurnitureStats.Station` (`FurnitureRules.MachineStations`) picks the building it is set down as
(`FurnitureRules.MachineBuildingOf`): the electric blower forge becomes `placed_forge`, a machine of the `furnace`
station with a fuel slot and a 150 W blower (`MachineSpec` with both `fuelSlots` and `powerWatts`), so it smelts any
furnace recipe only with fuel and power; the bench grinder, the key cutting machine and the concrete mixer become
`placed_grinder`, `placed_key_cutter` and `placed_concrete_mixer`, crafting stations (`grinder`, `key_cutter`,
`concrete_mixer`) with a `cooker` block (`CookerSpec.Use` = "work"), which draws power only while the survivor stands at
one. `GameSession.Sharpen` uses a powered grinder in range before a carried whetstone or file and wears nothing
(`SharpenRules.Sharpen(…, grinder)`); `GameSession.CopyKey` uses a powered key cutter before a file
(`LockRules.CopyKey(…, machine)`); the mixer's one recipe, `mix_concrete_batch`, makes three buckets of concrete in 6 s.
A machine gives no comfort. A desktop computer, a security console and wall-hung security monitors (`screen`) give
`screens`; an extractor hood and an air conditioner, hung on a wall (`ventilation`), give `ventilation` (1 point,
"fresh air from a fan that runs", powered). Two telephones (`decor`) and a wall pay phone are decorations; a studio
camera is a fixture.

**A raised plant bed** (`planter`). Set down, it becomes `placed_planter`, a building with a `farm` block like the built
planter bed (`FurnitureRules.PlacedPlanter`): seeds are planted, watered, fertilised and harvested in it as in any plot,
by the survivor or a colonist, and a running electric pump within 10 m irrigates it. Its own model is the frame; the
building's `planter_soil` visual draws the soil and the growing crop inside it. `ConstructionService.PackUp` refuses it
while a crop is planted ("Something grows in the raised plant bed: harvest it first."). It gives no comfort, and is
built at a workbench from planks and nails.

**Windows and broken glass are materials, not pieces set down.** The reference's moveable window keys and its broken
glass are grouped as construction materials (`templates.FURNITURE_MATERIALS`): four salvaged windows (`sash_window`,
`bathroom_window`, `aluminium_window`, `sliding_window`, carried whole) are taken apart at a workbench with a
screwdriver (`take_apart_*`) into glass panels (two from the sliding window) and planks or scrap metal, and
`broken_glass` melts in a crucible at a furnace (`glass_from_shards`: six shards for one crucible of glass, where
bottles take three). The reference's generic moveable (`Base.Moveable`) is the engine's carrier for any picked-up
piece; every piece is its own item here, so that id is out of scope (`templates.FURNITURE_INTERNAL`).

**Pieces hung on a wall** (`FurnitureStats.Mount` = `wall`, building `hung_decor`, whose `mount` is `wall`). Paintings,
posters, a wall map and framed diplomas (`picture`), and mirrors, curtains, wall clocks, skulls mounted on shields,
cork boards, pegboards, signs and flags (`decor`) are hung, not set down ("Hang"). The ghost follows the aim to an
upright face (a wall, built or found, or a prop; within 25° of plumb and not another piece) within 4 m of the survivor,
and the piece hangs flush on it, its back on the face and facing out, centred where it was aimed; it keeps that height.
Aimed at anything else, or from further off, it is refused with the reason ("It hangs on a wall: aim at one within
reach."; `PlacementProbe.OnWall`); the ground under it does not matter. A hung piece is never solid and is taken down
whole (hold X, "Take down"). Within 30 m of a storage the colonists use, pictures on the walls cheer them (2 points,
the `pictures` comfort) and the rest count as decorations (2). A wall piece is at most 0.25 m deep. Each named
painting of the reference is grouped by subject into one of AFTERFALL's own paintings (hills and a lake, the sea, peaks,
flowers in a vase, a woman, a man, a statesman in an oval, colour blocks, a night sky, a library, a pair of botanical
prints); no title is copied. Skulls are mounted at the workbench from the skull itself, a plank and nails; curtains are
sewn from cloth, and a pegboard and a fruit-stand sign are made from planks.

**Fire extinguishers** (`ExtinguisherStats`, `ExtinguisherRules`, `GameSession.Extinguish`). A burst of powder puts out
everything burning in a strip in front of the survivor, 4 m long and 1.5 m either side: a campfire or stove (its fuel
stays; it must be lit again) and the burning fuel of a fire device. Smoke and blasts are untouched. A full extinguisher
holds 6 bursts, each spending a sixth of its condition; the last empties it. A burst with nothing burning in reach is
refused and costs nothing. Held, it sprays on an attack; the item window has a "Spray it" button.

Each kind counts once however many there are, so variety matters more than quantity; a comfort in the survivor's own
backpack does not count. The item's details show its kind and points. Some odd things gained another use instead:
paper money and pinecones burn (fuel), a dry fire-starter block is tinder, a magnesium block lights fires (a fire starter
with many uses, less sure than a match), a magnifying glass inspects and a T-square measures (crafting tools), goblets and
a hip flask hold drinks. The census's "Big" is now a "Large Plush Raccoon" with an original name.

The tools these recipes need have their own models: clay tools (wire loops, carved), fleshing tools (steel, bone),
a heading tool, an antler knapping tool, an oil press, a spike puller, a draw plate, bellows, a mortar and pestle
(stone, ceramic) and a sharpened stake; zip ties are a material.

## Livestock

Sheep (`Domain/Animals/Livestock.cs`: `AnimalState` in `WorldState.Animals`, saved as `AnimalDto`) graze by the farms:
`WorldGenerator.PlaceFlock` puts a flock round a point from its own random stream (`animals:<place>`), each sheep keyed
`animal:<place>:<n>` with a fleece 65–100 % grown, after everything else so nothing generated before moves. The valley
has three at Dawson Farm; the region adds three at Miller Farm and three at Coldwater Farm; the basin has the region's and flocks on
High Tor on the moor (4), Oxley (3), Cragholm (3) and Ashby Cross (2), seeded with their chunk. A new game makes them
after the survivor's clothing, so every older id is unchanged; a save from before there were animals gets the same
flock on load (`WorldSeeding.EnsureAnimals`, and once per chunk already seeded in the basin).

`AnimalSystem` (4 Hz) runs each sheep's day through `LivestockRules.Step`:

- **On the lead** (`Lead`, `LetGo`): an item with `animal.use` `leash` from the backpack clips on; one sheep at a time.
  It follows to 2.2 m, walking, trotting (3.2 m/s) or running (7.6 m/s) to keep up. Over 16 m ahead, or in a vehicle,
  the lead slips: the leash stays on the collar (taken up again with none in the backpack). Let go within 30 m of a
  complete store the survivor built (`AtSettlement`), the sheep is **kept**; elsewhere it is a stray that grazes where it
  stands, needing nothing.
- **Needs**: a kept sheep's `Fed` falls to 0 over 16 game hours and `Watered` over 10. Below half, it walks to the
  nearest **feeder** (`placed_feeder`, from an item with `animal.use` `feed` and its servings) or **water dish**
  (`placed_water_dish`, from an item with `animal.use` `water` and a fluid block that holds water) within 20 m of its home
  that has some left, eats or drinks for 6 s and goes back to grazing. A serving is a `Spent` step of the feeder's
  `Structure.SourceState` (the bag is gone with its last); a drink is 400 ml of the dish's fluid. Set-down items keep
  their state (`ConstructionService.PlaceFromItem` stores it, `PackUp` gives it back). The dish is filled at [E] from
  the first vessel of water carried, else a bottle of water (500 ml, leaving an empty bottle). A day with neither food
  nor water (`NeglectLimitHours`) and the sheep wanders off 45 m and is a stray again.
- **Fleece** grows over three game days while kept and cared for, half as fast for a stray. `Shear` needs at least a
  quarter grown and a tool with the action `shear` in the backpack: sheep shears and forged shears wear like any tool;
  electric shears (`tool.charges` 10, `tool.recharge` `battery_box`) spend a tenth of their batteries a sheep, refuse
  when flat ("fit a Box of Batteries"), are refitted with the backpack's "Fresh batteries" (`LightRules.Refill`) and
  shear one more wool. A full fleece is four `wool`, which spins into yarn.
- **Comforts**: `LivestockRules.Gather` adds `animals` for a kept sheep within 39 m of a settlement store (30 m plus the
  pen) and `prize_animal` when one wears an item with `animal.use` `dress` (the bow ties, `Dress`, `Undress`).

In the scene (`AnimalView`, `NavAnimalMovement`) a sheep is code art in parts on the NavMesh: a fleece that shrinks as
it is shorn, a head that goes down to graze, eat and drink, legs that walk and trot, a collar and a leash to the
survivor's hand (or trailing), and a bow tie in the item's colour. It has a trigger to aim at and no solid collider. [E]
leads or lets go, [R] shears (crouched at its side; the wool comes at the contact moment), Hold X unties a bow tie; a
bow tie is tied on from the backpack's "Tie it on". The feeder shows a heap of feed and the dish its water level.

## Art

Every item model and icon is generated by code (`Presentation/Art/Items`, no UnityEngine, so the same
sources build in `tools/dotnet/ArtPreview`):

- `ItemMesh` and `Prim`: a triangle list per surface (`ItemSurface`: wood, metal, fabric, glass, ...) with
  sRGB vertex colours; `ItemModelMeshes` turns it into a Unity mesh with one shared object-space material
  per surface (vertex colours are converted to linear there).
- `ItemShapes`: the shape registry, one partial file per group (`ItemShapes.Food.cs`, `.Containers`,
  `.Tools`, `.Weapons`, `.Medical`, `.Paper`, `.Electronics`, `.Materials`, `.Clothing`, `.Bags`, `.Misc`,
  `.Workshop`: vehicle parts, smithing, butchery leftovers and the household odds and ends).
  An item's `art` block names a shape and passes colours and numeric parameters (`P`), so thousands of
  items share a few hundred shapes and vary through parameters and vertex colours.
- `ItemPose`: Upright, Handled (grip at the origin, handle along +X, edge towards −Y), Flat or Garment;
  it decides how the model is held (`GripOffset`) and how it rests on the ground (`RestingPose`).
- `ItemIconRenderer`: a small software rasteriser that draws the icon from the same mesh. Shapes may set
  `IconRoll`/`IconSpin` so a head or blade faces the camera.
- An item whose shape is not registered gets a labelled stand-in and does **not** count as VISUALIZED. The
  original 41 items have no `art` block: they keep their hand-drawn icons and older sculpted models.
- Kinds and parameters matter as much as the shape: `animal_head` and `skull` take the animal (`kind`, and
  `horns` 0 for females, young and small animals), `appliance` the device (toaster, blender, microwave,
  hair dryer), `pillow` a motif, `bowling_pin` and `plunger` their nails or wire. Where no shape fits (a
  raccoon's head, a human skull, a microphone, a hair iron) the item names its own shape and shows the
  stand-in rather than borrowing another object's model.

Preview without Unity: `dotnet run -c Release --project tools/dotnet/ArtPreview -- items <outdir>` (a sheet
per shape group) or `-- catalog <outdir>` (a sheet per family, plus `item_visuals.json`, the evidence of
which items have a real model). In Unity, `tools/gallery.sh items` renders the same models in the game.

## The catalogue generator

`tools/item-catalog/catalog.py` (Python 3, standard library only) writes the catalogue packs from the
census and our own rules:

- `vocab.py`: how a reference concept becomes an AFTERFALL key and name. Proper names and brands are
  replaced by generic words (`PHRASES`, `STRIP`; `check_clean` rejects any left), numbered duplicates fold
  together, and variant words that change what an object is (material, make, pack, a few sizes) stay in
  the key, so steel wool and cheesecloth do not merge into "steel" and "cheese". `EXISTING` maps concepts
  onto the original 41 items, whose ids never change.
- `templates.py`: one builder per family. A builder chooses the capabilities and AFTERFALL's own values
  (weights, calories, damage, insulation, loot contexts), the shape, and the **needs**: the systems the
  item depends on. Shapes are specific: an item whose object has no model yet names its own shape and
  shows the stand-in, rather than borrowing an unrelated model.
- `python3 tools/item-catalog/catalog.py build` writes `Content/Items/catalog_<family>.json` and
  `item_packs.json`; `report` reads the evidence files and writes `REFERENCE_ITEMS.csv` statuses,
  [ITEM_COVERAGE_REPORT.md](ITEM_COVERAGE_REPORT.md) and the per-family pages in `catalog/`.

Run `python3 tools/generate_meta.py` after a build that adds packs.

## Catalogue loot

`CatalogLoot` (Domain) builds a weighted pool per loot context from every item's `loot` entries, scaled
by `ItemFamilies.RarityWeight`. A world container whose loot table is a context draws up to
`CatalogLoot.MaxPicks` items (scaled by the loot-abundance setting) after its own table, on its own
stream (`"loot2:" + the container's key`), so the loot every container had before is unchanged. Items
are found in their initial state (`NewItems.StateOf`: a bottle of water is full). It runs wherever
containers are filled: `NewGameFactory`, `WorldSeeding` (fixtures) and `ChunkStreaming` (basin chunks,
also when a dormant chunk wakes, from the same seed). The start cache is left alone.

## The catalogue sweep

`CatalogSweepTests` (EditMode, also run on .NET) takes every registered item through:

- inventory add and remove (up to three of it, in its initial state);
- a save round trip of an inventory holding it (`WorldStateMapper`), comparing id, amount, durability
  and state;
- each capability, through the game's own commands: eating (`GameSession.UseItem`, the player is fed and
  any leftover is kept), drinking or filling a vessel (`FluidRules`), using a consumable, equipping and
  swinging a weapon at an infected (`MeleeAttack` must do damage), harvesting a node that takes the tool
  (`GameSession.Harvest`), loading a campfire with fuel, wearing and taking off clothing (warmer, better
  protected), breaking an item down into its materials, reading it to the end (remembered, a manual's
  technology taught), and putting nails in a bag, saving it, and taking them out again; loading a firearm
  from loose rounds and an empty magazine, shooting an infected until it is hit and unloading it with every
  round accounted for (`firearm`; each round and magazine through the first firearm that takes it, a
  magazine also filled on its own: `ammo`); fitting an accessory to a firearm it fits, checking that it
  changes the shot, and taking it off (`attachment`); switching a light on (with matches for a flame
  light), checking it lights the survivor's surroundings, draining it until it goes out or burns away and
  refilling it (`light`); lighting a fuelled, put-out campfire (`fire_start`); refilling a spent light
  or fire starter with each refill item; planting a seed in a planter bed and checking the crop it grows,
  fertilising, mulching or spraying a plot (`farming`); breaking ground for a tilled plot with a tool that tills or digs
  (`till`, `dig`; the tool must wear) and reaping a ripe grain crop for the full harvest (`reap`); for each
  crafting tool action a tool can do, the cheapest recipe that needs it, at a corner with a workbench, a
  crate and a lit campfire: refused without the tool, then crafted with it (the tool is the one found, it
  wears and the outputs arrive); sharpening a blade worn to half with a whetstone or file (`sharpen`, `file`); keeping a comfort in a
  settlement's crate, where a recruited colonist must name its kind among their morale reasons, and not before (`comfort`);
  eating a sealed tin, refused without an opener and eaten with each tin opener (`open_can`); every sealed tin is also
  refused before it is eaten with an opener; casting from the lake's edge with each piece of tackle until a fish bites,
  a rod refused with nothing on its line and bait used one per cast (`fishing`); setting each trap, baiting it and
  waiting until it catches, then packing it up with the catch (`trapping`); laying out each sleeping bag (`sleep`) and
  pitching each tent (`camp`) as a bed and a respawn point, dry inside a tent, and packing it up as worn as it was;
  carrying each compass, with no heading read without it and the heading to the degree with it (`navigation`); setting
  up each barricade carried in the backpack as a defensive structure in the infected's way that takes their blows, then
  folding it up again (`deploy`); putting each paint, wallpaper and plaster on a wall from inside the room, with the
  paste used up and the bucket given back (`finish`), and finishing a wall with each paintbrush (`paint`) and trowel
  (`plaster`), which wears; at a pasture (a settlement with a colonist, a crate and a sheep), leading the sheep home 40 m
  on each leash and letting it go there to keep it, setting down each feed bag and water dish, filling the dish from
  bottles of water, seeing a hungry or thirsty sheep eat or drink from it, and packing it up with what is left, and tying
  each bow tie on the kept sheep until the colonist is proud of a prize animal (`animals`); shearing a full fleece with
  each pair of shears, refused without them, for four wool (five electric), the hand shears worn and the electric ones a
  charge spent (`shear`);
- where it comes from: the loot tables of containers that world generation places (valley and region),
  catalogue loot of those contexts, recipe outputs, resource yields, and leftovers of those;
- what uses it: recipe inputs and building costs.

With `AFTERFALL_ITEM_EVIDENCE=<file>` set, it writes the per-item results as JSON; the report reads them
from `docs/items/evidence/item_sweep.json`:

```bash
AFTERFALL_ITEM_EVIDENCE=$PWD/docs/items/evidence/item_sweep.json dotnet test tools/dotnet/AfterfallSim.Tests/AfterfallSim.Tests.csproj --filter CatalogSweepTests
```

## Content files

- `Content/items.json`: the original items (unchanged ids).
- `Content/item_packs.json`: the list of catalogue packs, each in `Content/Items/<pack>.json`.
- `Content/fluids.json`: fluids (water, untreated water, milk, juice, coffee, oil, bleach, ...).
- `Content/recipes.json`: the original recipes (unchanged ids).
- `Content/recipe_packs.json`: the list of catalogue recipe packs, each in `Content/Recipes/<pack>.json`, written by
  `tools/item-catalog/recipes.py` (see "Recipes" below).
- Loot contexts are the world's loot table ids (`kitchen`, `fridge`, `wardrobe`, `toolbox`, `medical`,
  `workshop`, `store`, `counter`, `office`, `study`, `bathroom`, `barn`, `mining`, `general`, ...), so
  catalogue items appear in the containers the world already places.

## Recipes

`python3 tools/item-catalog/recipes.py` writes AFTERFALL's catalogue recipes: chains of a few kinds, each
designed for AFTERFALL (never copied from another game's recipe data) and kept abstract (inputs, a station, a
time, outputs):

- **unpacking** a box, carton, bundle or stack into what it holds;
- **ceramics**: carving wooden patterns, pressing or shaping clay, firing it in the furnace, glazing;
- **smelting and casting**: ores, scrap, shards and coins into ingots in the furnace; coke and steel; casting in
  fired clay moulds and crucibles (the mould is given back);
- **metalworking and forging** at the workbench (Metalworking): wire, sheet, bands, screws, hinges, anvils,
  tool heads and blades;
- **tools**: handles from planks, then a head and a handle (and a binding) make the finished tool (a forged head
  makes the tool's "Forged" variant where there is one);
- **stonework**, **butchering** (heads into skulls, brains, meat and teeth; skulls into bone; bone tools and
  jewellery), **tanning and leather**, **textiles** (fibre to yarn, thread, twine and rope) and **tailoring**
  (crafted burlap, cotton, denim and hide clothing);
- **household** goods and **jewellery**;
- **the garden**: opening seed packets, mixing crop sprays in an empty sprayer, grinding sunflower seeds into a
  paste.

More than half the recipes name their tools (see "Tools in crafting"): sawing and carving wood, sewing and
punching leather, forging at an anvil with a hammer and tongs, scraping hides, grinding herbs, shaping clay.

A recipe whose items do not all exist is skipped and listed (`-v`). The crafting window has a search box (recipe,
product, ingredient or category) and a "Can make now" filter; machines list their station's recipes.
`RecipeGraphTests` checks that every recipe can be made from things the player can obtain (loot, catalogue
loot, resource yields, crops, and what reachable recipes, leftovers and breaking down give), that the main chains
run end to end, and that a catalogue recipe crafts through the game; it also checks that every catalogue building
costs things the player can obtain. `ProgressionTests` keeps its stricter
per-seed guarantee (on every checked seed, a new world provides everything) for the core content only
(recipes.json, core buildings, technologies): catalogue recipes and buildings use items that only some worlds roll,
so they are optional side content rather than part of the guaranteed progression. Each recipe knows its pack
(`RecipeDefinition.Pack`, empty for recipes.json), and so does each catalogue building (`BuildingDefinition.Pack`,
`catalog_masonry` for the masonry batch's ten). The generated family docs (docs/items/catalog) list the
recipes that make and use each item.

## Statuses

Every in-scope reference id has one status in `REFERENCE_ITEMS.csv`; only the last counts as complete.

| Status | Meaning |
|---|---|
| DISCOVERED | In the census, in scope, no AFTERFALL item covers it yet. |
| SPECIFIED | An AFTERFALL item covering it is specified in the catalogue sources. |
| REGISTERED | The item is in the shipped content and passes `ContentValidator`. |
| VISUALIZED | Its model and icon are generated by the item model kit (not the generic fallback). |
| IMPLEMENTED | Every need it has is backed by a working system and the sweep exercised it (a material counts only when a recipe or building uses it). |
| INTEGRATED | It can be obtained in normal play: a loot context, a recipe output or a resource yield. |
| TESTED | The automated catalogue sweep exercised it (inventory, save round trip, each capability) and passed. |

Internal reference ids (wound overlays, body parts, test items) are out of scope and listed with the
reason. Nothing is counted as play-tested: no human play-test has happened.

Needs whose system does not exist yet (explosives' gunpowder and the trapper carbine, kept out of the game on purpose)
keep an item at VISUALIZED or lower; the
coverage report lists them per family. Firearms, ammunition, accessories, lights, fire starting, seeds,
fertiliser, sprays, the tilling, digging and reaping tool actions, the crafting tool actions (the kitchen's
too, wrenching and prying included), sharpening, comforts, opening tins, fishing, trapping, sleeping bags, tents,
compasses, livestock supplies and shearing are implemented and swept, with every other system the batches above list.
