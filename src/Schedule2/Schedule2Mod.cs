using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MelonLoader;
using S1API.Lifecycle;
using S1API.Logging;
using Schedule2.Arcade;
using Schedule2.Assets;
using Schedule2.Config;
using Schedule2.Core.Performance;
using Schedule2.Market;
using Schedule2.Playtest;
using Schedule2.Properties;
using Schedule2.Products;

[assembly: MelonInfo(typeof(Schedule2.Schedule2Mod), "Schedule 2", "0.1.163", "Schedule2 Team")]
[assembly: MelonGame("TVGS", "Schedule I")]
[assembly: MelonOptionalDependencies("MapExpansions")]

namespace Schedule2
{
    /// <summary>
    /// MelonLoader entry point for Schedule 2. Discovers all concrete <see cref="ISchedule2Module"/>
    /// implementations in the executing assembly and forwards <see cref="GameLifecycle"/> events.
    /// </summary>
    public sealed class Schedule2Mod : MelonMod
    {
        private static readonly Log Logger = new Log("Schedule2");
        private readonly List<ISchedule2Module> _modules = new List<ISchedule2Module>();
        private bool _lifecycleSubscribed;

        public override void OnInitializeMelon()
        {
            ModConfig.Initialize();
            BatchJoin.Install();
            PlaytestSettings.Initialize();
            try
            {
                BundleLoader.Initialize();
            }
            catch (Exception ex)
            {
                Logger.Warning($"Could not initialize the Schedule 2 asset bundle: {ex.GetBaseException().Message}");
            }

            DiscoverModules();

            foreach (ISchedule2Module module in _modules)
            {
                try
                {
                    module.Initialize();
                }
                catch (Exception ex)
                {
                    Logger.Error($"Module '{module.GetType().Name}' failed during Initialize(): {ex}");
                }
            }

            SubscribeLifecycleEvents();
            Logger.Msg($"Schedule 2 initialized with {_modules.Count} module(s).");
        }

        // On process exit Melon deinitialization can run after Unity tears down native
        // assets. Release the bundle while Unity is still handling the quit event.
        public override void OnApplicationQuit()
        {
            Inventory.BackpackModule.Stop();
            Boards.BoostBoard.Stop();
            DrugScreenEffects.Reset();
            ArcadeModule.Stop();
            BundleLoader.Unload(false);
        }

        public override void OnDeinitializeMelon()
        {
            Bellhaven.Town.Release();
            Logistics.ClientConfigurationSync.Clear();
            Logistics.ClientVehicleVisibility.Clear();
            Logistics.ManagementUiGuards.Clear();
            Properties.GuestPlacementSync.Clear();
            SteamGuestSessions.Unbind();
            UnsubscribeLifecycleEvents();
            CartelPresence.Stop();
            PatrolShift.Stop();
            GuestOfficerVisibility.Stop();
            ProductRecipePanel.Reset();
            Boards.BoostBoard.Stop();
            MarketMessages.Reset();
            CoopLink.Reset();
            NelsonCall.Reset();
            BunkerJoin.Unregister();
            DrugScreenEffects.Reset();
            ArcadeModule.Stop();
            // Also support unloading the mod in a running game. Unload clears the
            // handle, so a prior quit callback leaves nothing to unload here.
            BundleLoader.Unload(false);
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            // Subscribe before the property and product preload work can hold
            // up the first snapshot. OnPreLoad rechecks the live network manager.
            if (sceneName == "Main")
            {
                SteamGuestSessions.Bind();
                BunkerJoin.Begin();
                Bellhaven.Town.Prepare();
            }
            BunkerProperty.SceneLoaded(sceneName);
        }

        // MapExpansions places the donor property during Main initialization.
        // Prepare the floors as soon as that completes, before the next refresh
        // interval and before a joining guest handles furniture for those grids.
        public override void OnSceneWasInitialized(int buildIndex, string sceneName)
        {
            if (sceneName == "Main" && VisibilityClient.IsRemote()) BunkerProperty.TryPrepare();
        }

        public override void OnUpdate()
        {
            FrameTiming.BeginFrame(Logger);
            // The local press must release its camera even while the connection
            // or the clinic is changing state.
            using (FrameTiming.Measure(FrameArea.Gameplay)) PressLever.Tick();
            using (FrameTiming.Measure(FrameArea.Coop))
            {
                BunkerJoin.Tick();
                CoopLink.Tick();
            }
            using (FrameTiming.Measure(FrameArea.Gameplay))
            {
                Bellhaven.Town.Animate();
                Boards.BoostBoard.Tick();
                Inventory.BackpackModule.Tick();
                Growing.MushroomMisting.Tick();
                DrugScreenEffects.RestoreCamera();
            }
            using (FrameTiming.Measure(FrameArea.Phone))
            {
                MarketMessages.UpdateNameInput();
                MixingJournalApp.Tick();
                CustomerPhoneApp.Tick();
                Logistics.DispatchPhoneApp.Tick();
                ProductRecipePanel.Tick();
                RegionInfluence.Tick();
                CustomerAddictionUI.UpdateHover();
            }
            using (FrameTiming.Measure(FrameArea.Bunker)) BunkerProperty.Tick();
            // A failed driver route or clipboard refresh must not stop standing orders.
            using (FrameTiming.Measure(FrameArea.Dispatch)) Logistics.ManagerService.Tick();
            using (FrameTiming.Measure(FrameArea.Gameplay))
            {
                NelsonCall.Tick();
                ArcadeModule.Tick();
            }
        }

        public override void OnFixedUpdate()
        {
            using var timing = FrameTiming.Measure(FrameArea.BoardPhysics);
            Boards.BoostBoard.PhysicsTick();
        }

        public override void OnLateUpdate()
        {
            Logistics.ClientConfigurationSync.LateUpdate();
            using var timing = FrameTiming.Measure(FrameArea.LateUpdate);
            PlaytestSettings.LateUpdate();
            DrugScreenEffects.LateUpdate();
            Inventory.BackpackArt.LateUpdate();
            ArcadeLink.LateUpdate();
            MarketMessages.KeepGroupPinned();
            GuestOfficerVisibility.Tick();
        }

        private void DiscoverModules()
        {
            _modules.Clear();

            Type moduleInterface = typeof(ISchedule2Module);
            Assembly assembly = Assembly.GetExecutingAssembly();

            IEnumerable<Type> candidateTypes;
            try
            {
                candidateTypes = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                candidateTypes = ex.Types.Where(t => t != null)!;
                Logger.Warning($"Partial type load during module discovery: {ex.Message}");
            }

            List<ISchedule2Module> discovered = new List<ISchedule2Module>();
            foreach (Type type in candidateTypes)
            {
                if (type == null || type.IsAbstract || type.IsInterface)
                {
                    continue;
                }

                if (!moduleInterface.IsAssignableFrom(type))
                {
                    continue;
                }

                try
                {
                    if (Activator.CreateInstance(type) is ISchedule2Module instance)
                    {
                        discovered.Add(instance);
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error($"Failed to instantiate module '{type.FullName}': {ex}");
                }
            }

            discovered.Sort((a, b) => a.Order.CompareTo(b.Order));
            _modules.AddRange(discovered);
        }

        private void SubscribeLifecycleEvents()
        {
            if (_lifecycleSubscribed)
            {
                return;
            }

            GameLifecycle.OnPreLoad += HandlePreLoad;
            GameLifecycle.OnLoadComplete += HandleLoadComplete;
            GameLifecycle.OnPreSceneChange += HandlePreSceneChange;
            _lifecycleSubscribed = true;
        }

        private void UnsubscribeLifecycleEvents()
        {
            if (!_lifecycleSubscribed)
            {
                return;
            }

            GameLifecycle.OnPreLoad -= HandlePreLoad;
            GameLifecycle.OnLoadComplete -= HandleLoadComplete;
            GameLifecycle.OnPreSceneChange -= HandlePreSceneChange;
            _lifecycleSubscribed = false;
        }

        private void HandlePreLoad()
        {
            SteamGuestSessions.Bind();
            FrameTiming.Reset();
            foreach (ISchedule2Module module in _modules)
            {
                try
                {
                    module.OnPreLoad();
                }
                catch (Exception ex)
                {
                    Logger.Error($"Module '{module.GetType().Name}' failed during OnPreLoad(): {ex}");
                }
            }
        }

        private void HandleLoadComplete()
        {
            SteamGuestSessions.Bind();
            foreach (ISchedule2Module module in _modules)
            {
                try
                {
                    module.OnLoadComplete();
                }
                catch (Exception ex)
                {
                    Logger.Error($"Module '{module.GetType().Name}' failed during OnLoadComplete(): {ex}");
                }
            }
            FrameTiming.Reset(loaded: true);
        }

        private void HandlePreSceneChange()
        {
            FrameTiming.Reset();
            ProductRecipePanel.Reset();
            CoopLink.Reset();
            NelsonCall.Reset();
            // Scene modules can edit the same terrain and instanced foliage. The clinic
            // holds a snapshot of the bunker's edits, so unwind in reverse load order.
            for (int index = _modules.Count - 1; index >= 0; index--)
            {
                var module = _modules[index];
                try
                {
                    module.OnPreSceneChange();
                }
                catch (Exception ex)
                {
                    Logger.Error($"Module '{module.GetType().Name}' failed during OnPreSceneChange(): {ex}");
                }
            }
        }
    }
}
