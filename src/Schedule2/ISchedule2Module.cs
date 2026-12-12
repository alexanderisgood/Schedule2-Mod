namespace Schedule2
{
    /// <summary>
    /// Contract implemented by each Schedule 2 feature module so <see cref="Schedule2Mod"/>
    /// can discover and drive lifecycle callbacks without cross-file merge conflicts.
    /// </summary>
    public interface ISchedule2Module
    {
        /// <summary>
        /// Lower values initialize first and release scene resources last.
        /// </summary>
        int Order { get; }

        /// <summary>
        /// Called once during <see cref="MelonLoader.MelonMod.OnInitializeMelon"/>.
        /// </summary>
        void Initialize();

        /// <summary>
        /// Called when <see cref="S1API.Lifecycle.GameLifecycle.OnPreLoad"/> fires.
        /// </summary>
        void OnPreLoad();

        /// <summary>
        /// Called when <see cref="S1API.Lifecycle.GameLifecycle.OnLoadComplete"/> fires.
        /// </summary>
        void OnLoadComplete();

        /// <summary>
        /// Called when <see cref="S1API.Lifecycle.GameLifecycle.OnPreSceneChange"/> fires.
        /// </summary>
        void OnPreSceneChange();
    }
}
