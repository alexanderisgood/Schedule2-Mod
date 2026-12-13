using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using S1API.Products;
using Schedule2.Clinic;
using Schedule2.Logistics;
using Schedule2.Market;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Schedule2.Products
{
    internal sealed partial class ProductRecipePanel
    {
        private const string ProductsApp = "ScheduleOne.UI.Phone.ProductManagerApp.ProductManagerApp";
        private static ProductRecipePanel? _current;
        private static Component? _opened;
        private static float _nextCheck;

        private readonly Component _app;
        private readonly RectTransform _root;
        private readonly string? _selectionMember;
        private RectTransform _launcher = null!;
        private RectTransform? _sheet;
        private ScrollRect? _scroll;
        private string? _nativeId, _shownId;
        private int _revision;

        private ProductRecipePanel(Component app, RectTransform screen)
        {
            _app = app;
            _selectionMember = SelectionMember(app.GetType());
            _root = ClinicUI.Panel("Schedule 2 product recipes", screen, Color.clear);
        }

        internal static void Install()
        {
            try
            {
                if (GameBridge.GetGameType(ProductsApp) is { } type &&
                    AccessTools.Method(type, "SetOpen") is { } target)
                    new HarmonyLib.Harmony("schedule2.product-recipes").Patch(target,
                        postfix: new HarmonyMethod(typeof(ProductRecipePanel), nameof(Opened)));
            }
            catch (Exception error) { ClinicUI.ReportFailure("Attaching the Products screen", error); }
        }

        private static void Opened(object __instance)
        {
            _opened = __instance as Component;
            _nextCheck = 0;
        }

        internal static void Tick()
        {
            if (!ClinicModule.Ready) { Reset(); return; }
            if (_current == null && Time.unscaledTime < _nextCheck) return;
            try
            {
                var active = RegionInfluence.ActiveApp();
                // An app panel can outlive a direct switch to another phone app.
                // Check ownership every frame, including while the sheet is open.
                if (_current != null && (active == null || !active.activeInHierarchy || _current._app == null ||
                    _current._root == null || _current._root.parent != active.transform))
                    Reset();

                if (Time.unscaledTime < _nextCheck) return;
                _nextCheck = Time.unscaledTime + .2f;
                if (active == null || !active.activeInHierarchy) return;
                if (GameBridge.NativeSingleton("ScheduleOne.UI.Phone.Phone") is { } phone &&
                    GameBridge.GetMember(phone, "IsOpen") is false)
                {
                    if (_current != null) Reset();
                    return;
                }
                if (_current == null)
                {
                    var app = _opened != null ? _opened :
                        (GameBridge.NativeSingleton(ProductsApp) ?? GameBridge.GetNativeComponent(active, ProductsApp)) as Component;
                    if (app == null || !BelongsTo(app, active.transform)) return;
                    var screen = active.GetComponent<RectTransform>();
                    if (screen == null || screen.rect.width <= 0 || screen.rect.height <= 0) return;
                    _current = new ProductRecipePanel(app, screen);
                    _current.Build();
                }
                else _current.Refresh();
            }
            catch (Exception error)
            {
                Reset();
                _nextCheck = Time.unscaledTime + 2;
                ClinicUI.ReportFailure("Displaying recipes in Products", error);
            }
        }

        private static bool BelongsTo(Component app, Transform active) =>
            app.transform.IsChildOf(active) ||
            GameBridge.GetMember(app, "_screen") is Component screen && screen != null && screen.transform.IsChildOf(active) ||
            GameBridge.GetMember(app, "FavouritesContainer") is Component favourites && favourites != null &&
            favourites.transform.IsChildOf(active);

        internal static void Reset()
        {
            if (_current != null) Remove(_current._root);
            _current = null;
            _opened = null;
            _nextCheck = 0;
        }

        private static void Remove(RectTransform? rect)
        {
            if (rect == null) return;
            rect.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(rect.gameObject);
        }

        // Mono exposes the selection as a field, whereas interop can generate a
        // property. Only read a selected definition or entry, never a row prefab.
        private static string? SelectionMember(Type type)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance |
                BindingFlags.DeclaredOnly;
            var names = type.GetMembers(flags).Where(member => (member switch
                {
                    FieldInfo field => field.FieldType,
                    PropertyInfo property when property.CanRead && property.GetIndexParameters().Length == 0 =>
                        property.PropertyType,
                    _ => null
                })?.Name is "ProductDefinition" or "ProductEntry")
                .Select(m => m.Name)
                .Where(name => !Contains(name, "prefab") && !Contains(name, "template"))
                .ToArray();
            return names.FirstOrDefault(name => Contains(name, "select")) ??
                names.FirstOrDefault(name => Contains(name, "current") || Contains(name, "view") ||
                    Contains(name, "active") || Contains(name, "display")) ??
                (names.Length == 1 ? names[0] : null);

            static bool Contains(string name, string part) => name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private string? SelectedId()
        {
            if (_selectionMember == null || GameBridge.GetMember(_app, _selectionMember) is not { } selected ||
                selected is UnityEngine.Object obj && obj == null) return null;
            var definition = GameBridge.GetMember(selected, "Definition") ?? selected;
            return definition is UnityEngine.Object product && product == null ? null :
                GameBridge.GetMember(definition, "ID") as string;
        }

        // Use the same entries S1API routes into native categories. This also
        // provides a picker on game versions without a readable selection.
        private IEnumerable<(string Id, string Name, Sprite? Icon)> Products()
        {
            if (GameBridge.GetMember(_app, "entries") is { } entries)
            {
                bool found = false;
                foreach (var entry in DispatchNative.Items(entries))
                    if (entry is Component row && row != null &&
                        GameBridge.GetMember(entry, "Definition") is { } definition &&
                        GameBridge.GetMember(definition, "ID") is string id &&
                        GameBridge.GetMember(definition, "Name") is string name)
                    {
                        found = true;
                        yield return (id, name, GameBridge.GetMember(definition, "Icon") as Sprite);
                    }
                if (found) yield break;
            }
            foreach (var product in ProductManager.DiscoveredProducts)
                if (product != null) yield return (product.ID, product.Name, product.Icon);
        }

        private void Open()
        {
            _nativeId = SelectedId();
            Show(_nativeId);
        }

        private void Refresh()
        {
            string? selection = SelectedId();
            if (selection != _nativeId)
            {
                _nativeId = selection;
                PositionLauncher();
                if (_sheet != null) Show(selection);
            }
            else if (_sheet != null && _revision != ProductRecipes.Revision)
                Show(_shownId, _scroll == null ? 0 : _scroll.content.anchoredPosition.y);
        }

        private void Close()
        {
            Remove(_sheet);
            if (_launcher != null) _launcher.gameObject.SetActive(true);
            _sheet = null;
            _scroll = null;
            _shownId = _nativeId = null;
        }
    }
}
