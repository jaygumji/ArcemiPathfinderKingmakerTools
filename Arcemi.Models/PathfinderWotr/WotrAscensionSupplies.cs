using System;
using System.Collections.Generic;
using System.Globalization;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataCheckState;

namespace Arcemi.Models.PathfinderWotr
{
    public sealed partial class WotrStoryGuide
    {
        private sealed class AscensionInventory
        {
            public bool Known { get; }
            public bool FirstHalf { get; }
            public bool SecondHalf { get; }
            public bool Page { get; }
            public long Fresh { get; }
            public long Bolts { get; }
            public bool Knife { get; }

            public AscensionInventory(IEnumerable<ItemModel> inventory)
            {
                if (inventory == null) {
                    return;
                }
                Known = true;
                foreach (var item in inventory) {
                    switch (item.Blueprint) {
                        case "ae263764500eac14fbc1c1b164f22ebd":
                            FirstHalf |= item.Count > 0;
                            break;
                        case "b2e062dac1c7a7d45a21280601f2075f":
                            SecondHalf |= item.Count > 0;
                            break;
                        case "8db1659f4247482cb8ba3d188ea71e64":
                            Page |= item.Count > 0;
                            break;
                        case "b4d15b762b88e714bb61e6e182a050e2":
                            Fresh += Math.Max(0, item.Count);
                            break;
                        case "d9385822b9871ac468e00aa01b68d45a":
                            Knife |= item.Count > 0;
                            break;
                        case "3f832c6ac6f9464cbbb31774eba6ee59":
                            Bolts += Math.Max(0, item.Count);
                            break;
                    }
                }
            }
        }

        private IGameDataChecklist AscensionSupplies(AscensionInventory inventory)
        {
            var checks = new List<GameDataCheck> { AscensionDate() };
            if (inventory.Known) {
                // TE_Final/Answer_0011–0014: the knife substitutes for one crystal at most.
                long total = inventory.Fresh + (inventory.Knife ? 1 : 0);
                checks.Add(new("Midnight Bolts", inventory.Bolts.ToString(), Neutral, "The final proposal accepts a bolt, a fresh crystal or the Purple Stone Knife."));
                checks.Add(new("Crystal total", total.ToString(), total > 0 ? Complete : Pending,
                    $"{inventory.Fresh} fresh · Purple Stone Knife {(inventory.Knife ? "present" : "absent")}. Counts party inventory only."));
                checks.Add(new("Ascension choices", total switch {
                    0 => "No crystals",
                    1 => "You alone",
                    < 5 => "You and Areelu",
                    5 => "You and companions",
                    _ => "Everyone"
                }, Neutral, "At the final choice, 1 allows solo ascension, 2–4 can include Areelu, 5 can include companions and 6 or more can include both. Solo remains an option."));
            }
            return Checklist("Threshold · Date and inventory", checks);
        }

        private GameDataCheck AscensionDate()
        {
            const string title = "15–21 Gozran (April)";
            if (Seen("bb30ee6ab838dac4cba66ca2da58d394")) {
                return new(title, "Answer recorded", Complete, "The answer about today’s date is already in dialogue history.");
            }
            if (Flag("f4d74a70054f419785d6e35cefe7efa5") != null) {
                return new(title, "Override recorded", Complete, "The dialogue’s date override is unlocked.");
            }
            // CalendarRoot.GetStartDate uses the player override or the Calendar asset in blueprint.assets.
            // MonthFromList and DayOfTheMonth both add GameTime to this date.
            var data = _player.GetAccessor().UnderlyingObject;
            DateTime start = new(2015, 8, 16);
            string custom = data["StartDate"]?.ToString();
            if ((!string.IsNullOrEmpty(custom) && !DateTime.TryParse(custom, CultureInfo.InvariantCulture, DateTimeStyles.None, out start))
                || !TimeSpan.TryParse(data["GameTime"]?.ToString(), CultureInfo.InvariantCulture, out var elapsed)
                || elapsed < TimeSpan.Zero || elapsed > DateTime.MaxValue - start) {
                return new(title, "Date unknown", Neutral, "The final conversation checks the month and day, in any year.");
            }
            DateTime date = start + elapsed;
            bool matches = date.Month == 4 && date.Day is >= 15 and <= 21;
            return new(title, matches ? "In range" : "Outside range", matches ? Complete : Pending,
                $"Current date · {date.ToString("d MMMM", CultureInfo.InvariantCulture)}. The check runs when you discuss Pulura’s research.");
        }
    }
}
