using static Arcemi.Models.GameDataCheckState;

namespace Arcemi.Models.PathfinderWotr
{
    public sealed partial class WotrStoryGuide
    {
        private sealed record MythicChoice(string Path, string Scene, string Dialog, Reply Answer, string Effect, GameDataCheckState State);
        private static readonly MythicChoice[] MythicChoices = [
            new("Trickster", "Blackwing Library", "36f4d2c5e53171d4e9bcfb2a54beffef",
                new("8e1bf1034cd7b6c449477b3888d2a659", "6b13970d-3975-4005-8fc7-f2464b972ee6", "Give in to the strange instinct before the fire."), "Fool Caleb", Complete),
            new("Trickster", "Blackwing Library", "36f4d2c5e53171d4e9bcfb2a54beffef",
                new("52c5fde99b42c45429752aa475d1a250", "cdb98d4c-a091-4e16-ab60-023b9b0817c0", "Give in to the strange instinct after the fire."), "Fool Caleb", Complete),
            new("Aeon", "Market Square", "226437fa02e7ad34c928c2bf5efba6eb",
                new("75478710b3ba0e14b9083f34a239c363", "9b19f99a-9351-4668-a182-d0c4a3cff4c1", "Keep the aeon’s power."), "Accept the power", Complete),
            new("Aeon", "Gray Garrison", "b24b879dad653a74d8105f377f2ab1a1",
                new("5a764481cc299b545adaee85b07dd627", "e7eed896-dbbb-4a8f-b9bd-bd105a6774f2", "Return the celestials to their rightful plane."), "Keep Aeon", Complete),
            new("Aeon", "Gray Garrison", "b24b879dad653a74d8105f377f2ab1a1",
                new("c40a489a789198d4691b71c96f7d49ae", "8a0c05a2-d4ea-441d-a7db-47b6847015ec", "Destroy the stone with the angels inside."), "Lose Aeon", Failed),
            new("Aeon", "Gray Garrison", "b24b879dad653a74d8105f377f2ab1a1",
                new("91a0b72bdcd5809409760cb25ad7d8c3", "1e9a9a39-82a1-4f99-80a7-8fa4cf9d698b", "Cleanse the stone and destroy the fallen celestials."), "Lose Aeon", Failed),
            new("Aeon", "Gray Garrison", "b24b879dad653a74d8105f377f2ab1a1",
                new("918fc34e4155c54418644827bf1d6e98", "c95fd495-619f-4eef-9a4b-233449fefd62", "Unleash demonic fury."), "Lose Aeon", Failed),
            new("Aeon", "Gray Garrison", "b24b879dad653a74d8105f377f2ab1a1",
                new("8290a5228f71de247b0d7ce520ab37cf", "75e29842-2e0d-4e35-b967-0531ebb76505", "Offer peace to the red warriors."), "Lose Aeon", Failed),
            new("Azata", "Desna’s temple", "5bf07a1045808ba4b81bb8382222fe1c",
                new("ad6aaac22d6bd65489603117f6a68a62", "6a3099dd-e8b6-415d-ac67-af2ab7d7c585", "Accept the offer in Elysium."), "Accept", Complete),
            new("Azata", "Desna’s temple", "5bf07a1045808ba4b81bb8382222fe1c",
                new("613b35ec7d383d24fa640320459c1f63", "8c648077-a69b-4289-b18a-cf62da51d670", "Refuse the offer in Elysium."), "Lose Azata", Failed),
            new("Lich", "Lost Chapel", "484953d7dfcc1244fadfdeab34a363ff",
                new("6bdbf6a00cf922449a40f544da1341c1", "5b1e458e-d9f0-4665-b48b-26e950b0d79f", "Give Zacharius his wand."), "Return the wand", Complete),
            new("Lich", "Lost Chapel", "484953d7dfcc1244fadfdeab34a363ff",
                new("0ef1d31193eae644f9e319a95c146c25", "887641df-5993-4482-8cee-62bf63790003", "Return the wand after discussing his offer."), "Return the wand", Complete),
            new("Lich", "Lost Chapel", "484953d7dfcc1244fadfdeab34a363ff",
                new("255464d7183e8b94ebe1e78334b67e48", "16bcef2b-d6a5-4715-859d-5b37248a0b65", "Attack Zacharius."), "Lose Lich", Failed),
            new("Lich", "Lost Chapel", "484953d7dfcc1244fadfdeab34a363ff",
                new("d5d78bed30394654dbef026d1d0efbd7", "a3f07aea-5898-4b6c-81e3-0a93b23e757e", "Attack Zacharius after questioning him."), "Lose Lich", Failed),
            new("Lich", "Lost Chapel", "484953d7dfcc1244fadfdeab34a363ff",
                new("68a28bf26164abb45b75b337d16ad650", "13fda9a5-eec0-4828-939f-7d0c226c1016", "Refuse to help Zacharius."), "Lose Lich", Failed),
        ];
    }
}
