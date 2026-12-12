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

        private static ClinicSaveData? _current;
        private static ClinicMemory _unbound = new ClinicMemory();

        internal static ClinicMemory State => _current?._clinic ?? _unbound;

        public override SaveableLoadOrder LoadOrder => SaveableLoadOrder.BeforeBaseGame;

        protected override void OnCreated() => _current = this;
        protected override void OnLoaded()
        {
            _current = this;
            OpioidRecipes.RestoreCuts(_clinic.CutRecipeDepths);
        }

        internal static void Reset()
        {
            if (_current != null)
                _current._clinic = new ClinicMemory();
            _current = null;
            _unbound = new ClinicMemory();
        }
    }
}
