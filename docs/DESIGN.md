# Schedule 2 — Game Design Reference

**Target Game:** *Schedule I* (TVGS / Unity — Mono & IL2CPP via `MelonLoader 0.7.3` + `S1API.Forked 3.2.5`)  
**Design Goal:** Expand Hyland Point with a vanilla-authentic five-tier opioid economy, a shady clinic doctor arc, and a tense four-phase prescription-scam minigame.

---

## 1. Five-Tier High-Addictiveness Opioid Progression

All five opioids share a custom `Opioid` `ProductKind` (`schedule2:opioid`) and integrate with *Schedule I*'s Product Manager, dealers, customer deals, packaging, and mixing flows.

| Tier | Enum (`OpioidTier`) | Product ID | Rank Gate (`FullRank`) | Region | Base Price (Range) | Addictiveness | Primary Source |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **1** | `Codeine` | `schedule2:codeine` | `Hoodlum I` | Westville | `$42` (`$35–$50`) | **`0.62`** | Clinic Scam (Easy) |
| **2** | `Percs` | `schedule2:percs` | `Peddler III` | Westville -> Downtown | `$92` (`$75–$110`) | **`0.74`** | Clinic Scam (Medium) |
| **3** | `Morphine` | `schedule2:morphine` | `Hustler II` | Downtown | `$165` (`$140–$190`) | **`0.84`** | Clinic Scam (Hard) / Vance Backroom |
| **4** | `Heroin` | `schedule2:heroin` | `Enforcer I` | Docks | `$260` (`$220–$300`) | **`0.92`** | Vance Dead-Drop + Chemistry Station |
| **5** | `Fentanyl` | `schedule2:fentanyl` | `Block Boss I` | Suburbia -> Uptown | `$410` (`$340–$480`) | **`0.98`** | Vance Elite Stash + Chemistry Station |

### High Addictiveness & Repeat Buyers
- Every tier enforces `0.60 <= BaseAddictiveness <= 1.0` and strictly increases per tier (`0.62 -> 0.74 -> 0.84 -> 0.92 -> 0.98`).
- Hooked opioid buyers exhibit higher restock cadence (`RepeatRestockMultiplier`) and steeper relationship penalties (`-0.35`) when deliveries are missed or buyers are scared off.

---

## 2. Dual Balance System

Schedule 2 prevents runaway opioid farming by pairing **supply scarcity** with **social/prestige dual gating**:

### A. Dual Gates (`OpioidEconomyRules.CanAccessTier`)
Unlocking higher tiers requires advancing Hyland Point rank **and** building trust with both Dr. Vance (`vanceTrust`) and your recruited dealer network (`dealerTrust`):
- **Codeine:** `Hoodlum I`, `vanceTrust >= 0`, `dealerTrust >= 0`
- **Percs:** `Peddler III`, `vanceTrust >= 15`, `dealerTrust >= 10`, `completedScams >= 1`
- **Morphine:** `Hustler II`, `vanceTrust >= 35`, `dealerTrust >= 25`, `completedScams >= 2`
- **Heroin:** `Enforcer I`, `"Second Opinion"` quest completed, `vanceTrust >= 55`, `dealerTrust >= 50`
- **Fentanyl:** `Block Boss I`, `"Second Opinion"` quest completed, `vanceTrust >= 80`, `dealerTrust >= 75`

### B. Supply Scarcity & Prescription Audit Heat
- **Base Clinic Yields (`1x` standard / `2x` bumped):** `Codeine = 2 / 4` bottles, `Percs = 2 / 4` bottles, `Morphine = 1 / 2` ampoules.
- **Daily Cap:** Maximum `2` clinic scripts per in-game day (`MaxClinicScriptsPerDay = 2`).
- **Per-Tier Cooldowns:** `Codeine = 12h`, `Percs = 18h`, `Morphine = 24h`.
- **Prescription Audit Heat (`0..100`):** Redeeming `Percs` (`+15`) or `Morphine` (`+25`) raises Audit Heat (decays `-15` per elapsed day). At `AuditHeat >= 60`, initial clinic suspicion increases by `+20` and police patrol intensity increases on clinic exit.
- **Supplier Order Ceiling:** Act II wholesale order limits scale monotonically with `vanceTrust` and rank (`$300` base up to `$2,500` max).

---

## 3. Hot-Batch OD & Purity Math (Tiers 4–5)

Mixing **Heroin** or **Fentanyl** creates a risk-reward balance between **Potency (`purityRatio`)** and **Cut Safety (`cutSafety`)**:

- **Tiers 1–3 (`Codeine`, `Percs`, `Morphine`):** Always `0.0` OD probability.
- **Price Multiplier:** `0.70 + 0.75 * purityRatio` (scales `0.70x` to `1.45x`).
- **Safe Purity Thresholds:**
  - `Heroin`: safe threshold `0.75`, base scale `0.38` (`+0.25` police heat spike on OD).
  - `Fentanyl`: safe threshold `0.60`, base scale `0.65` (`+0.45` police heat spike + police alert on OD).
- **Quadratic OD Formula:** Above the safe threshold (`excess = (purityRatio - threshold) / (1 - threshold)`):
  `OdProbability = Clamp(baseScale * excess^2 * (1 - 0.50 * cutSafety), 0.0, 0.85)`
- **Consequences on OD:** Triggers `LawController.ChangeIntensity(heatSpike)`, calls police on Fentanyl alerts, applies a `48h` local buyer scare cooldown, drops buyer relationship (`-0.5`), and damages the player (`-25 HP`) if self-consumed.

---

## 4. Vance Clinic & Dr. Martin Vance, MD

- **Location (`Vance Walk-In Pain & Wellness`)** uses a clear site near the Westville Corner Store when available, with the West Gas-Mart and other Westville landmarks as fallbacks. It has a waiting room, exam room, and locked back storage room. The `VanceCare` phone app shows entrance coordinates, suspicion, audit heat, cooldowns, and clinic hours (`08:00–18:00`).
- **Act I — The Mark (`Hoodlum I`–`Hustler I`):** Visit during business hours and run the Doctor Scam minigame.
- **Act II — `"Second Opinion"` (`Hustler II`+ after 3 scams or finding the Exam Desk clue):** Confront or bribe Dr. Vance to flip him into an `NPCSupplier` (`DrVanceNPC`), unlocking dead-drops, precursor items (`acetic_precursor`, `synthetic_precursor`, `cutting_agent`), Chemistry Station recipes, and the Back Storage Door. Act I clinic scams remain replayable alongside Act II supply runs.

---

## 5. Four-Phase Doctor Scam Minigame

All clinic memory, suspicion, and scam state transitions live in `Schedule2.Core` (`ClinicMemoryState`, `ScamSession`) and persist per save slot via `ClinicSaveData`.

1. **Phase 1 — Intake & Cover Story:**
   - Choose target tier (`Codeine`, `Percs`, `Morphine`) and an ailment cover story (at least 6 distinct ailments in `AilmentDatabase`).
   - Initial `SessionSuspicion = CarryoverSuspicion + BaseTierSuspicion` (`5` / `15` / `25`), plus anti-cheese penalties:
     - Same ailment reused within `48h`: `+25` suspicion.
     - Wearing a `FlaggedOutfitSignature` while `OutfitFlagged == true`: `+30` suspicion (changing clothes clears the flag with `0` penalty).
     - `AuditHeat >= 60`: `+20` suspicion.
2. **Phase 2 — Diagnostic Interrogation:**
   - Timed rapid-fire questions (`3` for Codeine, `4` for Percs, `5` for Morphine) with an EKG heartbeat meter that accelerates with suspicion.
   - `ConsistencyTrap` (e.g., swapped side/timeline): truthful correction `-5`, agreeing `+35`.
   - `MedicalRedHerring`: drug-seeker bait spikes `+40` unless `Corruptibility >= 70` (`-5`).
   - `ClinicalDetail`: accurate match `-5`, mismatch `+20`.
   - Question timeout: `+20` suspicion. Reaching `SessionSuspicion >= 100` causes an immediate `Busted` exit.
3. **Phase 3 — Physical Exam Timing Bluff:**
   - Moving cursor across an exam timing bar with tier-narrowing sweet spots (`Codeine = 0.24`, `Percs = 0.16`, `Morphine = 0.11`).
   - **Fake-Out Feints:** `0` on Codeine, `1` on Percs, `1–2` on Morphine. Flinching during a feint adds `+40` suspicion; holding still adds `0` and proceeds to the real check.
   - Real check hit inside sweet spot: `-5` suspicion; miss/timeout: `+20` suspicion.
4. **Phase 4 — Script Pad Risk Check:**
   - **Take Standard (`1x`):** Safe `1x` yield, `+10` trust, `CarryoverSuspicion = SessionSuspicion * 0.25`.
   - **Bump Script (`2x`):** Skill check inside dynamic window `max(0.08, 0.28 - 0.002 * SessionSuspicion - 0.05 * tierIndex)`. Success gives `2x` yield, `+5` corruptibility, `+8` trust. Failure triggers `ForgeryCaught` (`0x` yield, `48h` clinic ban, `OutfitFlagged = true`, `+35` audit heat, and `PoliceTipOff = true`).
