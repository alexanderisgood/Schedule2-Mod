using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using S1API.Logging;
using Schedule2.UI;

namespace Schedule2.Logistics
{
    internal static class DriverHiring
    {
        private const string Fixer = "ScheduleOne.Dialogue.DialogueController_Fixer";
        private const string DriverChoice = "Schedule2_DeliveryDriver";
        private const string HandlerChoice = "Packager";
        private static readonly Log Logger = new("Schedule2.Dispatch");
        private static UnityEngine.Object? _selectedFixer;
        private static Hire? _pending;

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            var fixer = GameBridge.GetGameType(Fixer);
            if (fixer == null) return;
            var addChoices = AccessTools.Method(fixer, "ModifyChoiceList");
            var callback = AccessTools.Method(fixer, "ChoiceCallback", new[] { typeof(string) });
            var confirm = AccessTools.Method(fixer, "Confirm", Type.EmptyTypes);
            var text = AccessTools.Method(fixer, "ModifyDialogueText");
            var manager = GameBridge.GetGameType("ScheduleOne.Employees.EmployeeManager");
            var create = manager == null ? null : AccessTools.Method(manager, "CreateNewEmployee");
            var spawn = manager == null ? null : AccessTools.Method(manager, "CreateEmployee_Server");
            if (addChoices == null || callback == null || confirm == null)
                throw new MissingMethodException("The native employee recruitment hooks are missing.");

            harmony.Patch(addChoices, postfix: Hook(nameof(AddChoice)));
            harmony.Patch(callback, prefix: Hook(nameof(ChooseRole)), postfix: Hook(nameof(KeepRole)));
            harmony.Patch(confirm, prefix: Hook(nameof(ConfirmHire)));
            if (create != null) harmony.Patch(create, prefix: Hook(nameof(CreateHire)));
            if (spawn != null) harmony.Patch(spawn, postfix: Hook(nameof(RegisterSpawn)));
            if (text?.ReturnType == typeof(string)) harmony.Patch(text, postfix: Hook(nameof(DriverConfirmation)));
            try { ManagerHiring.Install(harmony); }
            catch (Exception error) { Logger.Warning($"Manager hiring available by phone only. {error.GetBaseException().Message}"); }
        }

        private static HarmonyMethod Hook(string name) => new(typeof(DriverHiring), name);

        internal static void Clear()
        {
            _selectedFixer = null;
            _pending = null;
            ManagerHiring.Clear();
        }

        private static void AddChoice(object[] __args)
        {
            if (!DispatchModule.Ready || !GameBridge.IsHost) return;
            try
            {
                var choices = __args.FirstOrDefault(argument => argument != null &&
                    argument.GetType().GetProperty("Item", new[] { typeof(int) })?.PropertyType.Name == "DialogueChoiceData");
                if (choices == null) return;
                var rows = DispatchNative.Items(choices).ToArray();
                var handlerChoice = rows.FirstOrDefault(row => DispatchNative.ReadString(row, "ChoiceLabel") == HandlerChoice);
                if (handlerChoice == null) return;

                Clear();
                if (DispatchSaveData.Drivers != null && !rows.Any(row => DispatchNative.ReadString(row, "ChoiceLabel") == DriverChoice))
                {
                    // Only the driver follows the Handler's property and payment path.
                    var choice = Activator.CreateInstance(handlerChoice.GetType())!;
                    if (GameBridge.GetMember(handlerChoice, "Guid") is { } guid)
                        DispatchNative.SetMember(choice, "Guid", guid);
                    DispatchNative.SetMember(choice, "ChoiceLabel", DriverChoice);
                    DispatchNative.SetMember(choice, "ChoiceText", "Delivery Driver (moves stock between properties and dealers)");
                    DispatchNative.Method(choices, "Add", 1)?.Invoke(choices, new[] { choice });
                }
                ManagerHiring.Offer(choices, handlerChoice.GetType());
            }
            catch (Exception error) { ClinicUI.ReportFailure("Manny's hiring options", error); }
        }

        private static void ChooseRole(object __instance, ref string __0, out bool __state)
        {
            __state = false;
            if (__0 == DriverChoice && __instance is UnityEngine.Object fixer && fixer != null)
            {
                _selectedFixer = fixer;
                __0 = HandlerChoice;
                __state = true;
                Logger.Msg("Delivery Driver selected in Manny's hiring dialogue.");
            }
            else if (__0 is HandlerChoice or "Botanist" or "Cleaner" or "Chemist")
            {
                Clear();
            }
        }

        private static void KeepRole(object __instance, bool __state)
        {
            if (!__state) return;
            try
            {
                if (GameBridge.GetMember(__instance, "selectedEmployeeType") is Enum type && type.ToString() != "Handler")
                    DispatchNative.SetMember(__instance, "selectedEmployeeType", Enum.Parse(type.GetType(), "Handler"));
            }
            catch (Exception error) { ClinicUI.ReportFailure("Setting Manny's Delivery Driver role", error); }
        }

        private static bool IsDriverHire(object fixer) => _selectedFixer != null &&
            fixer is UnityEngine.Object native && native == _selectedFixer;

        private static void ConfirmHire(object __instance)
        {
            if (IsDriverHire(__instance) &&
                GameBridge.GetMember(__instance, "selectedProperty") is UnityEngine.Object property && property != null)
                TrackHire(property);
        }

        private static void CreateHire(object __0, object __1)
        {
            if (__0 is UnityEngine.Object property && property != null && __1?.ToString() == "Handler" &&
                _selectedFixer != null && GameBridge.GetMember(_selectedFixer, "selectedProperty") is UnityEngine.Object selected &&
                selected == property)
                TrackHire(property);
        }

        private static void TrackHire(UnityEngine.Object property)
        {
            if (_pending != null) return;
            try
            {
                _pending = new Hire(property, EmployeeIds(property).ToHashSet(StringComparer.Ordinal),
                    UnityEngine.Time.unscaledTime + 5f);
                Logger.Msg("Manny confirmed a Delivery Driver hire.");
            }
            catch (Exception error) { ClinicUI.ReportFailure("Reading Manny's hiring roster", error); }
        }

        private static IEnumerable<string> EmployeeIds(UnityEngine.Object property) =>
            DispatchNative.Members(property, "Employees").Select(employee => DispatchNative.ReadString(employee, "ID"))
                .Where(id => id.Length > 0 && !ManagerService.IsManager(id));

        private static void RegisterSpawn(object __0, object __1, object? __result)
        {
            if (_pending is not { } hire || __0 is not UnityEngine.Object property || property != hire.Property ||
                __1?.ToString() != "Handler" || __result is not UnityEngine.Component employee || employee == null) return;
            if (DispatchNative.ReadString(employee, "ID") is { Length: > 0 } id &&
                !ManagerService.IsManager(id) && !hire.PreviousEmployees.Contains(id))
                Register(id);
        }

        internal static void Update()
        {
            if (_pending is not { } hire) return;
            try
            {
                var newIds = EmployeeIds(hire.Property).Where(id => !hire.PreviousEmployees.Contains(id)).Take(2).ToArray();
                if (newIds.Length == 1) Register(newIds[0]);
                else if (newIds.Length > 1 || UnityEngine.Time.unscaledTime >= hire.Expires)
                {
                    Logger.Warning("Manny's confirmed Delivery Driver was not identifiable in the property roster.");
                    Clear();
                }
            }
            catch (Exception error)
            {
                Clear();
                ClinicUI.ReportFailure("Registering Manny's Delivery Driver", error);
            }
        }

        private static void Register(string id)
        {
            Clear();
            DispatchModule.RegisterDriver(id);
        }

        private static void DriverConfirmation(object __instance, ref string __result)
        {
            if (IsDriverHire(__instance) && __result != null)
                __result = __result.Replace("Handler", "Delivery Driver").Replace("handler", "delivery driver")
                    .Replace("Packager", "Delivery Driver").Replace("packager", "delivery driver");
        }

        private sealed class Hire
        {
            internal UnityEngine.Object Property { get; }
            internal HashSet<string> PreviousEmployees { get; }
            internal float Expires { get; }

            internal Hire(UnityEngine.Object property, HashSet<string> previousEmployees, float expires)
            {
                Property = property;
                PreviousEmployees = previousEmployees;
                Expires = expires;
            }
        }
    }
}
