using System;
using S1API.Entities;
using S1API.Interaction;
using S1API.Logging;
using Schedule2.Core.Logistics;
using UnityEngine;
using UnityEngine.UI;
using static Schedule2.Properties.BunkerGarage;
using static Schedule2.Properties.BunkerLift;
using Object = UnityEngine.Object;

namespace Schedule2.Properties
{
    // Independent of the two-stop service lift and employee navigation. The shaft
    // is beyond the back wall, facing the landings at the end of the stairs.
    internal sealed class FreightLift : IDisposable
    {
        internal const char Channel = 'F';
        private static readonly Log Logger = new("Schedule2.Freight");
        private static readonly Quaternion FaceHall = Quaternion.Euler(0, 180, 0);
        private static readonly Quaternion FaceAisle = Quaternion.Euler(0, 90, 0);
        private readonly Transform _shaft, _car;
        private readonly Gates _door;
        private readonly Gates[] _landings = new Gates[3];
        private readonly Transform[] _switches = new Transform[3];
        private readonly InteractionPrompt?[] _inside = new InteractionPrompt?[3], _outside = new InteractionPrompt?[3];
        private readonly Text?[] _readouts = new Text?[3], _numbers = new Text?[3];
        private readonly FreightTrip _trip = new();
        private readonly Light _light;
        private readonly int _wing;
        private bool _owned, _attached;
        private float _publishAt, _heardAt;
        private FreightTrip.Pose? _remote;
        private float _open = 1f;
        private int _landing = 1;
        private (int Floor, int Target, bool Ready, bool Aboard, bool Owned)? _last;
        internal float X => _wing * BunkerLayout.FreightX;

        internal FreightLift(BunkerSite site, Transform parent, int wing, LandingFinishes finish)
        {
            _wing = wing;
            _shaft = Child(parent, "Stairwell freight lift", site.At(new Vector3(X, 0f, BunkerLayout.FreightZ)),
                site.Facing * FaceHall);
            try
            {
                _car = Model("bunker_lift_car", _shaft, FaceHall);
                _car.localPosition = Vector3.up * _trip.Height;
                _door = new Gates(_car, 0, 1.32f, FaceHall);
                AddCollision(_car, new Vector3(0, -.10f, 0), new Vector3(2.92f, .20f, 2.94f));
                AddCollision(_car, new Vector3(0, 2.50f, 0), new Vector3(2.92f, .21f, 2.94f));
                for (int side = -1; side <= 1; side += 2)
                    AddCollision(_car, new Vector3(side * 1.42f, 1.24f, 0), new Vector3(.10f, 2.48f, 2.93f));
                AddCollision(_car, new Vector3(0, 1.20f, -1.35f), new Vector3(2.77f, 2.40f, .14f));
                _light = AddLight(_car, new Vector3(0, 2.13f, 0), 4.3f, 2.45f);
                _light.color = new Color(1f, .92f, .80f);
                _light.enabled = false;
                BuildCabin(finish);
                BuildLandings(finish);
                _door.Open(1f);
                _landings[0].Open(1f);
            }
            catch
            {
                Object.Destroy(_shaft.gameObject);
                throw;
            }
        }

        private void BuildCabin(LandingFinishes f)
        {
            var fittings = new Details();
            fittings.Block(f.Steel, new Vector3(0, 1.2f, -1.36f), new Vector3(2.74f, 2.40f, .12f));
            for (int i = -4; i <= 4; i++)
                fittings.Block(f.Dark, new Vector3(.284f * i, 1.2f, -1.285f), new Vector3(.042f, 2.4f, .045f));
            foreach (float height in new[] { .26f, .81f })
                fittings.Block(f.Yellow, new Vector3(0, height, -1.234f), new Vector3(2.65f, .084f, .083f));
            Sign(_car, "Freight plate", new Vector3(0, 1.64f, -1.24f), FaceHall,
                new Vector2(1.85f, .41f), "FREIGHT   /   02", f.Dark);
            fittings.Block(f.Dark, new Vector3(1.237f, 1.44f, .02f), new Vector3(.104f, .94f, .51f));
            for (int i = 0; i < 3; i++)
            {
                var p = new Vector3(1.157f, 1.71f - .27f * i, .02f);
                fittings.Block(f.Steel, p, new Vector3(.069f, .234f, .424f));
                fittings.Block(f.Stripe[i], p + new Vector3(-.04f, 0, -.158f), new Vector3(.018f, .203f, .061f));
                _numbers[i] = Lettering(_car, "Stop", p + new Vector3(-.022f, 0, .034f), FaceAisle,
                    new Vector2(.265f, .22f), $"B{i + 1}");
                var key = _switches[i] = Child(_car, $"Select B{i + 1}", p, FaceAisle);
                AddCollision(key, Vector3.zero, new Vector3(.43f, .236f, .09f));
            }
            fittings.Install(f.Remember, _car, "Freight cabin fittings");
        }

        private Vector3 CallPosition(int floor) =>
            new(-_wing * 1.57f, FreightTrip.Deck(floor) + 1.43f, 1.92f);

        private void BuildLandings(LandingFinishes f)
        {
            var trim = new Details();
            const float shaftHeight = 3f * BunkerLayout.Rise;
            for (int side = -1; side <= 1; side += 2)
                Box(_shaft, "Shaft lining", new Vector3(side * 1.58f, 5.9f, -.06f), new Vector3(.15f, 12.53f, 3.07f), f.Dark);
            Box(_shaft, "Shaft rear", new Vector3(0, 5.9f, -1.61f), new Vector3(3.30f, 12.53f, .18f), f.Dark);
            foreach (float y in new[] { -.32f, shaftHeight - .1f })
                Box(_shaft, "Shaft cap", new Vector3(0, y, -.06f), new Vector3(3.32f, .17f, 3.10f), f.Dark);
            for (int i = 0; i < 3; i++)
            {
                float y = FreightTrip.Deck(i + 1);
                _landings[i] = new Gates(_shaft, y, 1.53f, FaceHall);
                Box(_shaft, "Sill", new Vector3(0, y - .037f, 1.585f), new Vector3(2.50f, .074f, .205f), f.Steel);
                trim.Block(f.Dark, new Vector3(0, y + 2.74f, 1.76f), new Vector3(2.88f, .59f, .17f));
                trim.Block(f.Stripe[i], new Vector3(0, y + 2.51f, 1.86f), new Vector3(2.84f, .071f, .04f));
                Lettering(_shaft, "Floor number", new Vector3(0, y + 2.80f, 1.843f), FaceHall,
                    new Vector2(2.58f, .40f), $"B{i + 1}    /    FREIGHT");
                trim.Block(f.Dark, CallPosition(i + 1) - Vector3.forward * .062f, new Vector3(.52f, .70f, .20f));
                for (int side = -1; side <= 1; side += 2)
                {
                    trim.Block(f.Steel, new Vector3(side * 1.316f, y + 1.23f, 1.728f), new Vector3(.128f, 2.46f, .14f));
                    trim.Block(f.Stripe[i], new Vector3(side * 1.318f, y + 1.57f, 1.81f), new Vector3(.08f, 1.58f, .03f));
                }
                trim.Block(f.Dark, new Vector3(0, y + .006f, 1.865f), new Vector3(2.5f, .01f, .25f));
                for (int stripe = -5; stripe <= 5; stripe++)
                    trim.Block(f.Yellow, new Vector3(stripe * .218f, y + .014f, 1.865f),
                        new Vector3(.104f, .008f, .22f), Quaternion.Euler(0, -27, 0));
            }
            trim.Install(f.Remember, _shaft, "Freight door trim");
        }

        internal bool Contains(Vector3 position)
        {
            var p = _shaft.InverseTransformPoint(position);
            return Mathf.Abs(p.x) < 1.53f && p.z is > -1.60f and < 1.99f &&
                p.y >= -.25f && p.y < 3f * BunkerLayout.Rise;
        }

        private void Attach()
        {
            _attached = true;
            for (int i = 0; i < 3; i++)
            {
                int floor = i + 1;
                _outside[i] = Button(_shaft, $"Call freight lift B{floor}", CallPosition(floor), FaceHall, out _readouts[i])
                    .WithMessage("Call freight lift").WithRange(2.55f)
                    .OnInteractionStarted(() => Press(floor, false)).Build();
                _inside[i] = InteractionPrompt.CreateBuilder(_switches[i].gameObject).WithPriority(10)
                    .WithMessage($"Go to B{floor}").WithRange(2.40f).WithoutAngleLimit()
                    .WithDisplayLocation(Child(_switches[i], "Select floor", new Vector3(0, .19f, -.075f)))
                    .OnInteractionStarted(() => Press(floor, true)).Build();
            }
        }

        internal void Refresh(bool owned, Vector3 player)
        {
            _owned = owned;
            _light.enabled = owned && (player - _car.position).sqrMagnitude < 15f * 15f;
            if (!_attached)
            {
                try { Attach(); }
                catch (Exception e) { Logger.Warning("Freight controls unavailable. " + e.GetBaseException().Message); }
            }
            var guest = !GameBridge.IsHost;
            int floor = guest ? _landing : _trip.Floor;
            int goal = guest ? _remote?.Target ?? floor : _trip.Target;
            bool ready = guest ? _remote?.Ready == true && _open == 1f && Time.unscaledTime - _heardAt < 5f :
                _trip.State == FreightTrip.Phase.Ready;
            bool aboard = InCabin(_car.InverseTransformPoint(player));
            var state = (floor, goal, ready, aboard, owned);
            if (_last == state) return;
            _last = state;
            for (int i = 0; i < 3; i++)
            {
                if (_outside[i] is not { } call || _inside[i] is not { } key) continue;
                bool here = i + 1 == floor;
                bool available = owned && ready && !here;
                var color = !owned ? Color.gray : !ready ? new Color(1f, .72f, .2f) :
                    here ? new Color(.48f, 1f, .67f) : Color.white;
                string caption = !owned ? "LOCKED" : !ready ? $"TO B{goal}" : here ? "OPEN" : $"AT B{floor}";
                string label = !owned ? "Freight lift locked" : !ready ? "Freight lift in use" :
                    here ? "Freight lift here" : "Call freight lift";
                SetPanel(call, _readouts[i], caption, label, color, available);
                SetPanel(key, _numbers[i], $"B{i + 1}", !aboard ? "Step inside the lift" :
                    available ? $"Go to B{i + 1}" : label, color, available && aboard);
                if (_numbers[i] is { } light) light.color = color;
            }
        }

        private void Press(int floor, bool inside)
        {
            if (!_owned || Player.Local is not { } player) return;
            var request = new FreightTrip.Button { Floor = floor, Inside = inside };
            if (GameBridge.IsHost) Request(player, request);
            else CoopLink.Send(null, Channel, request);
        }

        private bool Blocked()
        {
            foreach (var player in Player.All)
                if (player != null && InThreshold(_car.InverseTransformPoint(player.Position))) return true;
            return false;
        }

        private void Request(Player sender, FreightTrip.Button press)
        {
            if (!_owned || press.Floor is < 1 or > 3 || _trip.State != FreightTrip.Phase.Ready) return;
            var p = _car.InverseTransformPoint(sender.Position);
            if (!press.Inside && (_shaft.InverseTransformPoint(sender.Position) - CallPosition(press.Floor)).sqrMagnitude > 3.4f * 3.4f)
                return;
            bool occupied = false;
            if (!press.Inside)
                foreach (var player in Player.All)
                    if (player != null && InCabin(_car.InverseTransformPoint(player.Position))) occupied = true;
            if (_trip.Start(press.Floor, press.Inside, InCabin(p), occupied, Blocked())) _publishAt = 0f;
        }

        internal void Receive(int? peer, string body)
        {
            if (body.Length > 190 || !_owned) return;
            if (peer is int id)
            {
                if (GameBridge.IsHost && CoopLink.PlayerFor(id) is { IsLocal: false } sender &&
                    CoopLink.Read<FreightTrip.Button>(body) is { } request) Request(sender, request);
                return;
            }
            if (GameBridge.IsHost || CoopLink.Read<FreightTrip.Pose>(body) is not { } pose || !pose.Valid()) return;
            _remote = pose;
            _heardAt = Time.unscaledTime;
        }

        internal void Tick()
        {
            if (!_owned) return;
            float dt = Mathf.Min(Time.deltaTime, .07f);
            if (GameBridge.IsHost)
            {
                var before = _trip.State;
                if (before != FreightTrip.Phase.Ready)
                {
                    _trip.Step(dt, before == FreightTrip.Phase.Closing && Blocked());
                    Move(_trip.Height, _trip.Floor, _trip.Open);
                }
                if (before == _trip.State && Time.unscaledTime < _publishAt) return;
                _publishAt = Time.unscaledTime + (_trip.State == FreightTrip.Phase.Ready ? 1.75f : .12f);
                if (Player.All.Count > 1) CoopLink.Broadcast(Channel, _trip.Snapshot());
                return;
            }
            if (_remote is not { } pose) return;
            // A late join or missed packet must never leave a gate open over an empty shaft.
            float height = _car.localPosition.y;
            if (height != pose.Height)
            {
                if (_open > 0f) Move(height, _landing, Mathf.MoveTowards(_open, 0, 4f * dt));
                else Move(Mathf.MoveTowards(height, pose.Height, 4.8f * dt), pose.Floor, 0f);
            }
            else Move(height, pose.Floor, Mathf.MoveTowards(_open, pose.Open, 2f * dt));
        }

        private void Move(float height, int floor, float open)
        {
            if (_car.localPosition.y != height) MoveCabin(_car, height);
            if (floor != _landing)
            {
                _landings[_landing - 1].Open(0f);
                _landing = floor;
            }
            if (_open == open) return;
            _open = open;
            _door.Open(open);
            _landings[floor - 1].Open(open);
        }

        public void Dispose()
        {
            foreach (var entry in _outside) entry?.Dispose();
            foreach (var key in _inside) key?.Dispose();
            if (_shaft != null) Object.Destroy(_shaft.gameObject);
        }
    }
}
