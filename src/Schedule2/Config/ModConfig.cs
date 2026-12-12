using MelonLoader;

namespace Schedule2.Config
{
    /// <summary>
    /// MelonPreferences configuration for Schedule 2.
    /// </summary>
    public static class ModConfig
    {
        private const string CategoryName = "Schedule2";

        private static MelonPreferences_Category? _category;
        private static MelonPreferences_Entry<float>? _difficultyMultiplier;
        private static MelonPreferences_Entry<float>? _policeHeatMultiplier;
        private static MelonPreferences_Entry<bool>? _enableDebugHotkeys;
        private static MelonPreferences_Entry<int>? _clinicOpenHour;
        private static MelonPreferences_Entry<int>? _clinicCloseHour;
        private static MelonPreferences_Entry<bool>? _allowFallbackPrimitives;
        private static MelonPreferences_Entry<bool>? _playtestToolsEnabled;
        private static MelonPreferences_Entry<bool>? _reduceEffectMotion, _effectSound;

        public static float DifficultyMultiplier => _difficultyMultiplier?.Value ?? 1.0f;
        public static float PoliceHeatMultiplier => _policeHeatMultiplier?.Value ?? 1.0f;
        public static bool EnableDebugHotkeys => _enableDebugHotkeys?.Value ?? false;
        public static int ClinicOpenHour => _clinicOpenHour?.Value ?? 800;
        public static int ClinicCloseHour => _clinicCloseHour?.Value ?? 1800;
        public static bool AllowFallbackPrimitives => _allowFallbackPrimitives?.Value ?? true;
        internal static bool PlaytestToolsEnabled => _playtestToolsEnabled?.Value ?? false;
        internal static bool ReduceEffectMotion => _reduceEffectMotion?.Value ?? false;
        internal static bool EffectSound => _effectSound?.Value ?? true;

        internal static void SetEffectOptions(bool reduced, bool sound)
        {
            if (_reduceEffectMotion == null || _effectSound == null) return;
            _reduceEffectMotion.Value = reduced;
            _effectSound.Value = sound;
            _category?.SaveToFile(false);
        }

        internal static void SetPlaytestToolsEnabled(bool enabled)
        {
            if (_playtestToolsEnabled == null) return;
            _playtestToolsEnabled.Value = enabled;
            _category?.SaveToFile(false);
        }

        public static void Initialize()
        {
            if (_category != null)
            {
                return;
            }

            _category = MelonPreferences.CreateCategory(CategoryName, "Schedule 2 Settings");
            _difficultyMultiplier = _category.CreateEntry(
                "DifficultyMultiplier",
                1.0f,
                "Difficulty Multiplier",
                "Scales scam minigame suspicion gain and timing pressure.");
            _policeHeatMultiplier = _category.CreateEntry(
                "PoliceHeatMultiplier",
                1.0f,
                "Police Heat Multiplier",
                "Scales police heat and audit intensity from clinic busts and hot-batch ODs.");
            _enableDebugHotkeys = _category.CreateEntry(
                "EnableDebugHotkeys",
                false,
                "Enable Debug Hotkeys",
                "Enables developer diagnostic hotkeys when true.");
            _clinicOpenHour = _category.CreateEntry(
                "ClinicOpenHour",
                800,
                "Clinic Open Hour",
                "24-hour HHMM opening time for Vance Walk-In Pain & Wellness.");
            _clinicCloseHour = _category.CreateEntry(
                "ClinicCloseHour",
                1800,
                "Clinic Close Hour",
                "24-hour HHMM closing time for Vance Walk-In Pain & Wellness.");
            _allowFallbackPrimitives = _category.CreateEntry(
                "AllowFallbackPrimitives",
                true,
                "Allow Fallback Primitives",
                "Builds procedural Schedule I-styled primitive meshes if schedule2.bundle is unavailable.");
            _playtestToolsEnabled = _category.CreateEntry("PlaytestToolsEnabled", false, "Playtest tools");
            _reduceEffectMotion = _category.CreateEntry("ReduceEffectMotion", false, "Reduce effect motion",
                "Disable camera movement, the idle slump and animated screen patterns. Keep the in-world activities.");
            _effectSound = _category.CreateEntry("EffectSound", true, "Effect sounds",
                "Play the local sound cues and music for Schedule 2 products.");
        }
    }
}
