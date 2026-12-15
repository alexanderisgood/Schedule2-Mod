using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Schedule2.Core.Logistics;
using Schedule2.UI;
using static Schedule2.Logistics.DispatchNative;
using Object = UnityEngine.Object;

namespace Schedule2.Logistics
{
    // Reuse the open dialogue canvas like S1API's choice paging. Manny stays
    // in the employee list and never enters the Handler signing-fee branch.
    internal sealed class ManagerHiring
    {
        private static MethodInfo? _display;
        private static bool _offered;
        private static ManagerHiring? _active;
        private readonly ManagerRecruitment _menu = new();
        private readonly Object _canvas;
        private readonly object _handler, _node, _roles;
        private readonly string _prompt;
        private readonly Type _rowType;
        private bool _drawing;

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            var canvas = GameBridge.GetGameType("ScheduleOne.UI.DialogueCanvas");
            if (canvas == null || AccessTools.Method(canvas, "DisplayDialogueNode") is not { } display ||
                display.GetParameters().Length != 4 ||
                AccessTools.Method(canvas, "ChoiceSelected", new[] { typeof(int) }) is not { } select ||
                ManagerRecruitment.FindCloseMethod(canvas) is not { } end)
                throw new MissingMethodException("Manny's dialogue canvas is unavailable.");

            harmony.Patch(display, postfix: new HarmonyMethod(typeof(ManagerHiring), nameof(Shown)));
            harmony.Patch(select, prefix: new HarmonyMethod(typeof(ManagerHiring), nameof(Select)) { priority = Priority.Last });
            harmony.Patch(end, postfix: new HarmonyMethod(typeof(ManagerHiring), nameof(Closed)));
            _display = display;
        }

        // OnClose can be inherited from a shared screen. Closing another
        // screen must leave the player's current recruitment choices intact.
        private static void Closed(object __instance)
        {
            if (_active is { } session && __instance is Object canvas && session._canvas == canvas) Clear();
        }

        internal static void Clear()
        {
            _offered = false;
            _active = null;
        }

        internal static void Offer(object choices, Type rowType)
        {
            if (_display == null || ManagerSaveData.Orders == null) return;
            if (!Items(choices).Any(c => ReadString(c, "ChoiceLabel") == ManagerRecruitment.Role))
                Add(choices, rowType, ManagerRecruitment.Role, "Manager (orders regular deliveries for your bays)");
            _offered = true;
        }

        private static void Add(object list, Type type, string label, string text)
        {
            var choice = Activator.CreateInstance(type)!;
            if (!SetMember(choice, "Guid", Guid.NewGuid().ToString()) || !SetMember(choice, "ChoiceLabel", label) ||
                !SetMember(choice, "ChoiceText", text) || Method(list, "Add", 1) is not { } add)
                throw new MissingMemberException("Unable to build a recruitment choice.");
            add.Invoke(list, new[] { choice });
        }

        private ManagerHiring(Object canvas, object handler, object node, string prompt, object roles, Type rowType)
        {
            _canvas = canvas;
            _handler = handler;
            _node = node;
            _prompt = prompt;
            _roles = roles;
            _rowType = rowType;
        }

        private static void Shown(Object __instance, object __0, object __1, string __2, object __3)
        {
            if (_active?._drawing == true) return;
            _active = null;
            if (!_offered) return;
            _offered = false;
            try
            {
                var role = Items(__3).FirstOrDefault(c => ReadString(c, "ChoiceLabel") == ManagerRecruitment.Role);
                if (role != null) _active = new ManagerHiring(__instance, __0, __1, __2, __3, role.GetType());
            }
            catch (Exception error) { ClinicUI.ReportFailure("Manny's Manager option", error); }
        }

        private static bool Select(Object __instance, int __0)
        {
            if (_active is not { } session || session._canvas != __instance || __0 < 0) return true;
            if (session._drawing) return false;
            try
            {
                var choices = GameBridge.GetMember(session._handler, "CurrentChoices");
                if (choices == null || Items(choices).ElementAtOrDefault(__0) is not { } row) return true;
                string label = ReadString(row, "ChoiceLabel");
                if (label != ManagerRecruitment.Role && !label.StartsWith(ManagerRecruitment.Role + "_", StringComparison.Ordinal))
                    return true;
                if (!DispatchModule.Ready || !GameBridge.IsHost) return false;
                session._drawing = true;
                session.Show(label);
            }
            catch (Exception error)
            {
                Clear();
                ClinicUI.ReportFailure("Manny's Manager recruitment", error);
            }
            finally { session._drawing = false; }
            return false;
        }

        private void Show(string label)
        {
            object choices = _roles;
            string prompt = _prompt;
            if (_menu.Select(label, code => ManagerService.Owned(code) != null,
                ManagerService.HiringProblem, ManagerService.Hire))
            {
                choices = Activator.CreateInstance(_roles.GetType())!;
                foreach (var (key, text) in _menu.Choices) Add(choices, _rowType, key, text);
                prompt = _menu.Text;
            }
            // Mouse clicks and number keys both use the handler's list.
            if (!SetMember(_handler, "CurrentChoices", choices))
                throw new MissingMemberException("Manny's active choice list is unavailable.");
            _display!.Invoke(_canvas, new[] { _handler, _node, prompt, choices });
        }
    }
}
