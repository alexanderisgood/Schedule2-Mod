# Schedule 2

Schedule 2 is an unofficial gameplay expansion for *Schedule I*. Meet Dr. Vance in Westville, run a three-floor bunker and hire delivery drivers to move stock between properties and dealers. The mod also adds nine custom products, new equipment and interactive player effects.

**[Download Schedule 2 v0.1.165 for Windows](https://github.com/alexanderisgood/Schedule2-Mod/releases/download/v0.1.165/Schedule2-v0.1.165-Windows.zip)** · [Installation](#installation) · [Release notes and checksums](https://github.com/alexanderisgood/Schedule2-Mod/releases/tag/v0.1.165)

For co-op, update the host and every joining player to v0.1.165 and restart both games. Back up your save before updating.

**Faster Handlers and automatic van refills**

Handlers walk at **1.5×** their base speed. Other employees keep their **1.3×** pace. Managers now refill partly unloaded vans after 30 game minutes. If a van still holds 20 batteries, those 20 come off the next purchase. Check **Dispatch → Managers** for the refill estimate and last payment. [How recurring orders work](#hiring-a-manager)

**Two new stops in Bellhaven**

Look for the gold crown by the lighthouse bridge. **Kings Corner** sells the Gas-Mart range at its walk-up counter 24 hours a day. On the south side of Neon Mile, the pink cloud marks **Brynmore Puffs**. Buy the vape shop from Ray for $4,000 by default to run a separate laundering business from its back office. [Find both shops](docs/BELLHAVEN.md#shops-and-businesses)

**Skating and performance**

The town and tunnel now share a continuous riding surface. Standard boards and the Afterburner use continuous collision detection here and recover from shallow falls through the road. Bellhaven renders less detail in the distance, limits lights and shadows and spreads resident checks across updates.

**Bellhaven streets and phone map**

Follow the signs to the fish auction or cross the canal to the freight siding. Look for raised pavements, level crossings and new displays in the shop windows. The phone map shows landmarks and keeps contact progress off the streets.

**Backpack cash fix**

Shift-clicking cash from a locker sends it to your wallet. If the wallet cannot accept it, the cash stays in storage. Loading a backpack clears saved $0 bills and preserves any recorded positive balance. The original value of a bill already saved at zero cannot be recovered from that entry.

**Life on Netter’s Quay**

Look for the blue porthole sign west of the fish auction. **High Tide Laundry** is available through Ray’s Realty for $4,000 by default. Install MapExpansions 1.6.1 for your game branch to use the business.

Bellhaven’s residents now have daily routines. Catch the early shift at the foundry or follow the lunch crowd across the canal. In the evening, pairs of locals meet on the waterfront and around the other districts before heading home.

**The road to Bellhaven**

Follow the public road east below Hyland Manor. Walk, skate or drive through the lit tunnel and cross the bridge to the striped lighthouse at Netter’s Quay. The route is open before you own the manor. Pan east on the phone map to find the four districts, their 40 customers and four recruitable dealers. [See the route and unlocks](docs/BELLHAVEN.md)

![Bellhaven with the new bridge and striped lighthouse on the left and the fairground on the right](docs/Bellhaven.png)

**Removing a Manager order**

Open **Dispatch → Managers**, select the bay and choose **Remove order → Confirm removal**. Paid cargo stays available. To keep the shopping list, choose **Pause orders** instead.

**Three bunker garages and faster employees**

Use the vehicle lift to reach Street, B1, B2 and B3. Select a floor in **Dispatch → Managers → Bunker** to send a van to one of 24 bays. **VanceCare → Poppy seeds** shows the next requirement for Mara’s stock and now counts recruited dealers on existing saves.

**Unloading a Manager delivery**

Select a bay to check available slots and the last confirmed bank payment. Once the shipment is paid for, face the rear doors and choose **Open delivery van**. Handlers can use the same inventory through the loading bay. [Manager guide](#hiring-a-manager)

**Manager deliveries and co-op**

Keep existing standing orders. The Manager can recover a stuck timer, wait for the van’s storage to load, and restore paid cargo after a reload. Open **Dispatch → Managers** and select a bay to check its current status.

Guests get another chance to load missing stations, bunker furniture and vehicles during a join. Newer locker assignments take priority over delayed updates. Thanks to [adrianruther10-cloud](https://github.com/adrianruther10-cloud) for [station recovery](https://github.com/alexanderisgood/Schedule2-Mod/pull/2) and [guest interactions, placement and dialogue](https://github.com/alexanderisgood/Schedule2-Mod/pull/3).

**Managers and bunker lighting**

Everyone can hire a [Manager](#hiring-a-manager) through Dispatch. The host can also hire through Manny. If you already hired one, open **Dispatch → Managers** and choose the property. You can call an unassigned Manager to the B1 lift or warehouse entrance and give them a locker without paying another hiring fee.

The three bunker floors have wider ceiling lights over work areas and more light in the corners at night.

**Co-op loading**

A guest could get stuck on **Syncing NPCBehaviour** or **Syncing NPCInventory** even after the world loaded. The game now continues loading when a guest encounters a missing setting or NPC assignment. It retries the affected setting once. If the target is still missing, that setting may be unavailable. The mod logs the field types and how many retries failed.

Thanks to [adrianruther10-cloud](https://github.com/alexanderisgood/Schedule2-Mod/pull/1) for the fix covering all nine configuration callbacks. Automated tests and a simulated replay passed. A live co-op join is still unverified.

**Rejoining a co-op game**

If a repeat join shows **Authentication failed**, look for `k_EBeginAuthSessionResultDuplicateRequest` in the host's `Player.log`. The host now closes a guest's Steam session when FishNet reports that connection has stopped. This also covers a guest who left during loading. A failed join leaves other sessions alone.

If an old session is already stuck, save and fully quit Schedule I on the host. Reopen the save through Steam, wait until the host is in the world and send one fresh invite. For a different error, keep both players' `Player.log` and `MelonLoader/Latest.log` before restarting.

**Brick Press and mushroom beds** · The new pink 2C-B pouch holds an unpressed mix. Keep mixing in the first slot or load 20 of the same mix into the Brick Press. With an empty output, press **Begin** yourself or leave the station closed for the Handler assigned on the clipboard. A full Handler animation can finish a brick even if the game loses track of the temporary product.

Botanists now water a dry mushroom bed during the spray. Check **Phone → Dispatch → Crew** for the moisture change. The host syncs the updated bed to the other players.

For performance reports, look for `Frame pacing` in `MelonLoader/Latest.log` on each machine. The first summary appears roughly 25 seconds after loading. Longer sessions log at most one further summary per minute when repeated hitches occur. Timings cover selected mod callbacks. A long frame can also include unmeasured work. The mod keeps these summaries local.

---

## Feature Overview

- **Afterburner** is a $10,000 skateboard at Shred Shack. Its custom deck has a swivelling booster and illuminated charge rails. Press **Left Shift** on the ground or in mid-air for a 0.6-second boost. Hold it to repeat after a one-second cooldown. Tap **Space** for a normal jump or hold for 0.35 seconds to launch upwards. Touching down recharges the jump immediately, even on a brief bounce. Release and hold **Space** again to launch. Forward pitch is limited to 25° to keep the nose from digging in. In co-op the held deck and mounted board use the custom model, with flames, tilt and trails while riding.
- **Street sales** pay a 5% bonus on successful walk-up offers, rounded to the nearest dollar with a $1 minimum. Contracts and dealer payouts keep their normal rates.
- **City patrols** include two neutral cartel members who circulate between six districts while the cartel is active. They leave scripted encounters to the game. Police inventories get a daily check for missing equipment. One or two officers on foot carry a cosmetic patrol rifle, with assignments rotating each day.

- **Five-Tier Opioid Progression (`Codeine` -> `Percs` -> `Morphine` -> `Heroin` -> `Fentanyl`):**
  - Every opioid features high addictiveness (`0.62` to `0.98`) with increasing rank requirements (`Hoodlum I` through `Block Boss I`).
  - **Dual Balance:** Supply scarcity (daily clinic caps, per-tier cooldowns, Prescription Audit heat, supplier order ceilings) combined with Hyland Point `FullRank` prestige, `vanceTrust`, and `dealerTrust` gates.
  - **Hot-Batch OD & Purity Math:** Mixing Tier 4 (`Heroin`) or Tier 5 (`Fentanyl`) balances sale price (`0.70x–1.45x`) against quadratic overdose risk above safe purity thresholds.
- **Vance Walk-In Pain & Wellness & Dr. Martin Vance, MD:**
  - Find Vance Walk-In on the phone map in Westville, or open `VanceCare` and select **Show on map**. The storefront contains a reception and waiting area, exam room, and locked back storage room.
  - Both players can check in at reception or use **VanceCare → Check in** on site. One person can see Vance at a time. Vance trust is shared. Each player has a separate daily Codeine allowance of 4, 8, 12 or 16 bottles at 0%, 25%, 50% or 75% trust. The other clinic products keep their shared limits and cooldowns. Each patient pays their own fee and collects their own prescription. The host manages wholesale orders and clinic planters.
  - New Codeine prescriptions come packed. If you unpack Codeine, repack the loose bottles in baggies or jars at either Packaging Station. List **Codeine Syrup** under **Products → Opioids** for orders.
  - Check **VanceCare → Poppy seeds** for your next unlock requirement. Mara Finch’s first stock requires **Second Opinion**, **Enforcer I**, **55% Vance trust** and **50% dealer trust**. When it unlocks, tap the same row to find her stand outside Vance Walk-In in Westville or to shop while standing there.
  - For **Second Opinion**, reach Hustler II and read the exam room ledger or complete three appointments. The host can then ask Dr. Vance about the ledger. The quest adds 10 Vance trust. Standard successful appointments add 10 each. Recruited dealers and their relationships determine dealer trust. Existing saves recalculate it automatically.
  - **Act I (`Hoodlum I`–`Hustler I`):** Scam Dr. Vance during clinic hours (`08:00–18:00`) for Codeine, Percs, and Morphine scripts.
  - **Act II (`"Second Opinion"` Quest at `Hustler II`+):** Flip Dr. Vance into a black-market `NPCSupplier` with dead-drops, precursor sales, and an unlocked Back Storage Door.
- **Four-Phase Doctor Scam Minigame:**
  1. *Intake & Cover Story* (target tier, ailment cover story, 3-visit clinic memory, 48h ailment reuse & outfit disguise checks)
  2. *Diagnostic Interrogation* (timed questions, consistency traps, red herrings, EKG/heartbeat tension)
  3. *Physical Exam Timing Bluff* (moving timing bar with Tier 2–3 fake-out feints)
  4. *Script Pad Risk Check* (walk out clean for `1x` yield or bump the script for `2x` yield at the risk of a 48h ban + police tip-off)
- **Sublevel Bunker** has three underground floors, a 24-bay motor pool and space for 40 employees. Find it on the phone map and ask Ray about it at Ray's Realty. Its price is 40% above the Docks Warehouse price.
- **Delivery Drivers** can take a vehicle you own to a property loading bay or a recruited dealer. Hire a driver through Manny and manage the run on the employee clipboard.
- **Oscar’s arcade equipment** adds the Uzi and RPG with original models, shop icons, animated charge strips, sound effects and vehicle fires.
- **Lab equipment and products** include the Blotter Station and Pill Press. Oscar carries the equipment and supplies. Both players can load or collect a batch. The host keeps the timer and the player interacting with the machine uses their own inventory.
  - **Unpressed MDMA** is the amber rock. Mix it, package it at either Packaging Station or take it to the Pill Press. The pouch marked **Unpressed MDMA Mix** can go to either press.
  - **Ecstasy** takes one loose Unpressed MDMA or one selected loose MDMA mix for four tablets. Mixed tablets keep the properties, other ingredients and dilution of the input. Repressing a packet preserves its unit count. Existing jobs keep their original quantities.
  - **Pill Press** uses a physical lever. Select the loose input and interact once (**E** by default). Hold the **left mouse button** to pull, or hold **Confirm** on a controller. Drag down to speed up or up to ease off. Release in green for a 45-minute batch. Other pulls take an hour. **Esc** cancels before the stroke finishes and keeps the input.
  - **Hustler I** unlocks 2C-B at the Pill Press. Select one Pulse Base for two tablets. Package loose 2C-B in baggies or jars at either Packaging Station. Oscar no longer sells finished tablets.
  - **Unpressed 2C-B Mix** goes back into the first slot of the Mixing Station. Add the next ingredient or Pharmaceutical Cut in the second slot. Repeat with the new packet, then use the Pill Press once to finish the stack. Ordinary ingredients keep the count. A cut doubles the units and halves their strength. Use finished tablets for blends with another product.
  - **Brick Press** accepts Unpressed 2C-B, MDMA and Hyland Percs Mix. Load 20 units of the same mix into one or both inputs and clear the output. Press **Begin** to do it yourself, or assign a Handler on the clipboard and close the station. One brick keeps the batch’s effects, strength and quality. Extra powder stays in the press. The pink powder pouch with a teal seal identifies Unpressed 2C-B Mix. Use the Pill Press for loose tablets or smaller amounts.
  - **Bagman I** unlocks the LSD equipment. Load one Blotter Cartridge at the Blotter Station for three blotters in two game hours.
- **Cartel influence** appears at the bottom of the Contacts map. Each paid customer deal takes one percentage point off influence in the buyer’s home region, down to zero. A bulk handover counts once.
- **Customer groups** appear in Messages for guests too. Everyone can read reviews and check the daily stock list. The host controls posting and price visibility.
- **[Mixing](#mixing)** lets either player make a new product or use Pharmaceutical Cut at a Mixing Station.
- **Products → Show Recipe** shows the station, ingredients and yield for each step, in order. Select **All** to choose a different product, or open **Journal → Recipes** from the phone. Use **Next** and **Previous** for longer recipes. Host and guests share recorded recipes. Older mixes can show missing steps if the save has no record of the ingredients.
- **Mixing Journal** tracks discoveries, prices, estimated returns and group reviews. The seven named pairs and three secret blends each have their own look and player effect. The journal hides undiscovered combinations.
- **Customer tastes** affect repeat orders and feedback. The visiting hippies especially like LSD and Ecstasy.
- **Phone → Customers** shows each unlocked customer's addiction by drug. Tap **All areas** to cycle through neighbourhoods, then pick a name for percentages, trends and the latest feedback. The same records appear under **View addiction by drug** during a handover. Guests can view them without joining the group chat.
- **Phone → Products** checks for a missing base Meth entry when you open it. On the host, an existing stack in your inventory or owned storage, a listing or a favourite can restore a missing discovery. No product is automatically put up for sale.
- **Mushroom beds** receive water during the final third of a sustained Botanist spray if the bed is still dry. The host syncs the moisture change to everyone. A player taking over or a change of colony cancels the pending fill.
- **Mixing Mania** has a host action under **Settings → Schedule 2 → Find Nelson’s call**. With the Uncle Nelson objective active, use it to locate a payphone. It can restore a missing call when the game identifies one clear match. It leaves other calls and quest progress alone.
- **[Player effects](#player-effects)** include five subtle opioid effects, randomised trips for LSD and 2C-B, a rhythm game and a friendship meter.

---

## Mixing

Native mixes keep their original product family. For example, discovering 2C-B with Banana no longer lets it stand in for Meth with Banana. The station ignores mismatched saved recipes during lookup. Existing inventory stays unchanged.

Place an unpackaged product in the first slot and a second loose product in the mixer slot. Each pair makes **two units of a new product**. Mix up to three different active ingredients. Identical compositions cannot be mixed together. The preview shows how much you’ll get. Clear the output slot if it contains another product. Package the finished blend and select it in Products to list it for sale.

| First product | Second product | Blend | Bonus property |
| --- | --- | --- | --- |
| Weed | Unpressed MDMA | Sweet Leaf | Euphoric |
| Weed | Ecstasy | Disco Bud | Energizing |
| Weed | LSD | Wonderland | Thought-Provoking |
| Weed | 2C-B | Neon Haze | Glowie |
| Shrooms | Unpressed MDMA | Fairy Ring | Bright-Eyed |
| LSD | 2C-B | Kaleidoscope | Electrifying |
| Unpressed MDMA | Ecstasy | Heartbeat | Refreshing |

Either slot order works for two loose products. Each blend keeps up to eight properties, including its signature bonus. Adding a normal ingredient or Pharmaceutical Cut to tablets makes an unpressed packet. Put Unpressed 2C-B Mix back into the first slot for another pass. Finish packets at the Pill Press for loose tablets or at the Brick Press for a full brick.

The value of a fresh blend starts at the average of both inputs. Poor matches lose 15%, neutral pairs stay level and compatible recipes gain 10%, 20% or 30%. Reusing an active ingredient does not earn another compatibility bonus.

**Pharmaceutical Cut** makes two units at half strength. Each pass lowers the value of each unit. For example, Unpressed MDMA starts at $110 and drops to $66, $34 and $15 on successive cuts. Further cuts also risk more refusals.

| Product | Base value | Good mix | Maximum value |
| --- | ---: | ---: | ---: |
| Ecstasy | $35 | $60 | $85 |
| Hyland Percs | $65 | $105 | $140 |
| Codeine Syrup | $85 | $130 | $175 |
| Unpressed MDMA | $110 | $175 | $230 |
| 2C-B | $125 | $200 | $275 |
| LSD | $140 | $220 | $300 |
| Morphine | $150 | $240 | $320 |
| Heroin | $200 | $330 | $450 |
| Fentanyl | $275 | $425 | $550 |

Values are per unit in the game. A negotiated payout can differ from market value.

Plain cut weed shares its original strain’s Products listing. For example, if Granddaddy Purple is for sale, you can fill an order with clean and cut Granddaddy Purple together. The packaging, quantity and minimum quality still have to match. A standard first cut stays standard and the risk of a refusal drops by 20% relative to the usual cut risk.

Recruited dealers book sealed cut stock under the listed strain. This preserves the package, grade and quantity. If you take it back, it carries the strain label. Loose stock and distinct blends keep their own identities. Old repeated cuts with an unknown parent stay separate.

## Player effects

Effects play without on-screen titles, hints or score pop-ups. Your usual controls work throughout. These effects are local to the player. They pause visually in vehicles and menus, and the previous effect clears when a new one starts.

### Clinic products

| Product | Effect | What changes | Full duration |
| --- | --- | --- | ---: |
| Codeine Syrup | Warmth | A faint amber glow around the edges follows your breathing. | 43 s |
| Percs | Slow Pulse | After a walk, pause to hear a few quiet heartbeats settle. | 54 s |
| Morphine | Pain Relief | Stand still for three seconds to recover up to 2 HP. Move and rest again to recharge. A full effect restores at most 6 HP. | 65 s |
| Heroin | Heavy Lids | At rest, the edges of your vision darken briefly and your gaze dips. | 59 s |
| Fentanyl | Fent Lean | After a short pause, your character slumps forward and your gaze drops. Take a step or look around to straighten up. | 39 s |

The lean animates the local avatar on compatible rigs. Other rigs use the first-person nod alone. Neither changes movement speed, jump height or the player's collision shape.

### Lab products

LSD and 2C-B roll one activity when the effect begins. The usual activity is the most common. After two consecutive rolls of the usual activity, the next use draws a surprise. Each product cycles through its three surprises in random order. The selected activity lasts the whole trip, even if you open a menu.

| Product | Usual activity | Other possible activities | Full duration |
| --- | --- | --- | ---: |
| LSD Blotter | **Wild Bloom** paints flowers on the street and walls. Hold still to grow a spiral. | **Stray Cats** turns a cat into moths when you catch its eye. **Snow Globe** grows crystals that shatter when you move. **Soda Pop** plays a tune as you pop bubbles. | 112 s |
| 2C-B | **Pinball** bounces neon marbles off walls. Aim the return when a ball hits the ground. | **Shadow Tag** challenges you to dodge a ghost. **Moon Boots** lets you jump again in midair. **Soda Pop** lets you play a tune with bubbles. | 66 s |
| Ecstasy | **Disco Fever** builds a beat as you move. Jump in time to build a streak. | Always Disco Fever. | 54 s |
| Unpressed MDMA | **Heart to Heart** shows a five-heart friendship meter as you look at someone. Jump to send out hearts. Friendship stays unchanged. | Always Heart to Heart. | 61 s |

A blend keeps its main custom product’s effect and timer, scaled by that ingredient's share. If the main product comes from the base game, the strongest custom ingredient takes the lead. A second ingredient can tint the edges or add a small visual accent. Only the lead effect can grant recovery or an extra jump.

Open **Settings → Schedule 2 → Effects** to reduce motion or turn off effect sounds. Reduced motion disables the camera animation, slump and moving edge patterns. Both settings are available with playtest tools off.

For a solo test save, enable **Playtest tools** and choose **Clinic set ×5** or **Lab set ×4**. This puts one packaged sample of each missing product in free inventory slots. These are regular game items, so the usual player effects and risks still apply.

---

## Using the bunker

Enter through Pump 03 on foot. If the service lift is away, call it at the landing. Step clear of the doors and use the panel inside to travel to B1. For vehicles, use the **Bunker Motor Pool** map marker. Call the empty vehicle lift at the landing, then board and select **Street**, **B1**, **B2** or **B3** on the platform. Each garage has a passage directly into the matching bunker floor.

| Floor | Rooms | Sign stripe |
| --- | --- | --- |
| B1 | Dispatch, receiving, break room and lockers | Teal |
| B2 | West and east labs, washdown and packing | Amber |
| B3 | Bulk stores, supplies, vent plant and maintenance | Red |

The **freight lift** beside the stairs runs between B1, B2 and B3. Call it from the wall panel, step fully inside and select a floor. You can go straight from B1 to B3. You can call the lift when it’s empty. If someone stands in the doorway, the gates reopen. The service lift to Pump 03 stays separate.

Each landing has a green **SAVE** terminal beside the freight lift. Interact with it as the host to save the current game. The usual saving restrictions and cooldown apply. If the game loads with you inside the shaft, you return to the nearest landing.

Follow the stair signs between floors. When you reach B2 from B1, turn right at the red B3 arrow and cross the landing for the second flight. The host can rename rooms and bays. In the sign editor, clear the name or choose **Reset**, then **Save** to restore the original lettering.

On all three floors you can build beneath the recessed vents, along the rear walls and on the open strips beside the stair rails. Keep a path through the yellow doors. Idle employees wait on their assigned locker’s floor. Move or reassign a locker to change their waiting floor.

**Market tunnel** gives the bunker crew 24/7 access to the warehouse shops. Once you own the bunker and reach Hoodlum V, follow **MARKET / SHOPS** opposite the B3 freight lift and climb the ladder on foot. Use the **B3 BUNKER** floor hatch by the shops to return. Visits through the street entrance still follow normal hours.

### Ordering to the bunker

In **Phone → Delivery**, choose the bunker and select a numbered motor pool bay. An **Auto** entry chooses an available bay when you submit the order. In **Phone → Dispatch → Motor pool**, choose the floor to find the matching sign. The host also checks older bunker orders and can bring an unreachable delivery van into a free bay with its original cargo.

| Garage | Bays | Nearest rooms |
| --- | --- | --- |
| B1 | 01–08 | Receiving and lockers |
| B2 | 09–16 | Labs and packing |
| B3 | 17–24 | Bulk stores and supplies |

Existing orders and bay names stay on B1. For shorter Handler trips, choose the floor where you store the goods. Dispatch drivers can go directly between garage floors. The lift turns to face the assigned bay and straightens before changing floors. Keep the shutters and striped turntable clear.

### Employee walking speed

Handlers walk at **1.5×** their original speed at every property. Cleaners, Botanists, Chemists, Managers and Delivery Drivers on foot stay at **1.3×**. Running speed, driving speed and task durations stay the same.

### Hiring a Manager

Open **Phone → Dispatch → Managers** on the host or a co-op player’s phone. Select **Bunker** or **Docks Warehouse** and confirm the **$20,000** bank payment. The host can also hire through Manny. Each property needs a free employee slot and can have one Manager.

In co-op, everyone needs the same mod version. Players share the Manager, orders and bank balance. The host checks each change and handles payments and deliveries. If another player changes the same bay while you’re editing it, reopen the bay to see the latest order before making your changes.

If you already hired a Manager, select their property in **Dispatch → Managers**. While they have no locker, **Call to B1 lift** or **Call to entrance** brings that employee to the meeting point for free.

Tap **Assign locker** in Dispatch or on the Manager’s clipboard. The list shows free lockers at that property, nearest first. Stand beside the locker you want to put it at the top of the list. Leave **$1,500 per day** in the locker. Bunker Managers wait on their locker’s floor.

For the bunker, tap **B1**, **B2** or **B3** to see that floor’s eight bays. Select a bay, pick a shop and add items. The counter shows how many van slots the whole order uses. A partial stack can still take more of the same item when every slot is occupied. For an oversized saved order, reduce the quantities before resuming.

Tap **Start recurring order**. The first van is due in 30 game minutes. The Manager waits for pay, a clear bay, stock and enough bank funds. Each van is charged on arrival at the shop’s current prices. Open the bay in **Dispatch → Managers** to see the last amount paid from the bank. While **Checking bank** is displayed, the Manager holds that shipment and waits for confirmation without charging it again.

If an older save shows more than 30 minutes left, keep the order in place. On the next unpaused host check, the Manager treats that order as due and checks the usual delivery requirements. Open **Dispatch → Managers** and tap the bay to see what it’s waiting for. A van can take a moment to initialize before the Manager loads it and charges the bank.

Walk up to the rear doors and choose **Open delivery van**. A Handler can also unload it using a route from the loading bay to a shelf.

The order sets a target for each item. As soon as the Manager sees a shortage in a partly loaded van, a 30-game-minute timer starts. At delivery, the Manager counts the remaining goods again and buys only the difference. For example, if the order is 40 batteries and 10 bags of soil and 20 batteries remain, the refill costs 20 batteries and 10 bags of soil. Check the bay in Dispatch for the current refill estimate and last bank payment.

Close the van to let the Manager refill it. Other goods stay in place. If the refill cannot fit, make room in the van. Empty vans leave as usual. Each bay has its own order, so all 24 bunker bays can use the same shop. These orders leave the Delivery app and its normal limits unchanged.

To stop a recurring order, open **Dispatch → Managers**, select the property and floor, then tap the bay. **Pause orders** keeps the shopping list for later. **Remove order → Confirm removal** clears an active or paused order and stops future purchases for that bay. Any payment already underway will finish, and you can still unload paid cargo. Tap the bay again to set a new order.

### Carrying more stock

Dealers have twice their usual trade slots. The Dealers app shows free slots out of the total. For example, a dealer with five full slots has five free after expanding to ten.

Buy the **Courier Backpack** for **$1,500** at Dan’s Hardware and equip it as outerwear. It adds eight slots above the eight regular hotbar slots. Shift-click an item in a van or on a shelf to fill the backpack first, then the hotbar. With storage open, shift-click the upper row to move stock back into that storage. Anything that does not fit stays in its original slot. Number keys still select the original row. Movement is 15% slower while wearing the pack. Empty it before taking it off.

### Checking dispatch from the phone

Both players can open **Phone → Dispatch** and manage Chemist lab jobs. The host sets driver routes on the clipboard.

- **Drivers** shows the current step, truckload and destination. Select a driver to check the exact cargo, what is aboard, how much has been delivered and why the driver is waiting.
- **Motor pool** shows the lift and eight bays per floor. Tap **B1**, **B2** or **B3** to change floors. A strip above each bay sign shows its number and state. Renaming a bay also updates its name on the clipboard and phone.
- **Crew** shows staff across your properties and how many of the 40 bunker jobs are filled. Tap **Needs help** to filter for unpaid staff and work issues. When a botanist sprays a mushroom bed, check its moisture here. An observed increase stays visible for 30 seconds after the spray.

### Selecting multiple pots

With the management clipboard equipped, select a pot and click additional pots at the same property. The Botanist's assignment list still uses its normal selection limit. Wait for a co-op partner to finish editing a pot before adding it to your group.

### Assigning a Chemist

For **2C-B at a Mixing Station**, use the Chemist’s regular **Stations** list on the clipboard. Load loose tablets or **Unpressed 2C-B Mix** and a compatible additive, then close the station. Once both slots meet its start threshold, the Chemist can start the batch and return to other work. The output is the same unpressed mix you get by pressing **Begin**. This uses the existing station slot.

If a loaded mixer sits idle, check **Phone → Dispatch → Crew** for the Chemist’s status. It can show a blocked path, reserved slot, missing wages or the number needed in each input. Changing the assignment or ingredients while the Chemist walks to the station cancels that attempt without spending either stack.

1. Place a **Pill Press** or **Blotter Station** and storage shelves at the Chemist’s property. Assign a locker and leave wages as usual.
2. As host or guest, select one Chemist on the management clipboard and choose **Lab jobs → Assign station**. The regular **Stations** list stays available for base-game equipment. You can also use **Phone → Dispatch → Crew → tap the Chemist → Assign station**. Both menus manage the same jobs. The host checks that the machine is still free when you confirm.
3. Pick the station, supply shelf, recipe and output shelf. Check the details and tap **Assign Chemist**. Stock loose mixes on the supply shelf first so they appear in the recipe list.

Each machine uses one of the Chemist’s station slots. You can assign both machines to the same Chemist. They fetch supplies, start a batch, do other work during processing and put the output away. The press takes one game hour and the blotter station takes two. A precise manual press still takes 45 minutes.

Jobs repeat while stocked. Use **Needs help** to find missing supplies, blocked paths or full shelves. Check shelf filters if there is room but a batch remains in the machine. A Chemist leaves hand-loaded batches for you to collect. Select a job and tap **Stop job** to end it. Any paid batch stays in the machine for manual collection.

### Sending a delivery

1. Assign the driver a locker and leave cash for wages. As host, select the driver on the clipboard and choose **Select vehicle**.
2. Choose **Set delivery**, then the pickup bay, cargo and drop-off. For eligible products, choose **Dealers** to see recruited dealers. Confirm the quantity and select **Dispatch driver**.
3. At pickup, load the matching product and packaging, then close the trunk. The driver waits until the complete load is present. In the motor pool, the driver calls the vehicle lift if it is on another floor.
4. At a property, unload the van at the bay yourself or assign a Handler. Rack work is a separate job. At a dealer, the driver transfers the ordered stock directly and waits if the dealer runs out of space.

The clipboard shows the current step and remaining quantity. **Cancel delivery** ends the assignment and leaves the remaining cargo in the van.

After a completed run, select **Repeat last** on the same driver's clipboard to review the route and exact product variant. The order includes matching cargo already aboard and checks how much more the van can hold. Confirm the new quantity before dispatching.

If loading or unloading stops for 15 seconds, the driver sends one message for that stop. Moving stock restarts the timer. If a dealer stalls at the meeting point, the driver can finish the walk to the dealer. The handoff still requires a clear path and room in the dealer's inventory.

## Oscar’s arcade equipment

Oscar’s warehouse listings appear for the host and guests, subject to the usual rank requirements. Equip either item from the hotbar. The charge strip turns amber as it refills and returns to blue-green with a chime when ready.

| Item | Unlock | Price | In-game primary action |
| --- | --- | ---: | --- |
| Uzi · Rattler | Enforcer I | $12,500 | Hold for continuous fire. After 24 shots it recharges in 1.45 seconds. |
| RPG · Eviction Notice | Kingpin I | $85,000 | Press once per shot. A fresh press is required after the 2.8-second recharge. |

Both items recharge automatically. No separate ammunition purchase is required. A vehicle can flare up and cause a second explosion. Its fire subsides after seven seconds. Ownership, trunk inventory and delivery assignments stay intact. Nearby exposed NPCs can panic and take damage over four seconds, which can be fatal. Fire does not stack on a character who is already burning.

The shop catalogue loads on each player’s machine. Other players can now see the equipped Rattler. The host checks in-game PvP hits, including whether a wall blocks the shot.

---

## Installation

1. Install **MelonLoader 0.7.3** into your *Schedule I* game directory. [MelonLoader 0.7.3](https://github.com/LavaGang/MelonLoader/releases/tag/v0.7.3)
2. Extract **S1API.Forked 3.2.5** into the same directory, keeping its `Mods/` and `Plugins/` folders. [S1API.Forked 3.2.5](https://thunderstore.io/c/schedule-i/p/ifBars/S1API_Forked/v/3.2.5/)
3. Install **MapExpansions 1.6.1** for your game branch to enable the Sublevel Bunker, High Tide Laundry and Brynmore Puffs. [MapExpansions](https://thunderstore.io/c/schedule-i/p/DooDesch/MapExpansions/)
4. Close the game. Extract the [Windows release ZIP](https://github.com/alexanderisgood/Schedule2-Mod/releases/download/v0.1.165/Schedule2-v0.1.165-Windows.zip) into the game folder. Check that the DLL is at `<Schedule I>/Mods/Schedule2.dll`. Remove any older duplicate copies of the mod from `Mods/`.
5. *(Optional AssetBundle Override)* If using a standalone bundle instead of the embedded resource, place `schedule2.bundle` at:
   `<Schedule I>/UserData/Schedule2/schedule2.bundle`

> The DLL includes the artwork. A compatible bundle in `UserData/Schedule2/` takes priority and can hide newer artwork with the same asset names. When a disk bundle lacks required models or icons, the mod falls back to the embedded bundle. The storefront and bunker require authored models.

---

## Building & Testing (Developers)

### Prerequisites

- **.NET SDK 10.0.x** (targeting `netstandard2.1` for `Schedule2` / `Schedule2.Core` and `net10.0` for `Schedule2.Tests`)
- **Git** or the GitHub source archive. The source includes the embedded artwork.
- **Blender 5.3.1** (optional; required only for regenerating 3D models under `assets/blender/`)

### Commands

Run from the repository root:

```bash
# Restore NuGet dependencies (S1API.Forked 3.2.5, MelonLoader 0.7.3, xUnit)
dotnet restore Schedule2.sln

# Build the Release configuration (produces Schedule2.dll)
dotnet build Schedule2.sln --configuration Release --no-restore

# Run pure-C# unit test suite (runs on macOS, Linux CI, and Windows)
dotnet test Schedule2.sln --configuration Release --no-build --verbosity normal

# Regenerate both arcade models and their transparent inventory icons before rebuilding the DLL
blender -b --factory-startup --python-exit-code 1 --python assets/blender/scripts/gen_arcade.py
blender -b --factory-startup --python-exit-code 1 --python assets/blender/scripts/render_arcade.py

# Check authored models and reimported exports, including labels and stair clearance
blender -b --factory-startup --python-exit-code 1 --python assets/blender/scripts/verify_assets.py
```

Open `assets/unity` in Unity and choose **Schedule2 → Check bunker walking routes**. The check uses the imported interior to test round trips from B1 through the B2 landing and into rooms on all three floors with six combinations of agent radius and step height. It leaves the open scene unchanged.

---

## Solution Architecture

- `src/Schedule2.Core/` (`netstandard2.1`): Pure-C# domain models, opioid economy & Hot-Batch math, clinic memory, and the `ScamSession` state machine — zero Unity/S1API/MelonLoader dependencies.
- `src/Schedule2/` (`netstandard2.1`): Links `Schedule2.Core` source directly into a single deployable `Schedule2.dll` and implements MelonLoader/S1API integrations via auto-discovered `ISchedule2Module` modules.
- `tests/Schedule2.Tests/` (`net10.0`): Automated xUnit suite covering economy invariants, Hot-Batch OD probabilities, clinic anti-cheese memory, and minigame state transitions.

See [`CONTRIBUTING.md`](CONTRIBUTING.md), [`docs/DESIGN.md`](docs/DESIGN.md), and [`docs/ART_STYLE_GUIDE.md`](docs/ART_STYLE_GUIDE.md) for full details.
