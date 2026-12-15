using System;
using S1API.Entities;
using S1API.Interaction;
using S1API.Vehicles;
using Schedule2.Core.Logistics;
using Schedule2.Logistics;
using UnityEngine;
using static Schedule2.Properties.BunkerGarage;

namespace Schedule2.Properties
{
    internal sealed partial class BunkerVehicleLift : IDisposable
    {
        private const float DoorTime = .85f;
        private const float DoorHeight = 2.78f;
        private const float HalfWidth = BunkerGarageSite.LiftWidth / 2f;
        private const float HalfLength = BunkerGarageSite.LiftLength / 2f;
        private readonly BunkerGarageSite _site;
        private readonly Transform _shaft;
        private readonly Transform _deck;
        private const int Stops = GarageLayout.Floors + 1;
        private const int Panels = GarageLayout.Floors * 2 + 1;
        private readonly Transform[] _turntables = new Transform[Stops];
        private readonly Transform[] _frames = new Transform[Stops];
        private float _yaw, _requestedYaw, _turnStart, _turnSweep;
        private int _destination;
        private Quaternion _cargoRotation;
        private readonly Shutter[][] _gates = new Shutter[Stops][];
        private static readonly Color Locked = new(1f, .28f, .18f);
        private static readonly Color Busy = new(1f, .68f, .16f);
        private static readonly Color Ready = new(.37f, 1f, .61f);
        private static readonly Color Callable = new(.51f, .8f, 1f);
        private readonly Material[] _signals = new Material[Panels];
        private readonly Transform[] _promptAnchors = new Transform[Panels];
        private readonly string?[] _captions = new string?[Panels];
        private readonly GameObject[] _panels = new GameObject[Panels];
        private readonly InteractionPrompt?[] _controls = new InteractionPrompt?[Panels];
        private readonly UnityEngine.UI.Text?[] _displays = new UnityEngine.UI.Text?[Panels];
        private readonly Transform[] _keys = new Transform[Stops];
        private readonly InteractionPrompt?[] _inside = new InteractionPrompt?[Stops];
        private float _blockedUntil;
        private readonly Collider? _collider;
        private Rigidbody? _cargo;
        private Component? _cargoVehicle;
        private bool? _cargoSimulation;
        private Vector3 _cargoOffset;
        private Component? _reservation;
        private float _reservedUntil;
        private Action? _onLanding;
        private bool _wasKinematic;
        private bool _owned;
        private int _stop;
        private float _elapsed;
        private Motion _motion;
        private (bool Owned, Motion Phase, int Stop, bool Reserved, bool Blocked)? _panelState;
#if GARAGE_PLAYTEST
        internal string BoardingCheck { get; private set; } = "No vehicle checked yet.";
#endif
        private enum Motion { Idle, Closing, Moving, Turning, Opening }

        internal BunkerVehicleLift(BunkerGarage garage, Transform root, Vector2 entranceHalfSize,
            Material steel, Material yellow, Material paint, Material slate)
        {
            _site = garage.Site;
            _shaft = Child(root, "Vehicle lift", _site.Surface, _site.Facing);
            _deck = Child(_shaft, "Moving vehicle platform", Vector3.zero);
            _collider = Box(_deck, "Vehicle lift deck", new Vector3(0f, -.09f, 0f),
                new Vector3(BunkerGarageSite.LiftWidth - .025f, .18f, BunkerGarageSite.LiftLength - .025f), steel)
                .GetComponent<Collider>();
            var platform = new Details();
            var console = Child(_deck, "Vehicle lift destinations", new Vector3(HalfWidth - .16f, 1.22f, 0f),
                Quaternion.Euler(0f, 90f, 0f));
            platform.Block(steel, new Vector3(HalfWidth - .10f, 1.31f, 0f), new Vector3(.11f, 2.62f, .20f));
            Box(console, "Control rail", Vector3.zero, new Vector3(3.06f, .52f, .12f), steel, solid: false);
            garage.PlatformLight(_deck, new Vector3(HalfWidth - .19f, 2.47f, 0f));
            _frames[0] = _shaft;
            var trims = new Details[Stops];
            for (int stop = 0; stop < Stops; stop++)
            {
                string name = GarageLayout.Landing(stop);
                float x = (stop - 1.5f) * .75f;
                var key = Child(console, name, new Vector3(x, 0, -.09f));
                _keys[stop] = Box(key, name + " selection", Vector3.zero, new Vector3(.66f, .42f, .06f), steel);
                Sign(key, "Destination", new Vector3(0f, .067f, -.052f), Quaternion.identity,
                    new Vector2(.57f, .18f), name.ToUpperInvariant(), steel);
                Box(key, "Button", new Vector3(0f, -.112f, -.055f), new Vector3(.23f, .088f, .05f), yellow, solid: false);
                trims[stop] = new Details();
                _gates[stop] = new Shutter[stop == 0 ? 1 : 2];
                if (stop == 0) continue;
                // Only a docked car can turn. Every other aperture stays aligned with the shaft.
                var table = _turntables[stop] = garage.Turntable(stop);
                var frame = _frames[stop] = Child(table, name + " landing", Vector3.zero, _site.Facing);
                foreach (float side in new[] { -1f, 1f })
                {
                    Box(frame, "Shaft side guard", new Vector3(side * (HalfWidth + .09f), .49f, 0f),
                        new Vector3(.14f, .98f, BunkerGarageSite.LiftLength - .16f), steel);
                    Box(frame, "Top rail", new Vector3(side * (HalfWidth + .09f), 1.01f, 0f),
                        new Vector3(.20f, .10f, BunkerGarageSite.LiftLength - .10f), yellow);
                }
            }
            foreach (float side in new[] { -1f, 1f })
            {
                platform.Block(yellow, new Vector3(side * (HalfWidth - .23f), .013f, 0f),
                    new Vector3(.12f, .02f, BunkerGarageSite.LiftLength - .15f));
                platform.Block(slate, new Vector3(side * .91f, .005f, 0f), new Vector3(.72f, .01f, 8.1f));
                platform.Block(paint, new Vector3(side * 1.66f, .009f, 0f), new Vector3(.085f, .015f, 8.1f));
                for (int i = 0; i < 9; i++)
                    platform.Block(yellow, new Vector3((i - 4) * .53f, .016f, side * (HalfLength - .12f)),
                        new Vector3(.28f, .024f, .12f), Quaternion.Euler(0f, side * 20f, 0f));
                foreach (float depth in new[] { -2.20f, 2.20f })
                {
                    Box(_shaft, "Platform guide rail", new Vector3(side * (HalfWidth - .015f), (Height(1) + BunkerGarageSite.WallHeight) * .5f, depth),
                        new Vector3(.09f, -Height(1) - BunkerGarageSite.WallHeight + .18f, .17f), steel, solid: false);
                    platform.Block(yellow, new Vector3(side * (HalfWidth - .065f), -.19f, depth),
                        new Vector3(.11f, .23f, .34f));
                }
            }
            platform.Install(garage, _deck, "Platform fittings");
            for (int index = 0; index < _panels.Length; index++)
            {
                int stop = PanelStop(index);
                var landing = _frames[stop];
                var fittings = trims[stop];
                float side = index != 0 && index % 2 == 0 ? -1f : 1f;
                _gates[stop][side > 0 ? 0 : 1] = Gate(garage, fittings, landing, "Vehicle shutter",
                    side * (HalfLength + .08f), steel, slate, yellow);
                var facing = Quaternion.Euler(0f, side > 0f ? 180f : 0f, 0f);
                float signalZ = stop == 0 ? entranceHalfSize.y + .27f : HalfLength + .27f;
                float signalY = stop == 0 ? 3.30f : DoorHeight + .14f;
                // Keep each material on its two lenses through scene loading. Unity can
                // unload spare materials that only a managed state table references.
                _signals[index] = garage.LampFinish($"Vehicle lift lamps {index}", Locked);
                for (int i = 0; i < 2; i++)
                {
                    var centre = new Vector3(i == 0 ? -2.23f : 2.23f, signalY, side * signalZ);
                    Box(landing, "Indicator surround", centre - Vector3.forward * (side * .036f),
                        new Vector3(.68f, .19f, .06f), steel, solid: false);
                    Box(landing, "Lift indicator", centre,
                        new Vector3(.61f, .125f, .05f), _signals[index], solid: false);
                }
                if (stop > 0)
                    Sign(landing, "Vehicle lift header", new Vector3(0f, signalY, side * signalZ),
                        facing, new Vector2(2.20f, .28f), $"B{stop}  /  VEHICLE LIFT", steel);
                // Terrain cells vary in size. Keep the surface controls on the face of the jamb.
                // Keep the garage posts alongside the shutter tracks. A post out in
                // the aisle catches the van's front corner as it backs into line.
                float width = stop == 0 ? Mathf.Max(HalfWidth + .55f, entranceHalfSize.x - .32f) : GarageLayout.CallStationX;
                float depth = stop == 0 ? Mathf.Max(HalfLength + 1.13f, entranceHalfSize.y + .23f) : GarageLayout.CallStationZ;
                var panel = Child(landing, "Landing call station", new Vector3(side * width, 1.30f, side * depth),
                    facing);
                // Ground the post and fasten the raised nameplate to the hood.
                fittings.Block(steel, panel.localPosition + facing * new Vector3(0f, -1.266f, .025f),
                    new Vector3(.36f, .07f, .33f), facing);
                fittings.Block(steel, panel.localPosition + facing * new Vector3(0f, .395f, -.045f),
                    new Vector3(.31f, .18f, .08f), facing);
                Box(panel, "Call station pedestal", new Vector3(0f, -.68f, .025f), new Vector3(.13f, 1.20f, .19f), steel);
                Box(panel, "Protective hood", new Vector3(0f, .31f, -.055f), new Vector3(.62f, .065f, .27f), yellow, solid: false);
                _panels[index] = Box(panel, "Control housing", Vector3.zero, new Vector3(.56f, .61f, .16f), steel).gameObject;
                _promptAnchors[index] = Child(panel, "Call prompt", new Vector3(0f, .72f, -.13f));
                _displays[index] = Sign(panel, "Lift control display", new Vector3(0f, .06f, -.093f),
                    Quaternion.identity, new Vector2(.49f, .21f), "CALL", steel);
                Box(panel, "Call button", new Vector3(0f, -.159f, -.09f), new Vector3(.15f, .11f, .045f),
                    yellow, solid: false);
                Sign(panel, "Landing designation", new Vector3(0f, .46f, -.09f), Quaternion.identity,
                    new Vector2(.63f, .20f), stop == 0 ? "STREET" : $"B{stop} LIFT", steel);
            }
            for (int stop = 0; stop < Stops; stop++)
                trims[stop].Install(garage, _frames[stop], GarageLayout.Landing(stop) + " lift fittings");
        }

        private static int PanelStop(int index) => (index + 1) / 2;
        private float Height(int stop) => _site.Landing(stop).y - _site.Surface.y;
        internal bool IsMoving => _motion is Motion.Moving or Motion.Turning;
        internal Quaternion BoardingFacing => _deck.rotation;
        internal bool InShaft(Vector3 position)
        {
            int floor = _site.FloorAt(position);
            if (floor == 0) return _site.IsLiftShaft(position);
            var delta = _frames[floor].InverseTransformPoint(position);
            return Mathf.Abs(delta.x) < HalfWidth && Mathf.Abs(delta.z) < HalfLength;
        }
        internal string DispatchStatus => !_owned ? "Locked" : Time.unscaledTime < _blockedUntil ? "Blocked" :
            _motion switch
            {
                Motion.Moving => $"Going to {GarageLayout.Landing(_destination)}",
                Motion.Turning => "Aligning turntable",
                Motion.Closing => "Doors closing",
                Motion.Opening => "Doors opening",
                _ => Reserved ? "In use" : _stop == 0 ? "At street level" : $"At B{_stop}"
            };
        internal bool Carries(Component car) => _cargoVehicle != null && _cargoVehicle == car;
        private bool Reserved => _remote != null || _reservation != null && (_motion != Motion.Idle || Time.unscaledTime < _reservedUntil);

        internal bool ReadyFor(Component car, int landing, float? approachYaw = null)
        {
            if ((uint)landing >= Stops || !_owned || Reserved && _reservation != car) return false;
            if (_motion != Motion.Idle)
            {
                if (_reservation == car) Reserve(car);
                return false;
            }
            if (_reservation != car || _stop != landing)
            {
                // The approaching van may already have its bumper over the lip. Require full
                // containment only when closing the shutters, while still checking other vehicles.
                var approaching = _stop == landing ? BodyOf(car) : null;
                if (!VehicleOnDeck(out var occupant, approaching) || occupant != null) return false;
                if (_stop != landing && DeckOccupied()) return false;
            }
            if (!Reserve(car)) return false;
            if (_stop == landing)
            {
                if (landing == 0 || !approachYaw.HasValue ||
                    Mathf.Abs(GarageLayout.ShortTurn(_yaw, approachYaw.Value)) < .1f) return true;
                if (!VehicleOnDeck(out var existing) || existing != null || !SweepClear()) return false;
            }
            Start(landing, approachYaw ?? 0f, empty: true);
            return false;
        }

        internal bool SendVehicle(Component car, int destination, float? bayYaw = null)
        {
            if ((uint)destination >= Stops || !Reserve(car) || _motion != Motion.Idle || _stop == destination || BodyOf(car) is not { } body ||
                !VehicleOnDeck(out var cargo, docking: body) || cargo != body) return false;
            SecureVehicle(body, car);
            float yaw = bayYaw.HasValue && destination > 0
                ? GarageLayout.DockYaw(_site.Facing.eulerAngles.y, bayYaw.Value,
                    Vector3.Dot(car.transform.forward, _deck.forward) >= 0f) : 0f;
            Start(destination, yaw);
            return true;
        }

        private bool Reserve(Component car)
        {
            if (!_owned || (Reserved && _reservation != car)) return false;
            _reservation = car;
            _reservedUntil = Time.unscaledTime + 4f;
            return true;
        }

        internal void Release(Component car)
        {
            if (_reservation == car)
            {
                _reservedUntil = 0f;
                if (_motion == Motion.Idle) _reservation = null;
            }
        }

        internal bool DeferExit(Component car, Action exit)
        {
            if (_reservation != car || _motion == Motion.Idle) return false;
            _onLanding = exit;
            return true;
        }

        private readonly struct Shutter
        {
            internal readonly Transform Gate;
            internal readonly Transform Curtain;

            internal Shutter(Transform gate, Transform curtain)
            {
                Gate = gate;
                Curtain = curtain;
            }
        }

        private Shutter Gate(BunkerGarage garage, Details fittings, Transform parent, string name, float z,
            Material steel, Material slate, Material yellow)
        {
            float side = Mathf.Sign(z);
            var frame = Child(parent, name + " frame", new Vector3(0f, 0f, z),
                Quaternion.Euler(0f, side > 0f ? 0f : 180f, 0f));
            foreach (float x in new[] { -HalfWidth - .12f, HalfWidth + .12f })
            {
                Box(frame, "Shutter track", new Vector3(x, DoorHeight * .5f, 0f),
                    new Vector3(.18f, DoorHeight, .24f), steel, solid: false);
                // Echo the diagonal markings on the Pump 03 jambs. Keep them on the
                // fixed tracks so the opening is legible with the curtain rolled up.
                Vector3 across = frame.localRotation * new Vector3(.16f, Mathf.Sign(x) * .08f, 0f);
                Vector3 up = Vector3.up * .12f;
                foreach (float y in new[] { .42f, .65f, 2.08f, 2.31f })
                {
                    Vector3 a = frame.localPosition + frame.localRotation * new Vector3(x, y, .124f) - (across + up) * .5f;
                    fittings.Quad(yellow, a, a + across, a + across + up, a + up);
                }
            }
            Box(frame, "Shutter motor housing", new Vector3(0f, DoorHeight + .14f, 0f),
                new Vector3(BunkerGarageSite.LiftWidth + .42f, .28f, .34f), steel, solid: false);
            var gate = Child(parent, name, new Vector3(0f, 0f, z));
            // Roll the collision volume up with the panel. A full-height
            // translating collider would enter the next garage while opening.
            var curtain = Child(gate, "Roll-up curtain", Vector3.zero);
            var barrier = curtain.gameObject.AddComponent<BoxCollider>();
            barrier.center = Vector3.up * (DoorHeight * .5f);
            barrier.size = new Vector3(BunkerGarageSite.LiftWidth + .14f, DoorHeight, .13f);
            Box(curtain, "Steel shutter", barrier.center, barrier.size, slate, solid: false, castsShadow: true);
            var ribs = new Details();
            for (int i = 0; i < 10; i++)
                ribs.Block(steel, new Vector3(0f, .32f + i * .24f, 0f),
                    new Vector3(BunkerGarageSite.LiftWidth, .046f, .17f));
            ribs.Install(garage, curtain, "Shutter slats");
            Box(gate, "Safety edge", new Vector3(0f, .09f, 0f),
                new Vector3(BunkerGarageSite.LiftWidth, .15f, .20f), yellow, solid: false);
            return new Shutter(gate, curtain);
        }

        internal void Refresh(bool owned)
        {
            if (owned && !_owned && _motion == Motion.Idle && GameBridge.IsHost)
            {
                _elapsed = 0f;
                _motion = Motion.Opening;
            }
            _owned = owned;
            bool blocked = owned && Time.unscaledTime < _blockedUntil;
            // Include both timers in the snapshot so a stationary lift still
            // becomes callable when a reservation or obstruction expires.
            bool reserved = Reserved;
            var stateNow = (owned, _motion, _stop, reserved, blocked);
            if (_panelState is { } previous && previous == stateNow) return;
            for (int i = 0; i < _controls.Length; i++)
            {
                int level = PanelStop(i);
                var prompt = _controls[i] ??= InteractionPrompt.CreateBuilder(_panels[i])
                    .WithDisplayLocation(_promptAnchors[i])
                    .WithMessage("Vehicle lift").WithRange(2.75f).WithPriority(8).WithoutAngleLimit()
                    .OnInteractionStarted(() => Press(level, false)).Build();
                string action = !owned ? "Motor pool locked" : reserved && _remote?.Driver != false ? "Delivery driver using lift" :
                    reserved || _motion != Motion.Idle ? "Vehicle lift in use" :
                    _stop != level ? $"Call lift to {GarageLayout.Landing(level)}" : "Vehicle lift ready";
                if (prompt.Message != action) prompt.SetMessage(action);
                var state = owned && _motion == Motion.Idle && !reserved && _stop != level
                    ? InteractionPromptState.Default : InteractionPromptState.Label;
                if (prompt.State != state) prompt.SetState(state);
                UpdateIndicators(i, level, blocked, reserved);
            }
            for (int i = 0; i < Stops; i++)
            {
                int level = i;
                var cabin = _inside[i] ??= InteractionPrompt.CreateBuilder(_keys[i].gameObject)
                    .WithDisplayLocation(_keys[i]).WithMessage($"Go to {GarageLayout.Landing(i)}")
                    .WithRange(2.40f).WithPriority(10).WithoutAngleLimit()
                    .OnInteractionStarted(() => Press(level, true)).Build();
                var state = owned && _motion == Motion.Idle && !reserved && i != _stop
                    ? InteractionPromptState.Default : InteractionPromptState.Disabled;
                if (cabin.State != state) cabin.SetState(state);
            }
            _panelState = stateNow;
        }

        private void UpdateIndicators(int index, int level, bool blocked, bool reserved)
        {
            string caption = !_owned ? "LOCKED" : blocked ? "BLOCKED" : _motion switch
            {
                Motion.Turning => "TURN",
                Motion.Closing => _stop == level ? "CLOSING" : "WAIT",
                Motion.Moving => _destination > _stop ? "DOWN" : "UP",
                Motion.Opening => _stop == level ? "OPENING" : "WAIT",
                _ => reserved ? "BUSY" : _stop == level ? "READY" : "CALL"
            };
            if (_captions[index] == caption) return;
            _captions[index] = caption;
            var color = !_owned || blocked ? Locked : _motion != Motion.Idle || reserved ? Busy :
                _stop == level ? Ready : Callable;
            SetLampColor(_signals[index], color);
            if (_displays[index] is { } display && display != null)
            {
                display.text = caption;
                display.color = color;
            }
        }

        private void Press(int destination, bool inside)
        {
            if (Player.Local is not { } player || !player.IsLocal || destination == _stop) return;
            var button = new LiftPose.Button { From = _stop, To = destination, Inside = inside };
            if (GameBridge.IsHost) Request(player, button);
            else CoopLink.Send(null, LiftChannel, button);
        }

        private bool Aboard(Player player)
        {
            var local = _deck.InverseTransformPoint(player.Position);
            return Mathf.Abs(local.x) < HalfWidth && Mathf.Abs(local.z) < HalfLength && local.y is > -.3f and < 2.3f;
        }

        private bool DeckOccupied()
        {
            foreach (var player in Player.All)
                if (player != null && Aboard(player)) return true;
            return false;
        }

        private void Request(Player sender, LiftPose.Button button)
        {
            if (!_owned || _motion != Motion.Idle || Reserved || !button.Valid(_stop)) return;
            if (button.Inside)
            {
                if (!Aboard(sender)) return;
            }
            else
            {
                bool nearby = false;
                for (int i = 0; i < _panels.Length; i++)
                    if (PanelStop(i) == button.To &&
                        (sender.Position - _panels[i].transform.position).sqrMagnitude < 3.5f * 3.5f) nearby = true;
                if (!nearby) return;
                if (DeckOccupied() || !VehicleOnDeck(out var parked) || parked != null)
                {
                    _blockedUntil = Time.unscaledTime + 2f;
                    return;
                }
            }
            Start(button.To, empty: !button.Inside);
        }

        private bool _emptyCall;

        private void Start(int destination, float yaw = 0f, bool empty = false)
        {
            _destination = destination;
            _emptyCall = empty;
            _requestedYaw = destination == 0 ? 0f : GarageLayout.Normalize(yaw);
            _blockedUntil = _elapsed = _sendAt = 0f;
            _motion = Motion.Closing;
        }

        internal void Tick()
        {
            if (!_owned) return;
            if (!GameBridge.IsHost) { FollowHost(); return; }
            SendPose();
            if (_motion == Motion.Idle) return;
            float dt = Mathf.Min(Time.deltaTime, .07f);
            if (dt <= 0f) return;
            _elapsed += dt;
            switch (_motion)
            {
                case Motion.Closing:
                    if (!VehicleOnDeck(out var body, approaching: _cargo) ||
                        _cargo != null && body != null || _emptyCall && (body != null || DeckOccupied()) || PlayerInDoor())
                    {
                        _blockedUntil = Time.unscaledTime + 2f;
                        ReleaseVehicle();
                        _elapsed = Mathf.Clamp(DoorTime - _elapsed, 0f, DoorTime);
                        _motion = Motion.Opening;
                        break;
                    }
                    CarryVehicle();
                    SetGate(_stop, 1f - Mathf.Clamp01(_elapsed / DoorTime));
                    if (_elapsed < DoorTime) break;
                    if (_cargo == null && body != null) SecureVehicle(body);
                    _elapsed = 0f;
                    if (_stop > 0) BeginTurn();
                    else _motion = Motion.Moving;
                    break;
                case Motion.Turning:
                    if (!SweepClear())
                    {
                        _blockedUntil = Time.unscaledTime + .3f;
                        _elapsed -= dt;
                        break;
                    }
                    float t = Mathf.Clamp01(_elapsed / GarageLayout.TurnSeconds(_turnSweep));
                    RotateDeck(_turnStart + _turnSweep * Mathf.SmoothStep(0f, 1f, t));
                    if (t >= 1f) FinishTurn();
                    break;
                case Motion.Moving:
                    float range = Mathf.Abs(Height(_destination) - Height(_stop));
                    float progress = Mathf.Clamp01(_elapsed / Mathf.Max(3.4f, range / 1.55f));
                    MoveDeck(progress >= 1f ? Height(_destination) :
                        Mathf.SmoothStep(Height(_stop), Height(_destination), progress));
                    if (progress < 1f) break;
                    _stop = _destination;
                    _elapsed = 0f;
                    if (_stop > 0) BeginTurn();
                    else OpenLanding();
                    break;
                case Motion.Opening:
                    SetGate(_stop, Mathf.Clamp01(_elapsed / DoorTime));
                    if (_elapsed >= DoorTime)
                    {
                        _motion = Motion.Idle;
                        var landing = _onLanding;
                        _onLanding = null;
                        landing?.Invoke();
                    }
                    break;
            }
        }

        // A departing turntable returns to zero before vertical movement.
        // Do not lose the target bay orientation on a basement-to-basement trip.
        private float TurnTarget => _stop == _destination ? _requestedYaw : 0f;

        private void BeginTurn()
        {
            _checkTraffic = 0f;
            _turnStart = _yaw;
            _turnSweep = GarageLayout.ShortTurn(_yaw, TurnTarget);
            if (Mathf.Abs(_turnSweep) < .01f) FinishTurn();
            else _motion = Motion.Turning;
        }

        private void FinishTurn()
        {
            RotateDeck(TurnTarget);
            _elapsed = 0f;
            if (_stop == _destination) OpenLanding();
            else _motion = Motion.Moving;
        }

        private void OpenLanding()
        {
            ReleaseVehicle();
            _elapsed = 0f;
            _motion = Motion.Opening;
        }

        private float _checkTraffic;
        private bool _trafficClear;
        private bool SweepClear()
        {
            foreach (var player in Player.All)
            {
                if (player == null) continue;
                var point = _deck.InverseTransformPoint(player.Position);
                if (point.y < -.6f || point.y > 2.7f) continue;
                if (Mathf.Abs(point.x) < HalfWidth && Mathf.Abs(point.z) < HalfLength) continue;
                if (point.x * point.x + point.z * point.z < 6.15f * 6.15f) return false;
            }
            if (Time.unscaledTime < _checkTraffic) return _trafficClear;
            _checkTraffic = Time.unscaledTime + .12f;
            _trafficClear = false;
            foreach (var owned in VehicleRegistry.GetAll())
            {
                if (GameBridge.GetMember(owned, "S1LandVehicle") is not Component car ||
                    car == null || car == _cargoVehicle) continue;
                var point = car.transform.position - _site.Landing(_stop);
                if (Mathf.Abs(point.y) > 2f || point.sqrMagnitude > 9.5f * 9.5f) continue;
                if (BodyOf(car) != _cargo || _cargo == null) return false;
            }
            return _trafficClear = true;
        }

        private void RotateDeck(float yaw)
        {
            var player = Player.Local;
            var point = player == null ? Vector3.zero : _deck.InverseTransformPoint(player.Position);
            _yaw = yaw;
            _deck.localRotation = Quaternion.Euler(0f, yaw, 0f);
            if (_stop > 0) _turntables[_stop].localRotation = _deck.localRotation;
            CarryVehicle();
            Physics.SyncTransforms();
            if (player != null && Mathf.Abs(point.x) < HalfWidth && Mathf.Abs(point.z) < HalfLength &&
                point.y is > -.25f and < 2.25f && player.Transform.GetComponentInChildren<CharacterController>()
                    is { enabled: true } rider)
                rider.Move(_deck.TransformPoint(point) - player.Position);
        }

        private void SetGate(int floor, float open)
        {
            if (_open[floor] == open) return;
            _open[floor] = open;
            float travel = (DoorHeight + .10f) * open;
            foreach (var shutter in _gates[floor])
            {
                var gate = shutter.Gate;
                var point = gate.localPosition;
                point.y = travel;
                gate.localPosition = point;
                shutter.Curtain.localScale = new Vector3(1f, Mathf.Max(.001f, 1f - travel / DoorHeight), 1f);
                gate.gameObject.SetActive(open < .999f);
            }
            Physics.SyncTransforms();
        }

        private bool VehicleOnDeck(out Rigidbody? vehicle, Rigidbody? approaching = null, Rigidbody? docking = null)
        {
            vehicle = null;
            foreach (var owned in VehicleRegistry.GetAll())
            {
                if (!owned.IsPlayerOwned || GameBridge.GetMember(owned, "S1LandVehicle") is not Component car ||
                    car == null) continue;
                var point = _deck.InverseTransformPoint(car.transform.position);
                if (Mathf.Abs(point.x) > HalfWidth + 2.25f || Mathf.Abs(point.z) > HalfLength + 3.75f ||
                    point.y < -.60f || point.y > 1.75f) continue;
                var body = BodyOf(car);
                if (body == null || body == approaching) continue;
                var footprint = WheelFootprint(car, body, out int wheelCount);
                if (footprint.min.x >= HalfWidth || footprint.max.x <= -HalfWidth ||
                    footprint.min.z >= HalfLength + .12f || footprint.max.z <= -HalfLength - .12f)
                    continue;
                bool contained = footprint.min.x > -HalfWidth && footprint.max.x < HalfWidth &&
                    footprint.min.z > -HalfLength && footprint.max.z < HalfLength;
                float speed = Vector3.ProjectOnPlane(body.velocity, Vector3.up).magnitude;
#if GARAGE_PLAYTEST
                BoardingCheck = $"{car.name}: {wheelCount} wheels, bounds {footprint.min:F2} to {footprint.max:F2}, " +
                    $"speed {speed:F3}, contained {contained}, existing occupant {vehicle != null}.";
#endif
                // Dispatch applies its brake before requesting the lift. Secure its van at
                // docking speed as soon as the entire footprint is inside the platform.
                float speedLimit = body == docking ? 2.2f : .4f;
                if (vehicle != null || !contained || !body.isKinematic && speed > speedLimit)
                    return false;
                vehicle = body;
            }
            return true;
        }

        private Bounds WheelFootprint(Component car, Rigidbody body, out int wheelCount)
        {
            // Closing checks run every frame. Sample live wheel positions without
            // constructing a temporary array or retaining a stale vehicle layout.
            wheelCount = 0;
            var footprint = new Bounds();
            foreach (var wheel in GameBridge.ComponentsInHierarchy<WheelCollider>(car.transform))
            {
                var point = _deck.InverseTransformPoint(wheel.transform.position);
                if (wheelCount == 0) footprint = new Bounds(point, Vector3.zero);
                else footprint.Encapsulate(point);
                wheelCount++;
            }
            if (wheelCount < 2) return VehicleFootprint(car, body);
            // Allow for the tyres and the body overhang beyond the two axles.
            footprint.Expand(new Vector3(.76f, 0f, 1.84f));
            return footprint;
        }

        private Bounds VehicleFootprint(Component car, Rigidbody body)
        {
            var footprint = new Bounds(_deck.InverseTransformPoint(body.worldCenterOfMass), Vector3.zero);
            foreach (var part in GameBridge.ComponentsInHierarchy<Renderer>(car.transform))
            {
                if (!part.enabled || !part.gameObject.activeInHierarchy || part is ParticleSystemRenderer) continue;
                var bounds = part.bounds;
                var min = bounds.min;
                var max = bounds.max;
                float y = bounds.center.y;
                footprint.Encapsulate(_deck.InverseTransformPoint(new Vector3(min.x, y, min.z)));
                footprint.Encapsulate(_deck.InverseTransformPoint(new Vector3(min.x, y, max.z)));
                footprint.Encapsulate(_deck.InverseTransformPoint(new Vector3(max.x, y, min.z)));
                footprint.Encapsulate(_deck.InverseTransformPoint(new Vector3(max.x, y, max.z)));
            }
            return footprint;
        }

        private static Rigidbody? BodyOf(Component car) =>
            GameBridge.GetMember(car, "Rb") as Rigidbody ?? car.GetComponentInChildren<Rigidbody>();

        private bool PlayerInDoor()
        {
            foreach (var player in Player.All)
            {
                if (player == null) continue;
                var local = _deck.InverseTransformPoint(player.Position);
                if (Mathf.Abs(local.x) < HalfWidth + .12f &&
                    Mathf.Abs(Mathf.Abs(local.z) - HalfLength) < .39f && Mathf.Abs(local.y) < 2.28f) return true;
            }
            return false;
        }

        private void MoveDeck(float height)
        {
            float difference = height - _deck.localPosition.y;
            var delta = Vector3.up * difference;
            CharacterController? rider = null;
            if (Player.Local is { } player)
            {
                var local = _deck.InverseTransformPoint(player.Position);
                if (Mathf.Abs(local.x) < HalfWidth && Mathf.Abs(local.z) < HalfLength && local.y is > -.25f and < 2.25f)
                {
                    var movement = GameBridge.NativeSingleton("ScheduleOne.PlayerScripts.PlayerMovement");
                    rider = (movement == null ? null : GameBridge.GetMember(movement, "Controller") as CharacterController) ??
                        player.Transform.GetComponentInChildren<CharacterController>();
                }
            }
            if (difference > 0f && rider != null && rider.enabled) rider.Move(delta);
            _deck.localPosition = Vector3.up * height;
            CarryVehicle();
            Physics.SyncTransforms();
            if (difference < 0f && rider != null && rider.enabled) rider.Move(delta);
        }

        private void ReleaseVehicle()
        {
            if (_cargoVehicle != null && _cargoSimulation is { } simulated)
                DispatchNative.SetMember(_cargoVehicle, "IsPhysicallySimulated", simulated);
            if (_cargo != null) _cargo.isKinematic = _wasKinematic;
            _cargo = null;
            _cargoVehicle = null;
            _cargoSimulation = null;
        }

        private void SecureVehicle(Rigidbody body, Component? car = null)
        {
            _cargo = body;
            _wasKinematic = body.isKinematic;
            _cargoOffset = _deck.InverseTransformPoint(body.position);
            _cargoRotation = Quaternion.Inverse(_deck.rotation) * body.rotation;
            _cargoVehicle = car;
            _cargoSimulation = car != null ? GameBridge.GetMember(car, "IsPhysicallySimulated") as bool? : null;
            if (_cargoSimulation == true) DispatchNative.SetMember(car!, "IsPhysicallySimulated", false);
            CarryVehicle();
        }

        private void CarryVehicle()
        {
            if (_cargo == null) return;
            if (!_cargo.isKinematic)
            {
                _cargo.velocity = Vector3.zero;
                _cargo.angularVelocity = Vector3.zero;
                _cargo.isKinematic = true;
            }
            Vector3 position = _deck.TransformPoint(_cargoOffset);
            _cargo.position = position;
            _cargo.rotation = _deck.rotation * _cargoRotation;
            _cargo.transform.SetPositionAndRotation(position, _cargo.rotation);
        }

        public void Dispose()
        {
            ReleaseVehicle();
            foreach (var control in _controls) control?.Dispose();
            foreach (var key in _inside) key?.Dispose();
            if (_collider != null) _collider.enabled = false;
        }
    }
}
