using System.Collections.Generic;

namespace Schedule2.Core.Minigame
{
    public sealed class AilmentCoverStory
    {
        public AilmentCoverStory(string id, string name, string missingActivity)
        {
            Id = id;
            Name = name;
            MissingActivity = missingActivity;
        }

        public string Id { get; }
        public string Name { get; }
        public string MissingActivity { get; }
    }

    public static class AilmentDatabase
    {
        public static IReadOnlyList<AilmentCoverStory> All { get; } = new[]
        {
            new AilmentCoverStory("bronchitis", "Dry Bronchitis", "Choir practice"),
            new AilmentCoverStory("back-sprain", "L4 Lower Back Sprain", "Moving boxes"),
            new AilmentCoverStory("wisdom-tooth", "Post-Wisdom-Tooth Pain", "Sunday lunch"),
            new AilmentCoverStory("migraine", "Cluster Migraine", "Movie night"),
            new AilmentCoverStory("rotator-cuff", "Torn Rotator Cuff", "Softball"),
            new AilmentCoverStory("ankle-strain", "Ankle Strain", "Dog walking")
        };
    }
}
