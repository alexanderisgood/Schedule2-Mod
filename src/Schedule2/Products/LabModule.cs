namespace Schedule2.Products
{
    public sealed class LabModule : ISchedule2Module
    {
        public int Order => 5;

        public void Initialize()
        {
            LabProducts.Initialize();
            LabStations.Initialize();
        }

        public void OnPreLoad()
        {
            LabProducts.Register();
            if (LabSaveData.Unpressed is { } entries) PillBatches.Restore(entries);
            LabStations.Register();
            LabProducts.ApplyRanks();
        }

        public void OnLoadComplete()
        {
            OnPreLoad();
            LabStations.Reattach();
            LabProducts.StockWarehouse();
            LabProducts.RegisterUnlocks();
        }

        public void OnPreSceneChange()
        {
            DrugScreenEffects.Reset();
            LabStations.Reset();
            LabSaveData.Reset();
        }
    }
}
