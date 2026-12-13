namespace Schedule2.Products
{
    public sealed class OpioidProductModule : ISchedule2Module
    {
        public int Order => 0;

        public void Initialize()
        {
            GuestConsumption.Install();
            OpioidRegistry.Initialize();
            HotBatchSystem.Register();
            MixingStations.Install();
            NativeMixRecipes.Install();
            ProductRecipePanel.Install();
            BuyerScare.Register();
            CustomerSales.Register();
        }

        public void OnPreLoad()
        {
            OpioidRegistry.OnPreLoad();
            OpioidRecipes.PatchCutQuality();
            OpioidRecipes.Register();
            OpioidRecipes.RestoreCuts(Clinic.ClinicSaveData.State.CutRecipeDepths);
        }

        public void OnLoadComplete()
        {
            OnPreLoad();
            OpioidRegistry.RefreshMarketValues();
            BatchProducts.RestorePresentations();
            OpioidRegistry.StockCuttingAgent();
            OpioidEquipPresentation.Start();
        }
        public void OnPreSceneChange()
        {
            OpioidRecipes.SetAvailability(false, false);
            OpioidRecipes.SetCutAvailability(0);
            OpioidConsumption.Reset();
            OpioidEquipPresentation.Stop();
        }
    }
}
