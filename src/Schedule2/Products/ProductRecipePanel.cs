using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Schedule2.Clinic;
using Schedule2.Logistics;
using Schedule2.Market;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Schedule2.Products
{
    internal sealed class ProductRecipePanel
    {
        private const string ProductsApp = "ScheduleOne.UI.Phone.ProductManagerApp.ProductManagerApp";
        private static ProductRecipePanel? _current;
        private static Component? _opened;
        private static GameObject? _otherApp;
        private static float _retryAt;
        private static float _nextCheck;

        private readonly GameObject _owner;
        private readonly Component? _app;
        private readonly RectTransform _root;
        private readonly RecipeBook _book;
        private readonly RectTransform _launcher;
        private string? _selectionMember;
        private string? _nativeId;

        private ProductRecipePanel(GameObject owner, Component? app, RectTransform root)
        {
            _owner = owner;
            _app = app;
            _root = root;
            _book = new RecipeBook(root, () => _launcher!.gameObject.SetActive(true));
            var button = ClinicUI.Button("Show Recipe", root, "Show Recipe", 22, Open, out var label,
                ClinicUI.Green, ClinicUI.Sheet);
            label.fontStyle = FontStyle.Bold;
            ClinicUI.Fit(label, 13);
            _launcher = button.GetComponent<RectTransform>();
            // Anchor in the app's own coordinate system. The phone can still be
            // rotating or have a zero-sized canvas on the frame SetOpen fires.
            float width = Mathf.Clamp(158 / Mathf.Max(1, root.rect.width), .16f, .34f);
            float height = Mathf.Clamp(48 / Mathf.Max(1, root.rect.height), .055f, .105f);
            ClinicUI.Stretch(_launcher, new Vector2(.98f - width, .98f - height), new Vector2(.98f, .98f));
            ClinicUI.Round(button.GetComponent<Image>());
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
            _otherApp = null;
            _nextCheck = 0;
        }

        internal static void Tick()
        {
            if (!ClinicModule.Ready) { Reset(); return; }
            if (MarketMessages.PhoneClosed) return;
            if (_current == null && Time.unscaledTime < _nextCheck) return;
            try
            {
                var active = RegionInfluence.ActiveApp();
                if (_current != null && (_current._root == null || !_current._root.gameObject.activeInHierarchy ||
                    _current._owner != active || active == null || !active.activeInHierarchy))
                    Detach();

                if (Time.unscaledTime < _nextCheck) return;
                _nextCheck = Time.unscaledTime + .2f;
                if (active == null || !active.activeInHierarchy) return;
                if (_current == null)
                {
                    // A different app can stay selected for minutes. Avoid walking
                    // Products' category rows on every poll, but retry missed hooks.
                    if (_otherApp == active && Time.unscaledTime < _retryAt) return;
                    Component? app = _opened;
                    if (app == null)
                    {
                        try
                        {
                            app = (GameBridge.NativeSingleton(ProductsApp) ??
                                GameBridge.GetNativeComponent(active, ProductsApp)) as Component;
                        }
                        catch (Exception error) { ClinicUI.ReportFailure("Finding the Products controller", error); }
                    }
                    var screen = ScreenFor(active, app);
                    if (screen == null)
                    {
                        _otherApp = active;
                        _retryAt = Time.unscaledTime + 1f;
                        return;
                    }
                    _otherApp = null;
                    if (screen.rect.width < 1 || screen.rect.height < 1) return;
                    var root = ClinicUI.Panel("Schedule 2 product recipes", screen, Color.clear);
                    try
                    {
                        if (screen.GetComponent<LayoutGroup>() != null)
                            root.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                        ClinicUI.Stretch(root, Vector2.zero, Vector2.one);
                        _current = new ProductRecipePanel(active, app, root);
                    }
                    catch { Remove(root); throw; }
                }
                _current.Refresh();
            }
            catch (Exception error)
            {
                Detach();
                _nextCheck = Time.unscaledTime + 2;
                ClinicUI.ReportFailure("Displaying recipes in Products", error);
            }
        }

        // The controller and UIScreen can live outside the active app panel.
        // Use the actual Products panel or one of its native category rows as
        // evidence of ownership. Never mount on a shared parent phone canvas.
        private static RectTransform? ScreenFor(GameObject active, Component? app)
        {
            string key = active.name.Replace(" ", "").Replace("(Clone)", "").ToLowerInvariant();
            bool products = key is "products" or "productsapp" or "productmanager" or
                "productmanagerapp" or "productapp" or "productmanagement";
            var panel = active.GetComponent<RectTransform>();
            if (products && panel != null) return panel;
            Transform? anchor = null;
            if (app != null)
            {
                if (Inside(app) || Inside(GameBridge.GetMember(app, "_screen")) ||
                    Inside(GameBridge.GetMember(app, "FavouritesContainer"))) products = true;
                if (anchor == null && GameBridge.GetMember(app, "ProductTypeContainers") is { } containers)
                    foreach (var group in DispatchNative.Items(containers))
                        if (Inside(group)) { products = true; break; }
            }
            if (!products) return null;
            if (panel != null) return panel;
            RectTransform? screen = null;
            for (var t = anchor; t != null && t != active.transform; t = t.parent)
                if (t.GetComponent<RectTransform>() is { } child && child != null) screen = child;
            return screen ?? active.GetComponentInChildren<RectTransform>();

            bool Inside(object? value)
            {
                var t = value switch
                {
                    GameObject go when go != null => go.transform,
                    Component c when c != null => c.transform,
                    _ => null
                };
                if (t == null || !t.IsChildOf(active.transform)) return false;
                anchor = t;
                return true;
            }
        }

        private static void Detach()
        {
            if (_current != null) Remove(_current._root);
            _current = null;
        }

        internal static void Reset()
        {
            Detach();
            _opened = null;
            _otherApp = null;
            _nextCheck = 0;
        }

        internal static void Remove(RectTransform? rect)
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
            if (_app == null) return null;
            try
            {
                _selectionMember ??= SelectionMember(_app.GetType()) ?? "";
                if (_selectionMember.Length == 0 || GameBridge.GetMember(_app, _selectionMember) is not { } selected ||
                    selected is UnityEngine.Object obj && obj == null) return null;
                var definition = GameBridge.GetMember(selected, "Definition") ?? selected;
                return definition is UnityEngine.Object product && product == null ? null :
                    GameBridge.GetMember(definition, "ID") as string;
            }
            catch (Exception error)
            {
                ClinicUI.ReportFailure("Reading the selected product", error);
                _selectionMember = "";
                return null;
            }
        }

        private void Open()
        {
            if (_current != this) return;
            _nativeId = SelectedId();
            _launcher.gameObject.SetActive(false);
            _book.Show(_nativeId);
        }

        private void Refresh()
        {
            // Native category rebuilding can add panels over the launcher.
            if (_root.GetSiblingIndex() + 1 < _root.parent.childCount) _root.SetAsLastSibling();
            if (!_book.IsOpen) return;
            string? selection = SelectedId();
            if (selection != null && selection != _nativeId) _book.Show(selection);
            else _book.Refresh();
            _nativeId = selection;
        }
    }
}
