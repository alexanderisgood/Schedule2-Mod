using System;
using System.Linq;
using HarmonyLib;
using S1API.Logging;
using Schedule2.Logistics;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Schedule2.Inventory
{
    // Both screens have preallocated view arrays. Increase a short array before
    // native binding, never create a second inventory or copy a stored item.
    internal static class DealerDisplay
    {
        private static readonly Log Logger = new("Schedule2.DealerDisplay");
        private static bool _warned;

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            if (GameBridge.GetGameType("ScheduleOne.UI.Phone.Messages.DealerManagementApp") is not { } app) return;
            void Patch(string name, string prefix)
            {
                if (AccessTools.Method(app, name) is not { } method) return;
                try
                {
                    harmony.Patch(method, prefix: new HarmonyMethod(typeof(DealerDisplay), prefix),
                        postfix: new HarmonyMethod(typeof(DealerDisplay), nameof(CountFree)));
                }
                catch (Exception ex) { Warn(ex); }
            }
            Patch("Refresh", nameof(Refresh));
            Patch("SetDisplayedDealer", nameof(Select));
        }

        internal static void Trade(Component dealer)
        {
            try
            {
                if (GameBridge.NativeSingleton("ScheduleOne.UI.StorageMenu") is { } menu &&
                    DealerStorage.Slots(dealer) is { } items)
                    EnsureRows(menu, "SlotsUIs", items, false);
            }
            catch (Exception ex) { Warn(ex); }
        }

        private static void Refresh(object __instance)
        {
            try { Select(__instance, GameBridge.GetMember(__instance, "SelectedDealer") as Component); }
            catch (Exception ex) { Warn(ex); }
        }

        private static void Select(object __instance, Component? __0)
        {
            try
            {
                if (__0 == null) return;
                DealerStorage.Check(__0);
                if (DealerStorage.Slots(__0) is { } items)
                    EnsureRows(__instance, "InventoryEntries", items, true);
            }
            catch (Exception ex) { Warn(ex); }
        }

        private static void CountFree(object __instance)
        {
            try
            {
                if (GameBridge.GetMember(__instance, "SelectedDealer") is not Component dealer || dealer == null ||
                    GameBridge.GetMember(__instance, "_inventoryTextLabel") is not Text label || label == null ||
                    DealerStorage.Slots(dealer) is not { } items) return;
                int total = 0, free = 0;
                foreach (var slot in DispatchNative.Items(items))
                {
                    ++total;
                    if (GameBridge.GetMember(slot, "ItemInstance") == null &&
                        GameBridge.GetMember(slot, "IsLocked") is not true &&
                        GameBridge.GetMember(slot, "IsAddLocked") is not true) ++free;
                }
                if (total == 0) return;
                label.resizeTextForBestFit = true;
                label.resizeTextMaxSize = label.fontSize;
                label.resizeTextMinSize = Math.Min(12, label.fontSize);
                label.text = $"Inventory   {free}/{total} free";
            }
            catch (Exception ex) { Warn(ex); }
        }

        private static void EnsureRows(object screen, string name, object items, bool phone)
        {
            if (GameBridge.GetMember(items, "Count") is not int count || count is < 2 or > 64 ||
                GameBridge.GetMember(screen, name) is not { } existing ||
                GameBridge.GetMember(existing, "Length") is not int length || length < 1 || length >= count) return;
            var rows = DispatchNative.Items(existing).OfType<Component>().ToList();
            if (rows.Count != length || rows.Any(row => row == null)) return;
            Type? element = existing.GetType().GetElementType() ?? existing.GetType().GetGenericArguments().FirstOrDefault();
            var holder = rows[0].transform.parent;
            if (element == null || holder == null || holder.GetComponent<RectTransform>() is not { } parent ||
                rows.Any(row => row.transform.parent != parent)) return;
            var data = Array.CreateInstance(element, count);
            for (int i = 0; i < length; i++) data.SetValue(rows[i], i);
            bool bound = false;
            try
            {
                for (int i = length; i < count; ++i)
                {
                    var copy = Object.Instantiate(rows[i % length].gameObject, parent, false);
                    copy.SetActive(false);
                    copy.name = "Dealer inventory " + (i + 1);
                    var row = phone ? copy.GetComponent<RectTransform>() :
                        GameBridge.GetNativeComponent(copy, "ScheduleOne.UI.ItemSlotUI") as Component;
                    if (row == null) { Object.Destroy(copy); return; }
                    rows.Add(row);
                    data.SetValue(row, i);
                }
                bound = DispatchNative.SetMember(screen, name, GameBridge.UnityArray(existing.GetType(), data));
                if (bound && phone) Fit(parent, rows.ToArray(), length);
            }
            finally
            {
                if (!bound) for (int i = length; i < rows.Count; i++) Object.Destroy(rows[i].gameObject);
            }
        }

        private static void Fit(RectTransform parent, Component[] rows, int original)
        {
            // Keep the phone's stock panel above the customer list. Layout groups
            // position children automatically. Fixed templates repeat on a second row.
            if (parent.GetComponentInParent<ScrollRect>() != null) return;
            if (parent.GetComponent<GridLayoutGroup>() is { } grid)
            {
                int columns = grid.constraint == GridLayoutGroup.Constraint.FixedColumnCount ?
                    Math.Max(1, grid.constraintCount) : original;
                int lines = (rows.Length + columns - 1) / columns;
                float available = parent.rect.height - grid.padding.vertical - grid.spacing.y * (lines - 1);
                if (available > 0 && grid.cellSize.y * lines > available)
                    grid.cellSize = new Vector2(grid.cellSize.x, available / lines);
                return;
            }
            if (parent.GetComponent<HorizontalOrVerticalLayoutGroup>() is { } list)
            {
                bool vertical = list is VerticalLayoutGroup;
                float extent = vertical ? parent.rect.height - list.padding.vertical : parent.rect.width - list.padding.horizontal;
                float size = (extent - list.spacing * (rows.Length - 1)) / rows.Length;
                if (size <= 0) return;
                foreach (var row in rows)
                {
                    var layout = row.GetComponent<LayoutElement>() ?? row.gameObject.AddComponent<LayoutElement>();
                    if (vertical) layout.minHeight = layout.preferredHeight = size;
                    else layout.minWidth = layout.preferredWidth = size;
                }
                return;
            }
            int groups = (rows.Length + original - 1) / original;
            for (int i = 0; i < rows.Length; i++)
            {
                var rect = (RectTransform)rows[i];
                rect.localScale = Vector3.one / groups;
                var pos = rect.anchoredPosition;
                rect.anchoredPosition = new Vector2(pos.x / groups + parent.rect.width *
                    ((i / original + .5f) / groups - .5f), pos.y / groups);
            }
        }

        private static void Warn(Exception ex)
        {
            if (!_warned) Logger.Warning("Dealer view could not expand. " + ex.GetBaseException().Message);
            _warned = true;
        }
    }
}
