using S1API.Internal.Abstraction;
using S1API.Saveables;
using Schedule2.Core.Clinic;
using Schedule2.Products;

namespace Schedule2.Clinic
{
    public sealed class ClinicSaveData : Saveable
    {
        [SaveableField("Clinic")]
        private ClinicMemory _clinic = new ClinicMemory();

        private static readonly SaveBinding<ClinicSaveData> Binding = new(data => data._clinic = new());
        private static ClinicMemory _unbound = new ClinicMemory();

        internal static ClinicMemory State => Binding.Current?._clinic ?? _unbound;

        public override SaveableLoadOrder LoadOrder => SaveableLoadOrder.BeforeBaseGame;

        protected override void OnCreated() => Binding.Created(this);
        protected override void OnLoaded()
        {
            Binding.Loaded(this);
            OpioidRecipes.RestoreCuts(_clinic.CutRecipeDepths);
        }

        internal static void Reset()
        {
            Binding.Leave();
            _unbound = new ClinicMemory();
        }
    }
}
