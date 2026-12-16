using System.Collections.Generic;

namespace Schedule2.Core.Bellhaven
{
    public static partial class BellhavenPlan
    {
        public enum Activity { Home, Coffee, Work, Errand, Phone, Meet, Rest }

        // All arithmetic is in minutes. S1API's schedule clock expects HHMM,
        // while its timed behaviours take a duration in ordinary minutes.
        public readonly struct Stop
        {
            public readonly Activity Task;
            public readonly Point Place, Facing;
            public readonly int Minute, Duration;
            public int Time => Minute / 60 * 100 + Minute % 60;

            internal Stop(Activity task, int minute, Point place, Point facing, int duration = 0)
            {
                Task = task;
                Minute = minute;
                Place = place;
                Facing = facing;
                Duration = duration;
            }
        }

        // Deterministic on every peer. Quay and foundry shifts start early,
        // while the clubs open late. Pairs meet on opposite sides of a spot.
        private static readonly int[] Start = { 420, 570, 480, 435 };
        public static IEnumerable<Stop> Routine(Resident person)
        {
            int ward = person.WardIndex, slot = person.Slot;
            int start = Start[ward] + (slot * 17 + ward * 11) % 70;
            int lunch = start + 255 + slot % 3 * 10;
            var home = person.Address.Facing;
            var work = person.Workplace.Facing;
            yield return new Stop(Activity.Home, start, person.Home, home);

            if (person.Dealer)
            {
                var shop = person.Address;
                yield return new Stop(Activity.Work, start + 65, person.Work, work);
                yield return new Stop(Activity.Phone, lunch, shop.Position(2, 2.35f), shop.Facing, 50);
                yield return new Stop(Activity.Work, lunch + 75, person.Work, work);
                yield return new Stop(Activity.Errand, start + 475, Dusk[ward * CustomersPerWard + 7], home);
                yield return new Stop(Activity.Work, start + 545, person.Work, work);
            }
            else
            {
                int morning = ward * CustomersPerWard + (slot + 4) % CustomersPerWard;
                var coffee = Dusk[morning];
                yield return new Stop(Activity.Coffee, start + 15, coffee, (Dusk[morning ^ 1] - coffee).Unit, 55);
                yield return new Stop(Activity.Work, start + 85, person.Work, work);

                // A few people cross the canal. The left side of a frontage is
                // free even when a worker and a contract are both present.
                int destination = slot % 3 == 0 ? ward ^ 2 : ward;
                var shop = Addresses[destination * PeoplePerWard + (slot + 7) % CustomersPerWard];
                if (ward == 0 && slot == 2) shop = Laundry;
                if (ward == 1 && slot == 2) shop = Puffs;
                bool kiosk = ward == 0 && slot == 5;
                if (kiosk) shop = Corner;
                bool call = slot % 3 == 1;
                yield return new Stop(call ? Activity.Phone : Activity.Errand, lunch,
                    kiosk ? shop.Position(-1.8f, 1.14f) : shop.Position(-2, 2.35f), shop.Facing, call ? 50 : 0);
                yield return new Stop(Activity.Work, lunch + 85, person.Work, work);
                yield return new Stop(Activity.Meet, Start[ward] + 605 + 14 * (slot / 2),
                    person.Evening, person.EveningFacing);
            }
            int bedtime = Start[ward] + 780 + (slot * 19) % 65;
            // Dealers have a separate native home event for recruitment and
            // travel. Keep that slot available for the dealer controller.
            if (person.Dealer) yield return new Stop(Activity.Home, bedtime, person.Home, home);
            else yield return new Stop(Activity.Rest, bedtime, person.Threshold, home, 1440 + start - bedtime);
        }
    }
}
