using System;
using System.Collections.Generic;
using S1API.Entities;
using S1API.Interaction;
using S1API.Logging;
using S1API.Map;
using Schedule2.Minigame;
using UnityEngine;

namespace Schedule2.Clinic
{
    internal static class ClinicLocation
    {
        internal const string DisplayName = "Vance Walk-In";
        private const string MapId = "schedule2:vance_walk_in";
        private static readonly Vector3 ExamOffset = new Vector3(-2.35f, 0.08f, 0.65f);
        private static readonly Vector3 BackOffset = new Vector3(3.2f, 0.08f, -0.15f);
        private static readonly Log Logger = new Log("Schedule2.Clinic");
        private static readonly List<InteractionPrompt> Prompts = new List<InteractionPrompt>();
        private static GameObject? _root;
        private static GameObject? _door;
        private static GameObject? _dropTarget;
        private static InteractionPrompt? _dropPrompt;
        private static ClinicBuilding? _building;
        private static ClinicLandscaping? _landscaping;
        private static ClinicPoppies? _poppies;
        private static string? _dropId;
        private static NPC? _positionedDoctor;
        private static Vector3? _seedDealerSpot;
        private static Vector3? _seedStandSpot;
        private static MapPOI? _seedDealerMarker;
        private static bool _wasAtBackWindow;
        private static ClinicSite? _site;
        private static ClinicSite.Search? _search;
        private static float _nextSiteSearch;
        private static bool _reportedSiteFailure;

        internal static bool IsPlaced => _root != null;
        internal static MapPOI? MapMarker { get; private set; }
        internal static Vector3 BackPosition => _root != null ? _root.transform.TransformPoint(BackOffset) : Vector3.zero;
        internal static bool PlayerIsNearby => Player.Local is { } player && NearClinic(player.Position);
        internal static bool NearClinic(Vector3 position) => _root != null &&
            (_root.transform.position - position).sqrMagnitude < 144;

        internal static string Address => _site?.Address ?? "Westville";
        internal static Vector3? SeedStandPosition => _seedStandSpot ?? _seedDealerSpot;
        internal static MapPOI? SeedMarker => _seedDealerMarker;

        internal static void TickPlacement()
        {
            if (_root != null)
            {
                _building?.TickEntranceDoors();
                return;
            }
            if (Time.unscaledTime < _nextSiteSearch) return;

            _nextSiteSearch = Time.unscaledTime + 5f;
            var search = _search ?? new ClinicSite.Search();
            _search = null;
            if (search.TryFind(out ClinicSite site, out string? reason))
            {
                PlaceAt(site);
                return;
            }
            if (reason == null)
            {
                _search = search;
                _nextSiteSearch = 0;
                return;
            }

            if (!_reportedSiteFailure)
            {
                _reportedSiteFailure = true;
                Logger.Msg($"Vance clinic site unavailable: {reason}.");
            }
        }

        private static void PlaceAt(ClinicSite site)
        {
            Logger.Msg($"Selected {DisplayName} site ({site.Address}) at {site.Position}, yaw {site.Facing.eulerAngles.y:F0}. Entrance {site.Entrance}.");
            try
            {
                Place(site);
                _site = site;
            }
            catch
            {
                ClearSite();
                throw;
            }
        }

        internal static void Refresh(DrVanceNPC? doctor, SeedDealer? dealer)
        {
            if (_site is { } placed && (MapMarker == null || MapMarker.IsRemoved))
            {
                MapMarker = new MapPOIBuilder(MapId)
                    .WithLabel(DisplayName)
                    .WithPosition(placed.Entrance)
                    .WithTextVisibility(MapPOITextVisibility.Always)
                    .Build();
                Logger.Msg($"Registered {DisplayName} on the phone map at {placed.Entrance}.");
            }

            if (doctor != null) PositionDoctor(doctor);
            if (dealer != null) PositionSeedDealer(dealer);
            if (IsPlaced && SeedStandPosition is { } pin &&
                (_seedDealerMarker == null || _seedDealerMarker.IsRemoved))
            {
                _seedDealerMarker = new MapPOIBuilder("schedule2:seed_dealer")
                    .WithLabel("Mara Finch · Seed Stand").WithTextVisibility(MapPOITextVisibility.Always)
                    .WithPosition(pin).Build();
                Logger.Msg($"Registered Mara's seed stand on the phone map at {pin}.");
            }
            if (ClinicModule.State.SecondOpinion)
                OpenBackRoom();
            _poppies?.Refresh();
            RefreshDrop();
        }

        internal static void RefreshDrop()
        {
            string? id = ClinicModule.State.DropId;
            if (id == _dropId) return;
            ClearDrop();
            if (id == null || VanceSupply.CurrentDrop() is not { } drop) return;

            _dropId = id;
            _dropTarget = new GameObject("Vance drop pickup");
            _dropTarget.transform.position = drop.Position + Vector3.up * 0.55f + Vector3.right * 0.6f;
            _dropTarget.AddComponent<SphereCollider>().radius = 0.6f;
            _dropPrompt = BuildPrompt(_dropTarget, "Collect Vance order", () => ScamMinigameUI.ShowNotice(VanceSupply.Claim()));
        }

        internal static void OpenBackRoom()
        {
            if (_door != null && _door.activeSelf)
                _door.SetActive(false);
        }

        internal static void Clear()
        {
            ClearDrop();
            ClearSite();
            _search = null;
            _nextSiteSearch = 0;
            _reportedSiteFailure = false;
        }

        private static void ClearSite()
        {
            _poppies?.Clear();
            _poppies = null;
            foreach (InteractionPrompt prompt in Prompts) prompt.Remove();
            Prompts.Clear();
            MapMarker?.Remove();
            MapMarker = null;
            _seedDealerMarker?.Remove();
            _seedDealerMarker = null;
            _seedDealerSpot = null;
            _seedStandSpot = null;
            if (_root != null) UnityEngine.Object.Destroy(_root);
            _building?.Dispose();
            _landscaping?.Dispose();
            _landscaping = null;
            _root = null;
            _door = null;
            _building = null;
            _positionedDoctor = null;
            _site = null;
        }

        private static void ClearDrop()
        {
            _dropPrompt?.Remove();
            if (_dropTarget != null) UnityEngine.Object.Destroy(_dropTarget);
            _dropTarget = null;
            _dropPrompt = null;
            _dropId = null;
        }

        private static void Place(ClinicSite site)
        {
            _landscaping = new ClinicLandscaping();
            _landscaping.ClearFor(site);
            _root = new GameObject(DisplayName);
            _root.transform.SetPositionAndRotation(site.Position, site.Facing);
            _building = new ClinicBuilding(_root.transform);
            var (door, reception, ledger, counter) = _building.Furnish(site);
            if (_building.HasAuthoredShell) Logger.Msg("Loaded the authored Vance Walk-In storefront.");
            _door = door;
            Prompt(_door, "Ask about the back room", ClinicModule.OpenBusiness);
            Prompt(reception, "Check in at Vance Walk-In", ClinicModule.OpenIntake);
            Prompt(ledger, "Read the exam-room ledger", () => ScamMinigameUI.ShowNotice(VanceSupply.ReadLedger()));
            Prompt(counter, "Speak to Vance about supplies", ClinicModule.OpenBusiness);
            _poppies = new ClinicPoppies(_building);
            _poppies.PlacePrompts();
            if (site.TryFindSeedDealerSpot(out Vector3 spot, out Vector3? stand))
            {
                _seedDealerSpot = spot;
                _seedStandSpot = stand;
                if (stand.HasValue)
                    Prompt(_building.AddSeedStand(stand.Value), "Browse Mara's seeds", () => ScamMinigameUI.OpenSeedDealer());
            }
            else
            {
                // A busy frontage can leave no legal space for a separate stall.
                // Keep the seed counter reachable from VanceCare at the entrance.
                _seedStandSpot = site.Entrance;
            }
        }

        private static void PositionSeedDealer(SeedDealer dealer)
        {
            if (_site is not { } site) return;
            bool host = GameBridge.IsHost;
            bool move = host && _seedDealerSpot is { } target && (dealer.Position - target).sqrMagnitude > .25f;
            if ((move || !dealer.IsVisible) && dealer.IsConscious && !dealer.IsPanicking &&
                !dealer.Dialogue.IsDialogueInProgress && dealer.Supplier?.Status != SupplierStatus.Meeting)
            {
                if (move && _seedDealerSpot is { } spot)
                {
                    dealer.Movement.Warp(spot);
                    dealer.Movement.FaceDirection(site.Facing * Vector3.back);
                }
                if (!dealer.IsVisible) GameBridge.ShowClinicContact(dealer, networked: host);
            }
        }

        private static void PositionDoctor(DrVanceNPC doctor)
        {
            if (_root == null) return;
            bool host = GameBridge.IsHost;
            if (!host && doctor.IsVisible) return;
            if (doctor.Supplier?.Status == SupplierStatus.Meeting)
            {
                _positionedDoctor = null;
                return;
            }
            // S1API hides idle suppliers on each client shortly after the network spawn,
            // even if the host already placed and showed both contacts before this join.
            if (!host)
            {
                if (CanPosition(doctor)) GameBridge.ShowClinicContact(doctor, networked: false);
                return;
            }

            bool backWindow = ClinicModule.State.SecondOpinion && !ClinicModule.Open;
            Vector3 destination = _root.transform.TransformPoint(backWindow ? BackOffset : ExamOffset);
            bool relocated = (doctor.Position - destination).sqrMagnitude > 0.36f;
            if (!relocated && doctor.IsVisible && ReferenceEquals(_positionedDoctor, doctor) && backWindow == _wasAtBackWindow)
                return;
            if (!CanPosition(doctor)) return;

            if (relocated)
                doctor.Movement.Warp(destination);
            doctor.Movement.FaceDirection(_root.transform.TransformDirection(Vector3.back));
            // The native supplier lifecycle hides idle suppliers. Vance also works a fixed clinic shift.
            if (!doctor.IsVisible) GameBridge.ShowClinicContact(doctor);
            if (!ReferenceEquals(_positionedDoctor, doctor) || backWindow != _wasAtBackWindow)
                Logger.Msg($"Dr. Vance at {(backWindow ? "the back window" : "the exam room")}: {doctor.Position}, visible {doctor.IsVisible}.");
            _positionedDoctor = doctor;
            _wasAtBackWindow = backWindow;
        }

        private static bool CanPosition(DrVanceNPC doctor) =>
            !ScamMinigameUI.AppointmentInProgress && doctor.IsConscious && !doctor.IsPanicking &&
            !doctor.Dialogue.IsDialogueInProgress;

        private static void Prompt(GameObject obj, string label, Action action) => Prompts.Add(BuildPrompt(obj, label, action));

        private static InteractionPrompt BuildPrompt(GameObject obj, string label, Action action) =>
            InteractionPrompt.CreateBuilder(obj).WithMessage(label).WithRange(2.75f)
                .WithPriority(5).OnInteractionStarted(action).Build();
    }
}
