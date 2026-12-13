namespace Schedule2.Products
{
    public sealed class LabModule : ISchedule2Module
    {
        public int Order => 5;

        public void Initialize()
        {
            LabStations.Initialize();
            LabProducts.Initialize();
        }

        public void OnPreLoad()
        {
            LabStations.Register();
            LabProducts.Register();
            if (LabSaveData.Unpressed is { } entries) PillBatches.Restore(entries);
            LabProducts.ApplyRanks();
        }

        public void OnLoadComplete()
        {
            try { OnPreLoad(); }
            finally { LabStations.Reattach(); }
            LabProducts.RefreshMarketValues();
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
