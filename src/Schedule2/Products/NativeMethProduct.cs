using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using S1API.Items;
using S1API.Logging;
using S1API.Products;
using S1API.Property;
using Schedule2.Core.Products;
using Schedule2.Logistics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Schedule2.Products
{
    // Reconcile only the base game product when Products opens. A definition
    // being registered as a template or a blend using its family proves nothing
    // about which products a particular save has discovered.
    public sealed class NativeMethProduct : ISchedule2Module
    {
        private static readonly Log Logger = new("Schedule2.Products");
        private static MethodInfo _create = null!;
        private static bool _ready, _warned;
        private static float _nextStorageCheck;

        public int Order => 6;
        public void OnPreLoad() => OnPreSceneChange();
        public void OnLoadComplete() => _ready = true;
        public void OnPreSceneChange()
        {
            _ready = _warned = false;
            _nextStorageCheck = 0;
        }

        public void Initialize()
        {
            try
            {
                const string name = "ScheduleOne.UI.Phone.ProductManagerApp.ProductManagerApp";
                var app = GameBridge.GetGameType(name) ?? throw new TypeLoadException(name);
                var definition = GameBridge.GetGameType("ScheduleOne.Product.ProductDefinition")
                    ?? throw new TypeLoadException("ProductDefinition");
                var open = AccessTools.Method(app, "SetOpen", new[] { typeof(bool) })
                    ?? throw new MissingMethodException(name, "SetOpen");
                _create = AccessTools.Method(app, "CreateEntry", new[] { definition })
                    ?? throw new MissingMethodException(name, "CreateEntry");
                var harmony = new HarmonyLib.Harmony("schedule2.native-meth");
                harmony.Patch(open, postfix: new HarmonyMethod(typeof(NativeMethProduct), nameof(Opened))
                    { priority = Priority.Last });
                harmony.Patch(_create, postfix: new HarmonyMethod(typeof(NativeMethProduct), nameof(Created))
                    { priority = Priority.Last });
            }
            catch (Exception error) { Warn(error); }
        }

        private static void Opened(Component __instance, bool __0)
        {
            if (!_ready || !__0 || __instance == null) return;
            try
            {
                if (ItemManager.GetDefinition(MethProductRecovery.Id) is not MethDefinition meth ||
                    !MethProductRecovery.IsBaseProduct(meth.ID) ||
                    GameBridge.NativeProduct(meth) is not Object native || native == null) return;

                if (!MethProductRecovery.EnsureDiscovered(GameBridge.IsHost,
                        () => Contains(ProductManager.DiscoveredProducts),
                        () => Contains(ProductManager.ListedProducts) || Contains(ProductManager.FavouritedProducts) ||
                              HasStock(native),
                        () => Discover(meth.ID))) return;

                // Read after discovery, as its own event may have created the row.
                if (GameBridge.GetMember(__instance, "entries") is not { } entries) return;
                var row = MethProductRecovery.FindOrCreateRow(() => FindRow(entries, native),
                    () => _create.Invoke(__instance, new object[] { native }));
                if (row != null) Route(__instance, row);
            }
            catch (Exception error) { Warn(error); }
        }

        private static bool Contains(ProductDefinition[] definitions) =>
            definitions.OfType<MethDefinition>().Any(product => MethProductRecovery.IsBaseProduct(product.ID));

        private static bool HasStock(Object native)
        {
            foreach (var (slot, id) in GameBridge.CarriedItems())
                if (MethProductRecovery.IsBaseProduct(id) && GameBridge.GetMember(slot, "ItemInstance") is { } item &&
                    GameBridge.GetMember(item, "Quantity") is int count &&
                    MethProductRecovery.IsStock(id, count, GameBridge.GetMember(item, "Definition") as Object == native))
                    return true;

            // Only check owned storage on demand, and avoid repeated scans when
            // toggling the app in a save that hasn't reached this product yet.
            if (Time.unscaledTime < _nextStorageCheck) return false;
            _nextStorageCheck = Time.unscaledTime + 30f;
            return PropertyManager.GetOwnedProperties().SelectMany(DispatchNative.PropertyStock)
                .Any(stock => MethProductRecovery.IsBaseProduct(stock.Id) &&
                    MethProductRecovery.IsStock(stock.Id, stock.Quantity,
                        GameBridge.GetMember(stock.Item, "Definition") as Object == native));
        }

        private static void Discover(string id)
        {
            if (GameBridge.NativeSingleton("ScheduleOne.Product.ProductManager") is not { } manager ||
                DispatchNative.Method(manager, "SetProductDiscovered", 3) is not { } discover) return;
            // Same host path as S1API's Discover(false). Never auto-list.
            discover.Invoke(manager, new object?[] { null, id, false });
        }

        // Includes late native discoveries and replication to guests. Only the
        // normal entries list is eligible, never the separate favourite rows.
        private static void Created(Component __instance, Object __0)
        {
            if (!_ready || __instance == null || __0 == null) return;
            try
            {
                if (MethProductRecovery.IsBaseProduct(GameBridge.GetMember(__0, "ID") as string) &&
                    ItemManager.GetDefinition(MethProductRecovery.Id) is MethDefinition meth &&
                    GameBridge.NativeProduct(meth) as Object == __0 &&
                    GameBridge.GetMember(__instance, "entries") is { } entries &&
                    FindRow(entries, __0) is { } row) Route(__instance, row);
            }
            catch (Exception error) { Warn(error); }
        }

        private static Component? FindRow(object entries, Object native) =>
            DispatchNative.Items(entries).OfType<Component>().FirstOrDefault(row =>
                row != null && GameBridge.GetMember(row, "Definition") as Object == native);

        private static void Route(Component app, Component row)
        {
            // "Enteries" is the spelling in the game's ProductTypeContainer.
            var sections = DispatchNative.Members(app, "ProductTypeContainers").OfType<Component>()
                .Where(section => section != null).ToArray();
            var target = sections.FirstOrDefault(section => !MethProductRecovery.IsCustomSection(section.name) &&
                (GameBridge.GetMember(section, "_drugType") ?? GameBridge.GetMember(section, "DrugType")) is Enum family &&
                Convert.ToInt32(family) == (int)DrugType.Methamphetamine);
            if (target == null || GameBridge.GetMember(target, "Enteries") is not Transform parent || parent == null) return;
            if (row.transform.parent != parent)
            {
                var source = sections.FirstOrDefault(section => MethProductRecovery.IsCustomSection(section.name) &&
                    GameBridge.GetMember(section, "Enteries") as Transform == row.transform.parent);
                if (source == null) return;
                row.transform.SetParent(parent, false);
                DispatchNative.Method(source, "RefreshNoneDisplay", 0)?.Invoke(source, null);
            }
            DispatchNative.Method(target, "RefreshNoneDisplay", 0)?.Invoke(target, null);
        }

        private static void Warn(Exception error)
        {
            if (_warned) return;
            _warned = true;
            Logger.Warning($"Could not refresh the native meth entry. {error.GetBaseException().Message}");
        }
    }
}
