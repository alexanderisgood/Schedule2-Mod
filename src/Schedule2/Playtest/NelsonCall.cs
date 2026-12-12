using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;
using S1API.Entities;
using S1API.Logging;
using S1API.Map;
using S1API.PhoneCalls;
using S1API.Quests;
using S1API.Quests.Constants;
using S1API.Quests.Identifiers;
using Schedule2.Logistics;
using UnityEngine;
using Object = UnityEngine.Object;
using static Schedule2.GameBridge;

namespace Schedule2.Playtest
{
    internal static class NelsonCall
    {
        private static readonly Log Logger = new Log("Schedule2.Nelson");
        private static MapPOI? _marker;
        private static QuestEntry? _entry;
        private static float _nextCheck;

        internal static bool Available
        {
            get
            {
                try { return Objective() != null; }
                catch (Exception) { return false; }
            }
        }

        private static (QuestEntry Entry, int Index)? Objective()
        {
            // Get<T> also accepts mod quests with the same name. Require the base-game wrapper.
            if (!IsHost || Player.Local == null || QuestManager.Get<MixingMania>() is not { } quest ||
                GetMember(quest, "_baseGameQuest") is not Component native || native == null ||
                GetMember(native, "State")?.ToString() != nameof(QuestState.Active)) return null;

            var entries = quest.QuestEntries;
            (QuestEntry, int)? match = null;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].State != QuestState.Active) continue;
                string title = Regex.Replace(entries[i].Title, "<[^>]+>", "");
                if (!Regex.IsMatch(title, @"\b(?:call|contact|(?:talk|speak)\s+to|phone)\s+uncle\s+nelson\b",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) continue;
                if (match.HasValue) return null;
                match = (entries[i], i);
            }
            return match;
        }

        internal static string Locate()
        {
            try
            {
                if (Objective() is not { } objective || Player.Local is not { } player)
                    return "Only the host can locate an active Mixing Mania call.";
                Reset();
                var phones = Find<Behaviour>(typeof(Object), "FindObjectsOfType", "ScheduleOne.Calling.PayPhone").ToArray();
                var usable = phones.Where(phone => phone.isActiveAndEnabled)
                    .OrderByDescending(phone => GetMember(phone, "IntObj") is Component prompt &&
                        prompt != null && prompt.gameObject.activeInHierarchy)
                    .ThenBy(phone => (phone.transform.position - player.Position).sqrMagnitude).ToArray();
                if (usable.Length == 0)
                {
                    Logger.Msg($"Found {phones.Length} phones, none usable.");
                    return "No usable payphones found. Try again after the town loads.";
                }

                var nearest = usable[0];
                string result;
                try { result = CheckCall(objective.Entry, objective.Index, phones, usable, ref nearest); }
                catch (Exception error)
                {
                    Logger.Warning($"Could not verify the payphone state ({error.GetBaseException().GetType().Name}).");
                    result = "Call unverified.";
                }
                if (nearest == null) return result;
                var position = nearest.transform.position;
                int distance = Mathf.RoundToInt((position - player.Position).magnitude);
                if (GetMember(objective.Entry, "S1QuestEntry") is not { } native ||
                    GetMember(native, "PoI") is not Component pin || pin == null ||
                    (pin.transform.position - position).sqrMagnitude > 9f ||
                    GetMember(pin, "UI") is not Component label || label == null || !label.gameObject.activeSelf)
                {
                    _marker = new MapPOIBuilder("schedule2:nelson-payphone").WithLabel("Payphone · Mixing Mania")
                        .WithPosition(position).Build();
                    _entry = objective.Entry;
                }
                Logger.Msg($"Mixing Mania entry {objective.Index}, {usable.Length} usable phones. {result}");
                return _marker is { IsUIReady: false } ? $"{result} Payphone · {distance} m. Open your map." :
                    $"{result} Payphone marked on map · {distance} m.";
            }
            catch (Exception error)
            {
                Logger.Warning($"Payphone lookup failed ({error.GetBaseException().GetType().Name}).");
                return "Couldn’t locate a payphone. Check the MelonLoader log.";
            }
        }

        private static string CheckCall(QuestEntry entry, int index, Behaviour[] phones, Behaviour[] usable, ref Behaviour nearest)
        {
            if (NativeSingleton("ScheduleOne.Calling.CallManager") is not Component manager || manager == null ||
                NativeSingleton("ScheduleOne.UI.Phone.CallInterface") is not Component ui || ui == null)
                return "Call system unavailable.";
            if (GetMember(ui, "IsOpen") is not false || ReadCall(ui, "ActiveCallData") != null ||
                phones.Any(phone => ReadCall(phone, "ActiveCall") != null)) return "Finish the open call first.";

            Object? queued = ReadCall(manager, "QueuedCallData");
            bool conflict = phones.Any(phone => ReadCall(phone, "QueuedCall") is { } local && local != queued);
            Logger.Msg($"Game call queued={queued != null}, pending={CallManager.PendingCount}, phone conflict={conflict}.");
            if (conflict) return "Phone queues differ. No change.";
            if (queued == null && CallManager.PendingCount != 0) return "Another call is pending.";
            // An existing call may be playable even on builds where we cannot inspect its triggers.
            if (queued != null && usable.FirstOrDefault(phone => ReadCall(phone, "QueuedCall") == queued) is { } ready)
                nearest = ready;

            var dataType = GetGameType("ScheduleOne.ScriptableObjects.PhoneCallData");
            if (dataType == null) return "Call data unavailable.";
            var bound = BoundCalls(entry, manager, dataType).Distinct().ToArray();
            Object? call = queued;
            if (bound.Length > 0)
            {
                if (bound.Length != 1 || !IsNelson(bound[0]) || queued != null && queued != bound[0])
                    return "Different or ambiguous call. No change.";
                call = bound[0];
            }
            else if (queued == null)
            {
                var matches = Find<Object>(typeof(Resources), "FindObjectsOfTypeAll", dataType)
                    .Where(data => TargetsEntry(data, index)).Take(2).ToArray();
                if (matches.Length != 1) return "No unique Nelson call found.";
                call = matches[0];
            }
            else if (!TargetsEntry(queued, index)) return "Unverified call queued. No change.";

            // Only the native queue delivers the conversation and runs its normal stage triggers.
            if (call == null) return "Call unavailable.";
            if (queued == null)
            {
                var enqueue = AccessTools.Method(manager.GetType(), "QueueCall", new[] { dataType });
                if (enqueue == null || CallManager.PendingCount != 0 || ReadCall(manager, "QueuedCallData") != null)
                    return "Call queue unavailable.";
                enqueue.Invoke(manager, new object[] { call });
                if (ReadCall(manager, "QueuedCallData") != call) return "Call not yet queued.";
            }

            if (queued == null && usable.FirstOrDefault(phone => ReadCall(phone, "QueuedCall") == call) is { } ringing)
                nearest = ringing;
            bool missing = ReadCall(nearest, "QueuedCall") == null;
            if (missing || GetMember(nearest, "Light") is { } light && GetMember(light, "IsOn") is false)
            {
                // A phone created after the queue event can miss the notification.
                var refresh = AccessTools.Method(nearest.GetType(), "UpdateCallState", Type.EmptyTypes);
                if (refresh == null || ReadCall(nearest, "ActiveCall") != null || ReadCall(manager, "QueuedCallData") != call ||
                    (missing && !DispatchNative.SetMember(nearest, "QueuedCall", call)) || ReadCall(nearest, "QueuedCall") != call)
                    return "Call queued. Phone unavailable.";
                refresh.Invoke(nearest, null);
            }
            return queued == null ? "Nelson’s call restored." : "Nelson’s call is queued.";
        }

        // Read only the active entry's serialized QueueCall argument. Never invoke a UnityEvent.
        private static IEnumerable<Object> BoundCalls(QuestEntry entry, Component manager, Type dataType)
        {
            if (GetMember(entry, "S1QuestEntry") is not { } native) yield break;
            foreach (string name in new[] { "onBegin", "onInitialBegin", "onActiveState" })
            {
                if (GetMember(native, name) is not { } evt) continue;
                foreach (var binding in DispatchNative.Members(GetMember(evt, "m_PersistentCalls"), "m_Calls"))
                {
                    if (GetMember(binding, "m_MethodName") as string != "QueueCall") continue;
                    // A disabled or unreadable binding must not fall through to a loaded asset search.
                    if (GetMember(binding, "m_Target") as Object != manager ||
                        Convert.ToInt32(GetMember(binding, "m_CallState")) == 0 ||
                        GetMember(binding, "m_Arguments") is not { } arguments ||
                        GetMember(arguments, "m_ObjectArgument") is not { } argument ||
                        DispatchNative.Cast(argument, dataType) is not Object data || data == null)
                        throw new InvalidOperationException("Inactive or unresolved quest call binding.");
                    yield return data;
                }
            }
        }

        private static bool IsNelson(Object data) =>
            GetMember(data, "CallerID") is { } caller &&
            string.Equals((GetMember(caller, "Name") as string)?.Trim(), "Uncle Nelson", StringComparison.OrdinalIgnoreCase) &&
            DispatchNative.Members(data, "Stages").Any();

        // There can be two Nelson calls in this quest. Match a completion setter to the live
        // entry's position in Quest.Entries, never to a hard-coded quest step or an asset name.
        private static bool TargetsEntry(Object data, int index) => IsNelson(data) &&
            DispatchNative.Members(data, "Stages")
                .SelectMany(stage => DispatchNative.Members(stage, "OnDoneTriggers"))
                .SelectMany(trigger => DispatchNative.Members(trigger, "onEvaluateTrueQuestSetters"))
                .Any(setter => GetMember(setter, "QuestName") as string == "Mixing Mania" &&
                    GetMember(setter, "SetQuestEntryState") is true &&
                    GetMember(setter, "QuestEntryIndex") is int target && target == index &&
                    GetMember(setter, "QuestEntryState")?.ToString() == nameof(QuestState.Completed));

        // A missing member after a game update must never be treated as an empty call slot.
        private static Object? ReadCall(object owner, string name)
        {
            var type = owner.GetType();
            if (AccessTools.Property(type, name) is { } property) return (Object?)property.GetValue(owner);
            if (AccessTools.Field(type, name) is { } field) return (Object?)field.GetValue(owner);
            throw new MissingMemberException(type.Name, name);
        }

        private static IEnumerable<T> Find<T>(Type owner, string method, string name) where T : Object =>
            Find<T>(owner, method, GetGameType(name) ?? throw new TypeLoadException(name));

        private static IEnumerable<T> Find<T>(Type owner, string method, Type type) where T : Object
        {
            var finder = owner.GetMethods().Single(m => m.Name == method && m.IsGenericMethodDefinition &&
                m.GetParameters().Length == 0);
            return DispatchNative.Items(finder.MakeGenericMethod(type).Invoke(null, null)!).OfType<T>().Where(item => item != null);
        }

        internal static void Tick()
        {
            if (_marker == null || Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 1f;
            try
            {
                if (!_marker.IsRemoved && IsHost && Player.Local != null && _entry?.State == QuestState.Active) return;
            }
            catch (Exception) { /* The scene unloaded before the next check. */ }
            Reset();
        }

        internal static void Reset()
        {
            var marker = _marker;
            _marker = null;
            _entry = null;
            _nextCheck = 0;
            try { marker?.Remove(); }
            catch (Exception error) { Logger.Warning($"Payphone marker cleanup failed ({error.GetType().Name})."); }
        }
    }
}
