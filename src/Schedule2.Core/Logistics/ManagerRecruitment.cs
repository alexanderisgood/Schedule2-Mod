using System;
using System.Collections.Generic;
using System.Reflection;

namespace Schedule2.Core.Logistics
{
    // One conversation with Manny. A quote authorizes only the next explicit
    // confirmation for that property. The hiring service still checks live state.
    public sealed class ManagerRecruitment
    {
        public const string Role = "Schedule2_Manager";
        private static readonly string[] CloseMethodNames = { "EndDialogue", "OnClose", "OnStateDeactivated" };
        private const string Back = Role + "_Back", Pay = Role + "_Pay_";
        private readonly List<(string Label, string Text)> _choices = new();
        private string? _quote;

        public string Text { get; private set; } = "";
        public IReadOnlyList<(string Label, string Text)> Choices => _choices;

        // False restores the original employee list, including other mods' choices.
        public bool Select(string label, Func<string, bool> owned, Func<string, string?> problem,
            Func<string, string> hire)
        {
            var site = _quote;
            _quote = null;
            bool offered = _choices.Exists(c => c.Label == label);
            _choices.Clear();
            if (label == Role)
            {
                foreach (string code in new[] { ManagerOrder.Bunker, ManagerOrder.Docks })
                    if (owned(code)) _choices.Add((Role + "_" + code, Name(code)));
                Text = _choices.Count == 0
                    ? "You'll need to own the Bunker or Docks Warehouse first."
                    : "A Manager keeps your bays stocked with regular deliveries. Where do you need one?";
            }
            else if (!offered || label == Back) return false;
            else if (site != null && label == Pay + site)
            {
                Text = hire(site);
            }
            else
            {
                var code = label.Substring(Role.Length + 1);
                if (!ManagerOrder.Eligible(code)) return false;
                if (problem(code) is { } reason) Text = reason;
                else
                {
                    _quote = code;
                    Text = FormattableString.Invariant($"A Manager for the {Name(code)} costs ${ManagerOrder.HiringFee:N0} up front and ${ManagerOrder.DailyWage:N0} a day. Deal?");
                    _choices.Add((Pay + code, FormattableString.Invariant($"Hire Manager (${ManagerOrder.HiringFee:N0} from the bank)")));
                }
                _choices.Add((Role, "Choose another property."));
            }
            _choices.Add((Back, "Back to the employee list."));
            return true;
        }

        private static string Name(string code) => code == ManagerOrder.Bunker ? "Bunker" : "Docks Warehouse";

        public static MethodInfo? FindCloseMethod(Type? canvasType)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic |
                BindingFlags.DeclaredOnly;
            // Prefer the canvas hook. If it inherits the close callback, give
            // Harmony the method from the screen that actually declares it.
            for (var owner = canvasType; owner != null; owner = owner.BaseType)
            {
                var methods = owner.GetMethods(flags);
                foreach (string name in CloseMethodNames)
                foreach (var method in methods)
                {
                    if (method.Name != name || method.IsAbstract || method.ContainsGenericParameters ||
                        method.ReturnType != typeof(void) || method.GetParameters().Length != 0 ||
                        owner != canvasType && method.IsPrivate) continue;
                    return method;
                }
            }
            return null;
        }
    }
}
