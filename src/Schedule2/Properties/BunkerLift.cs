using System;
using System.Collections.Generic;
using S1API.Entities;
using S1API.Interaction;
using Schedule2.Assets;
using Schedule2.Logistics;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

namespace Schedule2.Properties
{
    internal sealed class BunkerLift : IDisposable
    {
        private const float GateHeight = 2.42f;
        private const float GateTime = .75f;
        private const float TravelTime = 4.5f;
        private const float CarGateZ = 1.32f;
        private const float LandingGateZ = 1.53f;
        private const float GateClearance = .46f;
        private const float CrewLane = .62f;
        private static readonly Color Ready = new(.47f, 1f, .60f);
        private static readonly Color Callable = new(.51f, .80f, 1f);
        private static readonly Color Busy = new(1f, .73f, .32f);
        private static readonly Color Unavailable = new(1f, .37f, .23f);

        private readonly BunkerSite _site;
        private readonly Transform _shaft;
        private readonly Transform _car;
        private readonly Gates[] _landingGates = new Gates[2];
        private readonly Gates _carGate;
        private readonly Light[] _signals = new Light[2];
        private readonly Text?[] _landingReadouts = new Text?[2];
        private readonly List<InteractionPrompt> _prompts = new();
        private InteractionPrompt? _controls;
        private Text? _carReadout;
        private string? _saleMessage;
        private float _price;
        private bool _owned;
        private bool _attached;
        private bool _doorBlocked;
        private int _floor;
        private int _destination;
        private float _elapsed;
        private Motion _motion;
        private CrewPassenger? _crew;

        private enum Motion { Idle, Closing, Moving, Opening }

        private bool Available => _owned && _motion == Motion.Idle && _crew == null && !_doorBlocked;

        internal static bool ModelsReady =>
            BundleLoader.LoadAuthoredPrefab("bunker_lift_car") != null &&
            BundleLoader.LoadAuthoredPrefab("bunker_lift_gate") != null &&
            BundleLoader.LoadAuthoredPrefab("bunker_lift_panel") != null;

        internal BunkerLift(BunkerSite site, Transform parent, Material? concrete, Quaternion modelFacing)
        {
            _site = site;
            _shaft = new GameObject("Service lift shaft").transform;
            _shaft.SetParent(parent, false);
            _shaft.SetPositionAndRotation(site.Position, site.Facing);
            _car = Model("bunker_lift_car", _shaft, modelFacing);
            _carGate = new Gates(_car, 0, CarGateZ, modelFacing);
            var back = new Gates(_car, 0, -CarGateZ, modelFacing);
            back.Open(0f);

            AddCollision(_car, new Vector3(0f, -.10f, 0f), new Vector3(2.92f, .20f, 2.94f));
            AddCollision(_car, new Vector3(0f, 2.50f, 0f), new Vector3(2.92f, .21f, 2.94f));
            float lower = Deck(1);
            for (int side = -1; side <= 1; side += 2)
            {
                AddCollision(_car, new Vector3(side * 1.42f, 1.24f, 0f), new Vector3(.10f, 2.48f, 2.93f));
                Panel("Shaft wall", new Vector3(side * 1.76f, lower / 2, 0f),
                    new Vector3(.53f, -lower + .30f, 3.32f), concrete);
                Panel("Shaft guide", new Vector3(side * 1.52f, lower / 2, .47f),
                    new Vector3(.076f, -lower, .16f), concrete);
            }
            Panel("Shaft back", new Vector3(0f, lower / 2, -1.68f),
                new Vector3(3.20f, -lower + .21f, .25f), concrete);
            Panel("Lower landing header", new Vector3(0f, lower + 2.45f, 1.60f),
                new Vector3(3.21f, .22f, .27f), concrete);
            Panel("Shaft front", new Vector3(0f, (lower + 2.55f) / 2f, 1.67f),
                new Vector3(3.20f, -(lower + 2.55f) + .12f, .27f), concrete);
            for (int side = -1; side <= 1; side += 2)
                Panel("Lower landing jamb", new Vector3(side * 1.51f, lower + 1.20f, 1.60f),
                    new Vector3(.51f, 2.42f, .25f), concrete);

            // Bridge the recess behind the surface call box, inside the angled apron wall.
            Panel("Call panel mount", CallPosition(0) - Vector3.forward * .12f,
                new Vector3(.29f, .48f, .16f), concrete);
            for (int index = 0; index < 2; index++)
            {
                _landingGates[index] = new Gates(_shaft, Deck(index), LandingGateZ, modelFacing);
                _signals[index] = AddLight(_shaft, new Vector3(0f, Deck(index) + 2.28f, 2.05f), 2.8f, .95f);
            }
            var carLight = AddLight(_car, new Vector3(0f, 2.14f, 0f), 4.1f, 2.25f);
            carLight.color = new Color(1f, .89f, .71f);
            _car.localPosition = Vector3.up * Deck(0);
        }

        internal bool Contains(Vector3 worldPosition)
        {
            var point = _shaft.InverseTransformPoint(worldPosition);
            return Mathf.Abs(point.x) < 1.46f && Mathf.Abs(point.z) < 1.47f &&
                point.y > Deck(1) - .12f && point.y < Deck(0) + .35f;
        }

        internal bool BelowSurface(Vector3 worldPosition) =>
            Contains(worldPosition) && _shaft.InverseTransformPoint(worldPosition).y < Deck(0) - .3f;

        internal void Refresh(bool owned, float price, Vector3 playerPosition)
        {
            // Motion changes already refresh the panels in Tick and Start. Between
            // trips only the rider's position or a crew member can change a prompt.
            if (_attached && owned == _owned && (owned || price == _price) && _crew == null)
            {
                if (Available) ShowDeparture(OnDeck(playerPosition));
                return;
            }
            if (!_attached)
            {
                for (int index = 0; index < 2; index++)
                {
                    int stop = index;
                    _prompts.Add(Button(_shaft, $"Lift call panel {stop}", CallPosition(stop),
                            Quaternion.Euler(0f, 180f, 0f), out _landingReadouts[index])
                        .WithMessage("Call lift").WithRange(2.65f)
                        .OnInteractionStarted(() => Call(stop)).Build());
                }
                _controls = Button(_car, "Car controls", new Vector3(1.24f, 1.41f, .02f),
                        Quaternion.Euler(0f, 90f, 0f), out _carReadout)
                    .WithMessage("Step inside the lift").WithRange(2.35f)
                    .OnHovered(RefreshDeparture).OnInteractionStarted(Depart).Build();
                _attached = true;
            }
            if (!owned && (_saleMessage == null || price != _price))
            {
                _price = price;
                _saleMessage = $"For sale · ${price:N0} at Ray's Realty";
            }
            if (!_owned && owned && _motion == Motion.Idle) Advance(Motion.Opening);
            _owned = owned;
            RefreshPanels();
        }

        private void RefreshPanels()
        {
            int other = 1 - _floor;
            if (!_owned)
            {
                Landing(0, "LOCKED", _saleMessage!, Unavailable);
                Landing(1, "LOCKED", _saleMessage!, Unavailable);
                Car("LOCKED", "Lift locked", Unavailable);
            }
            else if (_motion == Motion.Closing)
            {
                Landing(_floor, "CLOSING", "Doors closing", Busy);
                Landing(other, "COMING", "Lift on its way", Busy);
                Car("CLOSING", "Doors closing", Busy);
            }
            else if (_motion == Motion.Moving)
            {
                string direction = _destination == 1 ? "Going down to B1" : "Going up to the surface";
                Landing(_floor, _destination == 1 ? "DOWN" : "UP", direction, Busy);
                Landing(_destination, "ARRIVING", "Lift arriving", Busy);
                Car("MOVING", direction, Busy);
            }
            else if (_doorBlocked)
            {
                Landing(_floor, "BLOCKED", "Stand clear of the doors", Unavailable);
                Landing(other, "BLOCKED", "Lift doors blocked", Unavailable);
                Car("BLOCKED", "Stand clear of the doors", Unavailable);
            }
            else if (_motion == Motion.Opening)
            {
                Landing(_floor, "OPENING", "Doors opening", Busy);
                Landing(other, "WAIT", "Lift in use", Busy);
                Car("OPENING", _floor == 1 ? "B1 · Doors opening" : "Surface · Doors opening", Busy);
            }
            else if (_crew is { } passenger)
            {
                bool blocked = CrewBlocked();
                string label = blocked ? "Make room for staff" :
                    _floor == passenger.Destination ? "Staff leaving the lift" : "Staff boarding the lift";
                Landing(_floor, blocked ? "BLOCKED" : "STAFF", label, blocked ? Unavailable : Busy);
                Landing(other, "STAFF", "Staff using lift", Busy);
                Car(blocked ? "BLOCKED" : "STAFF", label, blocked ? Unavailable : Busy);
            }
            else
            {
                Landing(_floor, "OPEN", _floor == 0 ? "Lift to B1" : "Lift to the surface", Ready);
                Landing(other, "CALL", "Call lift", Callable, true);
                RefreshDeparture();
            }
        }

        // Native hover runs between the world's periodic refreshes. Recheck when the player steps through the gate.
        private void RefreshDeparture()
        {
            if (!Available) return;
            ShowDeparture(Player.Local is { } player && OnDeck(player.Position));
        }

        private void ShowDeparture(bool aboard)
        {
            string action = !aboard ? "Step fully inside the lift" : _floor == 0 ? "Go to B1" : "Go to the surface";
            if (_controls!.Message != action) Car(_floor == 0 ? "B1" : "SURFACE", action, Ready, aboard);
        }

        private void Landing(int index, string caption, string label, Color color, bool available = false)
        {
            _signals[index].color = color;
            SetPanel(_prompts[index], _landingReadouts[index], caption, label, color, available);
        }

        private void Car(string caption, string label, Color color, bool available = false) =>
            SetPanel(_controls!, _carReadout, caption, label, color, available);

        internal static void SetPanel(InteractionPrompt prompt, Text? display, string caption, string label, Color color, bool available)
        {
            if (prompt.Message != label) prompt.SetMessage(label);
            var state = available ? InteractionPromptState.Default : InteractionPromptState.Label;
            if (prompt.State != state) prompt.SetState(state);
            if (display == null || display.text == caption) return;
            display.text = caption;
            display.color = color;
        }

        internal void Tick()
        {
            if (!_owned || (_motion == Motion.Idle && !_doorBlocked && _crew == null)) return;
            float dt = Mathf.Min(Time.deltaTime, .07f);
            if (dt <= 0f) return;
            Motion previous = _motion;
            bool wasBlocked = _doorBlocked;
            var passenger = _crew;
            if (_motion == Motion.Closing && DoorwayOccupied())
            {
                // Reverse at the last rendered height before advancing this frame.
                _motion = Motion.Opening;
                _elapsed = GateTime - _elapsed;
                _doorBlocked = true;
            }
            else if (_doorBlocked && _motion == Motion.Idle && !DoorwayOccupied())
                _doorBlocked = false;
            _elapsed += dt;
            switch (_motion)
            {
                case Motion.Closing:
                    Open(_floor, 1f - Mathf.Clamp01(_elapsed / GateTime));
                    if (_elapsed >= GateTime) Advance(Motion.Moving);
                    break;
                case Motion.Moving:
                    float progress = Mathf.Clamp01(_elapsed / TravelTime);
                    float height = Mathf.SmoothStep(Deck(_floor), Deck(_destination), progress);
                    MoveCabin(height);
                    if (progress >= 1f)
                    {
                        _floor = _destination;
                        Advance(Motion.Opening);
                    }
                    break;
                case Motion.Opening:
                    Open(_floor, Mathf.Clamp01(_elapsed / GateTime));
                    if (_elapsed >= GateTime) Advance(Motion.Idle);
                    break;
            }
            MoveCrew(dt);
            if (previous != _motion || wasBlocked != _doorBlocked || passenger != _crew)
                RefreshPanels();
        }

        internal string? RouteCrew(DispatchNative.Courier npc, bool intoBunker, bool inside)
        {
            const string noPath = "Can't reach the service lift. Check that the stairs and landing are clear.";
            const string obstructed = "Waiting for the lift doorway to clear.";
            if (_crew is { } passenger && passenger.Npc == npc)
            {
                if (_doorBlocked || _motion == Motion.Idle && CrewBlocked()) return obstructed;
                if (_motion == Motion.Idle)
                    return _floor == passenger.Destination ? "Leaving the service lift." : "Boarding the service lift.";
                return passenger.Destination == 1 ? "Taking the service lift down to B1." : "Taking the lift back to the vehicle.";
            }
            if (!_owned || inside == intoBunker) return null;

            var agent = npc.Agent;
            if (agent == null || !agent.enabled || !agent.isOnNavMesh) return noPath;
            int departure = intoBunker ? 0 : 1;
            Vector3 lower = CrewThreshold(1);
            if (!NavMesh.SamplePosition(lower + Vector3.up * .05f, out var downstairs, .65f, agent.areaMask) ||
                !NavMesh.SamplePosition(_site.Approach, out var outside, 2.8f, agent.areaMask) ||
                Mathf.Abs(outside.position.y - _site.Approach.y) > .55f) return noPath;
            var waiting = intoBunker ? outside.position : downstairs.position;
            var exit = intoBunker ? downstairs.position : outside.position;
            if ((npc.FootPosition - waiting).sqrMagnitude > .25f)
            {
                if (!npc.IsMoving || (npc.CurrentDestination - waiting).sqrMagnitude > .25f)
                {
                    if (!npc.CanGetTo(waiting)) return noPath;
                    npc.SetDestination(waiting);
                }
                return intoBunker ? "Walking to the pump station." : "Walking to the B1 service lift.";
            }
            const string waitingForLift = "Waiting for the service lift.";
            if (_motion != Motion.Idle || _crew != null) return waitingForLift;
            if (_floor != departure)
            {
                // Let passengers already in the car choose when to depart.
                if (DoorwayOccupied()) return obstructed;
                if (Player.Local is not { } player || !OnDeck(player.Position)) Start(departure);
                return waitingForLift;
            }
            if (CrewBlocked()) return obstructed;

            npc.Stop();
            float floorOffset = npc.Position.y - npc.FootPosition.y;
            agent.enabled = false;
            _crew = new CrewPassenger(npc, agent, 1 - departure, exit, floorOffset);
            RefreshPanels();
            return "Boarding the service lift.";
        }

        private void MoveCrew(float dt)
        {
            if (_crew is not { } passenger || _motion != Motion.Idle) return;
            var transform = passenger.Npc.Transform;
            if (transform == null || passenger.Agent == null)
            {
                _crew = null;
                return;
            }
            if (CrewBlocked()) return;
            if (_floor != passenger.Destination)
            {
                if (!passenger.AtThreshold)
                {
                    passenger.AtThreshold = MovePassenger(transform, CrewThreshold(_floor) + Vector3.up * passenger.FloorOffset, dt);
                    return;
                }
                var seat = _car.TransformPoint(new Vector3(CrewLane, passenger.FloorOffset, .60f));
                if (MovePassenger(transform, seat, dt)) Start(passenger.Destination);
                return;
            }

            if (!passenger.LeftCabin)
            {
                passenger.LeftCabin = MovePassenger(transform, CrewThreshold(_floor) + Vector3.up * passenger.FloorOffset, dt);
                return;
            }
            if (!MovePassenger(transform, passenger.Exit + Vector3.up * passenger.FloorOffset, dt)) return;
            passenger.Agent.enabled = true;
            passenger.Npc.Warp(passenger.Exit);
            _crew = null;
        }

        private Vector3 CrewThreshold(int floor) =>
            _shaft.TransformPoint(new Vector3(CrewLane, Deck(floor), floor == 0 ? 2.75f : 2.52f));

        private bool CrewBlocked()
        {
            if (_crew?.LeftCabin == true || Player.Local is not { } player) return false;
            var point = _car.InverseTransformPoint(player.Position);
            // Keep a full step clear beyond the crew's 2.75 m boarding point.
            return InThreshold(point) || point.z is > -.15f and < 3.35f &&
                Mathf.Abs(point.x - CrewLane) < .60f && Mathf.Abs(point.y) < 1.6f;
        }

        private static bool MovePassenger(Transform passenger, Vector3 destination, float deltaTime)
        {
            var step = Vector3.MoveTowards(passenger.position, destination, 1.45f * deltaTime);
            var heading = Vector3.ProjectOnPlane(step - passenger.position, Vector3.up);
            if (heading.sqrMagnitude > .00001f) passenger.rotation = Quaternion.LookRotation(heading);
            passenger.position = step;
            return (step - destination).sqrMagnitude < .001f;
        }

        private void Call(int index)
        {
            if (Available && _floor != index && !DoorwayOccupied()) Start(index);
        }

        private void Depart()
        {
            if (Available && Player.Local is { } player && OnDeck(player.Position)) Start(1 - _floor);
        }

        private void Start(int index)
        {
            _doorBlocked = false;
            _destination = index;
            Advance(Motion.Closing);
            RefreshPanels();
        }

        private void Advance(Motion motion)
        {
            _motion = motion;
            _elapsed = 0f;
        }

        private void MoveCabin(float height) => MoveCabin(_car, height, _crew?.Npc.Transform);

        internal static void MoveCabin(Transform car, float height, Transform? crew = null)
        {
            float delta = height - car.localPosition.y;
            CharacterController? rider = null;
            if (Player.Local is { } player && InCabin(car.InverseTransformPoint(player.Position)))
            {
                const string playerMovement = "ScheduleOne.PlayerScripts.PlayerMovement";
                object? movement = GameBridge.GetNativeComponent(player.Transform.gameObject, playerMovement) ??
                    GameBridge.NativeSingleton(playerMovement);
                rider = (movement == null ? null : GameBridge.GetMember(movement, "Controller") as CharacterController) ??
                    player.Transform.GetComponentInChildren<CharacterController>();
            }
            // Carry with the controller so collisions and the game's networked player position stay in effect.
            // On ascent move before the floor, on descent move after it so the deck cannot block its own rider.
            if (rider != null && rider.enabled && delta > 0f) rider.Move(Vector3.up * delta);
            car.localPosition = Vector3.up * height;
            if (crew != null)
                crew.position += Vector3.up * delta;
            Physics.SyncTransforms();
            if (rider != null && rider.enabled && delta < 0f) rider.Move(Vector3.up * delta);
        }

        private bool OnDeck(Vector3 position)
        {
            var point = _car.InverseTransformPoint(position);
            return InCabin(point) && !InThreshold(point);
        }

        // Once the gates are shut, riders can walk right up to them and must still travel with the car.
        internal static bool InCabin(Vector3 point) =>
            Mathf.Abs(point.x) < 1.35f && Mathf.Abs(point.z) < 1.26f && point.y is > -.14f and < 1.55f;

        private bool DoorwayOccupied() =>
            Player.Local is { } player && InThreshold(_car.InverseTransformPoint(player.Position));

        internal static bool InThreshold(Vector3 point) =>
            Mathf.Abs(point.x) < 1.40f && point.y is > -1.6f and < GateHeight &&
            point.z >= CarGateZ - GateClearance && point.z <= LandingGateZ + GateClearance;

        private static float Deck(int stop) => stop == 0 ? BunkerSite.SurfaceDeck : BunkerSite.BunkerDeck;
        private static Vector3 CallPosition(int stop) => new Vector3(stop == 0 ? -1.61f : 1.54f,
            Deck(stop) + 1.42f, 1.77f);

        private void Open(int index, float value)
        {
            _landingGates[index].Open(value);
            _carGate.Open(value);
        }

        public void Dispose()
        {
            foreach (var prompt in _prompts) prompt.Dispose();
            _controls?.Dispose();
            if (_crew?.Agent is { } agent && agent != null) agent.enabled = true;
            _crew = null;
        }

        private sealed class CrewPassenger
        {
            internal readonly DispatchNative.Courier Npc;
            internal readonly NavMeshAgent Agent;
            internal readonly int Destination;
            internal readonly Vector3 Exit;
            internal readonly float FloorOffset;
            internal bool AtThreshold;
            internal bool LeftCabin;

            internal CrewPassenger(DispatchNative.Courier npc, NavMeshAgent agent, int destination, Vector3 exit, float floorOffset)
            {
                Npc = npc;
                Agent = agent;
                Destination = destination;
                Exit = exit;
                FloorOffset = floorOffset;
            }
        }

        private void Panel(string name, Vector3 center, Vector3 size, Material? material)
        {
            var panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            panel.name = name;
            panel.transform.SetParent(_shaft, false);
            panel.transform.localPosition = center;
            panel.transform.localScale = size;
            if (material != null) panel.GetComponent<Renderer>().sharedMaterial = material;
        }

        internal static InteractionPromptBuilder Button(Transform parent, string name, Vector3 position, Quaternion facing, out Text? readout)
        {
            var button = new GameObject(name);
            button.transform.SetParent(parent, false);
            button.transform.localPosition = position;
            button.transform.localRotation = facing;
            Model("bunker_lift_panel", button.transform, Quaternion.Euler(0f, 180f, 0f));
            AddCollision(button.transform, new Vector3(0f, 0f, -.035f), new Vector3(.49f, .60f, .13f));
            // The retail IL2CPP build strips legacy TextMesh. Keep prompt creation independent
            // of the optional display, and use the same Unity UI text as the in-game panels.
            readout = null;
            var display = new GameObject("Lift status");
            display.transform.SetParent(button.transform, false);
            try
            {
                var rect = display.AddComponent<RectTransform>();
                rect.localPosition = new Vector3(0f, .016f, -.092f);
                rect.localScale = Vector3.one * .00115f;
                rect.sizeDelta = new Vector2(230f, 56f);
                display.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                readout = ClinicUI.Label("Readout", rect, "", 39, Color.white, TextAnchor.MiddleCenter);
                readout.fontStyle = FontStyle.Bold;
                // Keep SURFACE and ARRIVING on one line in the painted 264.5 x 64.4 mm window.
                ClinicUI.Fit(readout, 24);
                ClinicUI.Stretch(readout.rectTransform, Vector2.zero, Vector2.one);
            }
            catch (Exception)
            {
                readout = null;
                UnityEngine.Object.Destroy(display);
            }
            // Keep the native prompt above the housing and the live readout, even as the car moves.
            var anchor = new GameObject("Lift prompt").transform;
            anchor.SetParent(button.transform, false);
            anchor.localPosition = new Vector3(0f, .46f, -.10f);
            return InteractionPrompt.CreateBuilder(button).WithDisplayLocation(anchor).WithPriority(8).WithoutAngleLimit();
        }

        internal static Transform Model(string name, Transform parent, Quaternion modelFacing)
        {
            var model = UnityEngine.Object.Instantiate(BundleLoader.LoadAuthoredPrefab(name)!, parent);
            model.name = name;
            model.transform.localRotation = modelFacing;
            model.SetActive(true);
            var pivot = new GameObject(name + " mount").transform;
            pivot.SetParent(parent, false);
            model.transform.SetParent(pivot, false);
            return pivot;
        }

        internal static BoxCollider AddCollision(Transform parent, Vector3 center, Vector3 size)
        {
            var collider = parent.gameObject.AddComponent<BoxCollider>();
            collider.center = center;
            collider.size = size;
            return collider;
        }

        internal static Light AddLight(Transform parent, Vector3 position, float range, float intensity)
        {
            var fixture = new GameObject("Lift light");
            fixture.transform.SetParent(parent, false);
            fixture.transform.localPosition = position;
            var light = fixture.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = range;
            light.intensity = intensity * BunkerWorld.InteriorBrightness;
            return light;
        }

        internal sealed class Gates
        {
            private readonly Transform _left;
            private readonly Transform _right;
            private readonly BoxCollider _barrier;

            internal Gates(Transform parent, float y, float z, Quaternion modelFacing)
            {
                var doors = new GameObject("Lift gates").transform;
                doors.SetParent(parent, false);
                doors.localPosition = new Vector3(0f, y, z);
                _left = Model("bunker_lift_gate", doors, modelFacing);
                _right = Model("bunker_lift_gate", doors, modelFacing);
                // Both faces have raised ribs 103 mm from the centre of the shutter.
                _barrier = AddCollision(doors, new Vector3(0f, GateHeight / 2f, 0f), new Vector3(2.50f, GateHeight, .206f));
                Open(0f);
            }

            internal void Open(float value)
            {
                float height = (GateHeight - .10f) * value;
                _left.localPosition = new Vector3(-.625f, height, 0f);
                _right.localPosition = new Vector3(.625f, height, 0f);
                _left.localScale = _right.localScale = new Vector3(1f, 1f - .96f * value, 1f);
                _barrier.enabled = value < .96f;
            }
        }
    }
}
