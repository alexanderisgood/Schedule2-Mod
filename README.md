# Schedule 2

Schedule 2 is an unofficial gameplay expansion for *Schedule I*. Meet Dr. Vance in Westville, run a three-floor bunker and hire delivery drivers to move stock between properties and dealers. The mod also adds nine custom products, new equipment and interactive player effects.

**[Download Schedule 2 v0.1.129 for Windows](https://github.com/alexanderisgood/Schedule2-Mod/releases/download/v0.1.129/Schedule2-v0.1.129-Windows.zip)** · [Installation](#installation) · [Release notes and checksums](https://github.com/alexanderisgood/Schedule2-Mod/releases/tag/v0.1.129)

For co-op, update the host and every joining player to v0.1.129 and restart both games. This update gives Unpressed MDMA an amber rock model, smaller collision shape and packaging support at both stations. Back up your save before updating. The packaging checks used simulated slots. In-game verification is pending.

---

## Feature Overview

- **Afterburner** is a $10,000 skateboard at Shred Shack. Its custom deck has a swivelling booster and illuminated charge rails. Press **Left Shift** for a burst, tap **Space** for a normal jump or hold **Space** for 0.35 seconds to launch upwards. You can redirect a burst into a jump. The booster recharges in three seconds. The rider controls movement and other players receive the flames, tilt and trails.
- **Street sales** pay a 5% bonus on successful walk-up offers, rounded to the nearest dollar with a $1 minimum. Contracts and dealer payouts keep their normal rates.
- **City patrols** include two neutral cartel members who circulate between six districts while the cartel is active. They leave scripted encounters to the game. Police inventories get a daily check for missing equipment. One or two officers on foot carry a cosmetic patrol rifle, with assignments rotating each day.

- **Five-Tier Opioid Progression (`Codeine` -> `Percs` -> `Morphine` -> `Heroin` -> `Fentanyl`):**
  - Every opioid features high addictiveness (`0.62` to `0.98`) with monotonic street value and rank progression (`Hoodlum I` through `Block Boss I`).
  - **Dual Balance:** Supply scarcity (daily clinic caps, per-tier cooldowns, Prescription Audit heat, supplier order ceilings) combined with Hyland Point `FullRank` prestige, `vanceTrust`, and `dealerTrust` gates.
  - **Hot-Batch OD & Purity Math:** Mixing Tier 4 (`Heroin`) or Tier 5 (`Fentanyl`) balances sale price (`0.70x–1.45x`) against quadratic overdose risk above safe purity thresholds.
- **Vance Walk-In Pain & Wellness & Dr. Martin Vance, MD:**
  - Find Vance Walk-In on the phone map in Westville, or open `VanceCare` and select **Show on map**. The storefront contains a reception and waiting area, exam room, and locked back storage room.
  - Both players can check in at reception or use **VanceCare → Check in** on site. One person can see Vance at a time. Trust, limits and cooldowns are shared. Each patient pays their own fee and collects their own prescription. The host manages wholesale orders and clinic planters.
  - New Codeine prescriptions come packed. For loose Codeine from an older save, use one Baggie per bottle at a Packaging Station. List **Codeine Syrup** under **Products → Opioids** for orders.
  - Mara Finch sells poppy seeds at her stand outside the clinic once the first Docks or Elite recipe unlocks. There is no additional rank requirement.
  - **Act I (`Hoodlum I`–`Hustler I`):** Scam Dr. Vance during clinic hours (`08:00–18:00`) for Codeine, Percs, and Morphine scripts.
  - **Act II (`"Second Opinion"` Quest at `Hustler II`+):** Flip Dr. Vance into a black-market `NPCSupplier` with dead-drops, precursor sales, and an unlocked Back Storage Door.
- **Four-Phase Doctor Scam Minigame:**
  1. *Intake & Cover Story* (target tier, ailment cover story, 3-visit clinic memory, 48h ailment reuse & outfit disguise checks)
  2. *Diagnostic Interrogation* (timed questions, consistency traps, red herrings, EKG/heartbeat tension)
  3. *Physical Exam Timing Bluff* (moving timing bar with Tier 2–3 fake-out feints)
  4. *Script Pad Risk Check* (walk out clean for `1x` yield or bump the script for `2x` yield at the risk of a 48h ban + police tip-off)
- **Sublevel Bunker** has three underground floors, an eight-bay motor pool and space for 35 employees. Find it on the phone map and ask Ray about it at Ray's Realty. Its price is 40% above the Docks Warehouse price.
- **Delivery Drivers** can take a vehicle you own to a property loading bay or a recruited dealer. Hire a driver through Manny and manage the run on the employee clipboard.
- **Oscar’s arcade equipment** adds the Uzi and RPG with original models, shop icons, animated charge strips, sound effects and vehicle fires.
- **Lab equipment and products** include the Blotter Station and Pill Press. Oscar carries the equipment and supplies. Both players can load or collect a batch. The host keeps the timer and the player interacting with the machine uses their own inventory.
  - **Unpressed MDMA** is the amber rock. Mix it, package it at either Packaging Station or take it to the Pill Press. The pouch marked **Unpressed MDMA Mix** is a press-only batch.
  - **Ecstasy** takes one loose Unpressed MDMA for four tablets in one game hour. Existing press jobs keep their original quantities.
  - **Hustler I** unlocks 2C-B at the Pill Press. Select one Pulse Base for two tablets in one game hour. Oscar no longer sells finished tablets.
  - **Bagman I** unlocks the LSD equipment. Load one Blotter Cartridge at the Blotter Station for three blotters in two game hours.
- **Cartel influence** appears at the bottom of the Contacts map. Each paid customer deal takes one percentage point off influence in the buyer’s home region, down to zero. A bulk handover counts once.
- **Customer groups** appear in Messages for guests too. Everyone can read reviews and check the daily stock list. The host controls posting and price visibility.
- **[Mixing](#mixing)** lets either player make a new product or use Pharmaceutical Cut at a Mixing Station.
- **Customer history** appears under **View addiction by drug** during a handover. Hover or click to see each recorded substance and how its level changed. The host supplies these records in co-op.
- **Mixing Mania** has a host action under **Settings → Schedule 2 → Find Nelson’s call**. With the Uncle Nelson objective active, use it to locate a payphone. It can restore a missing call when the game identifies one clear match. It leaves other calls and quest progress alone.
- **[Player effects](#player-effects)** include five subtle opioid effects, randomised trips for LSD and 2C-B, a rhythm game and a friendship meter.

---

## Mixing

Place an unpackaged product in the first slot and a second loose product in the mixer slot. Each pair makes **one** new unit. The preview shows how much you’ll get. Clear the output slot if it contains another product. Package the finished blend and select it in Products to list it for sale.

| First product | Second product | Blend | Bonus property |
| --- | --- | --- | --- |
| Weed | Unpressed MDMA | Sweet Leaf | Euphoric |
| Weed | Ecstasy | Disco Bud | Energizing |
| Weed | LSD | Moon Garden | Thought-Provoking |
| Weed | 2C-B | Neon Haze | Glowie |
| Shrooms | Unpressed MDMA | Fairy Ring | Bright-Eyed |
| LSD | 2C-B | Kaleidoscope | Electrifying |
| Unpressed MDMA | Ecstasy | Heartbeat | Refreshing |

Both orders give the same blend name for an even, uncut pair. A blend keeps up to eight properties, with the bonus added if there’s room. If the first product is a tablet, collect the unpressed mix and finish the stack at the Pill Press. Repressing preserves the number of units.

**Pharmaceutical Cut** makes two units at half strength per pair. The preview identifies a cut before you start.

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

Enter through Pump 03 on foot. If the service lift is away, call it at the landing. Step clear of the doors and use the panel inside to travel to B1. For vehicles, use the **Bunker Motor Pool** map marker. The vehicle lift leads to the circular garage and the passage to B1.

| Floor | Rooms | Sign stripe |
| --- | --- | --- |
| B1 | Dispatch, receiving, break room and lockers | Teal |
| B2 | West and east labs, washdown and packing | Amber |
| B3 | Bulk stores, supplies, vent plant and maintenance | Red |

Follow the stair signs between floors. When you reach B2 from B1, turn right at the red B3 arrow and cross the landing for the second flight. The host can rename rooms and bays. In the sign editor, clear the name or choose **Reset**, then **Save** to restore the original lettering.

### Sending a delivery

1. Assign the driver a locker and leave cash for wages. As host, select the driver on the clipboard and choose **Select vehicle**.
2. Choose **Set delivery**, then the pickup bay, cargo and drop-off. For eligible products, choose **Dealers** to see recruited dealers. Confirm the quantity and select **Dispatch driver**.
3. At pickup, load the matching product and packaging, then close the trunk. The driver waits until the complete load is present. In the motor pool, the driver calls the vehicle lift if the platform is upstairs.
4. At a property, unload the van at the bay yourself or assign a Handler. Rack work is a separate job. At a dealer, the driver transfers the ordered stock directly and waits if the dealer runs out of space.

The clipboard shows the current step and remaining quantity. **Cancel delivery** ends the assignment and leaves the remaining cargo in the van.

Keep the motor pool lift lane clear. A driver leaving a side bay pulls across the aisle and backs into line with the shutter. If a second van blocks the turn, move it clear of the lane. The driver will resume the job.

## Oscar’s arcade equipment

Visit Oscar at the warehouse in single-player or as the co-op host. Equip either item from the hotbar. The charge strip turns amber as it refills and returns to blue-green with a chime when ready.

| Item | Unlock | Price | In-game primary action |
| --- | --- | ---: | --- |
| Uzi · Rattler | Enforcer I | $12,500 | Hold for continuous fire. After 24 shots it recharges in 1.45 seconds. |
| RPG · Eviction Notice | Kingpin I | $85,000 | Press once per shot. A fresh press is required after the 2.8-second recharge. |

Both items recharge automatically. No separate ammunition purchase is required. A vehicle can flare up and cause a second explosion. Its fire subsides after seven seconds. Ownership, trunk inventory and delivery assignments stay intact. Nearby exposed NPCs can panic and take damage over four seconds, which can be fatal. Fire does not stack on a character who is already burning.

Guest clients can load the item definitions in shared storage. Purchases, actions and effects are currently host-only. The mod does not broadcast its custom effects to guest clients.

---

## Installation

1. Install **MelonLoader 0.7.3** into your *Schedule I* game directory. [MelonLoader 0.7.3](https://github.com/LavaGang/MelonLoader/releases/tag/v0.7.3)
2. Extract **S1API.Forked 3.2.5** into the same directory, keeping its `Mods/` and `Plugins/` folders. [S1API.Forked 3.2.5](https://thunderstore.io/c/schedule-i/p/ifBars/S1API_Forked/v/3.2.5/)
3. Install **MapExpansions 1.6.1** for your game branch to enable the Sublevel Bunker. [MapExpansions](https://thunderstore.io/c/schedule-i/p/DooDesch/MapExpansions/)
4. Close the game. Extract the [Windows release ZIP](https://github.com/alexanderisgood/Schedule2-Mod/releases/download/v0.1.129/Schedule2-v0.1.129-Windows.zip) into the game folder. Check that the DLL is at `<Schedule I>/Mods/Schedule2.dll`. Remove any older duplicate copies of the mod from `Mods/`.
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
