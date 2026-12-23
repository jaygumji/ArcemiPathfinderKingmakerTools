using System;
using System.Collections.Generic;
using System.Linq;

namespace Arcemi.Models.Warhammer40KRogueTrader
{
    public class W40KRTGameUnitPortraitModel : IGameUnitPortraitModel
    {
        private readonly IGameResourcesProvider Res = GameDefinition.Warhammer40K_RogueTrader.Resources;

        public W40KRTGameUnitPortraitModel(IGameUnitModel owner, UnitUISettingsPartItemModel uiSettings)
        {
            Owner = owner;
            UiSettings = uiSettings;
        }

        public IGameUnitModel Owner { get; }
        public UnitUISettingsPartItemModel UiSettings { get; }

        public string Blueprint => UiSettings?.m_Portrait;

        // BlueprintUnit.m_Portrait defaults for units without a character mapping.
        private static readonly IReadOnlyDictionary<string, string> Reroutes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            {"fffed8b281aa45fc9926d62d7aaf94c9", "64c01932603e419585d9bfa92b8ba367" }, // Master_ArbitesCyberMastiff_PetUnit
            {"dbdd1762ef204564b5255af113609602", "9170af4bd2a7480bba619b444d1fb12c" }, // Master_ServoskullSwarm_PetUnit
            {"65636e47aafd47399c479ebf49153985", "28676476a9e14601b2e17de5fa65f65f" }, // Master_PsykerPsyberRaven_PetUnit
            {"7a9448a35ad449bcbcb9af8bed810134", "5164ccb798dd434a81ad05cabba43263" }, // Master_CyberEagle_PetUnit
            {"df761ea549574f888876390dfd2292aa", "" }, // Master_ExperimentalServitor_PetUnit
            {"c3128c02ae674a8cabe2dfff081449ad", "64c01932603e419585d9bfa92b8ba367" }, // Glaito_Cybermastiff_PetUnit
            {"a699795d21f74159abb00f9a217fa97d", "d78de329292a47e4a439ef463b826a52" }, // Unit = SolomorneCompanion, Portrait = SolomorneAnthar
            {W40KRTCharacterSelection.StellaBlueprint, "dcfd522352de4c7892ff4d6882c232ab" }, // StellaHood
            {"51604d37ac0e499da70e2c4a4f086066", "295917ceecac418bbac0a508b12d8d2d" }, // Unit = AbelardCompanion, Portrait = Abeliard_Portrait
            {"ec7f34b2ef6d4624af3e5024f4fc8e6e", "35f87f6946654d15a6d5a0f4f86a304a" }, // ArgentaCompanion
            {"91cfd33f7d6144028d7211ef746f54cd", "a23953738df04e5b9f1d04a52aab3582" }, // BoardedShip_Arbites_Bryce_Pregen
            {"8f7692f2e46d4959b8501115905c2a34", "1704807cd8944603b71331183ff36a1f" }, // BoardedShip_Arbites_Clayton_Pregen
            {"9f1b785d6baa4189a54f3596024a91f2", "942c9ad5ac1146dea04f03d2d35c6bdf" }, // BoardedShip_Arbites_Stein_Pregen
            {"df918c2d635446e8ba6cba0123d2cb6e", "4b62300c7ed24d5aa2d5cdb0d8fad056" }, // CassiaCompanion
            {"884b70bd817640dda143966166587b98", "64cfcee7dd1340929f9dab5724b42147" }, // Chorda_Companion
            {"17134d4540dd445c95b995a00fef52e3", "b92f276612a14fc0901059bc04297ed2" }, // FW_Lizzy_Companion
            {"ea3a40dbd7d14de7a50c4466195daeff", "161e1dbda0854ee2b5b28bf2764be969" }, // HarlequinZanni_Companion
            {"70e4973d9cef400da93e0b5672dcd014", "8d986ebe39094b6f88bd448df504bc11" }, // HeinrixCompanion
            {"cabf247f1fb3494289f48a48512132f3", "64cfcee7dd1340929f9dab5724b42147" }, // Hope_Chorda_Companion
            {"948abdeffc744794589d6b3f59a1cd0f", "4c5f2c757f4042de94440725801c1f9c" }, // IdiraCompanion
            {"768a816a8b734882af399f8258ffcada", "a0c6745df40a492391e848d090f4a861" }, // JaeCompanion
            {"88d4190122cd4b6c9c91d7fef4066651", "5ad8c1fce02e49c59ba05510f4e13246" }, // KibellahCompanion
            {"d2b74abcac1d497992e4cacd2fae1467", "8a8849a784fc48168962c065e88552e8" }, // MarazhaiCompanion
            {"c08544dae8f040298b1044140d855cf9", "64c01932603e419585d9bfa92b8ba367" }, // MasterStarport_ArbitesCyberMastiff_PetUnit
            {"e1cfcddc1dc447278762a0725753c394", "504e94a92d2440fa9a0f2b5c9bcdd1b7" }, // PascalCompanion
            {"daaf3d6bae644af8a9128ea09044bb99", "b6775cf716d3403bac262be5e09c6ffd" }, // UlfarCompanion
            {"6bdc6fa256934a5d90118ca5e150b388", "b6775cf716d3403bac262be5e09c6ffd" }, // Ulfar_Ch03End_Companion
            {"c222cb0668ea49f4a9ac04de2a3e25ba", "bc7bbeac07a34e82b9d9a6a48f129448" }, // Uralon_Companion
            {"73c59c9ec5bd4c929be80e15d7f88c73", "5994f323e0c840bd8283ca9ae290b2c2" }, // Winterscale_Companion
            {"20c5ce9f1e2bcf9448a7a0fd0850f5d2", "b57e63a38dd04b59ba3e9356d6b2448b" }, // YrlietCompanion
        };

        public string Path
        {
            get {
                if (UiSettings is object) {
                    if (!string.IsNullOrEmpty(UiSettings.m_CustomPortrait?.CustomPortraitId)) {
                        return Res.GetPortraitsUri(UiSettings.m_CustomPortrait.CustomPortraitId);
                    }
                    if (!string.IsNullOrEmpty(Blueprint)) {
                        return Res.GetPortraitsUri(Blueprint);
                    }
                }

                var unitBlueprint = Owner.Blueprint;
                if (string.IsNullOrEmpty(unitBlueprint)) {
                    return Res.AppData.Portraits.GetUnknownUri();
                }
                if (Res.TryGetPortraitsUri(unitBlueprint, out var uri)) {
                    return uri;
                }
                return Res.GetPortraitsUri(DefaultPortraitId(Res, unitBlueprint));
            }
        }

        // Localized character names can differ from the internal portrait names.
        internal static string DefaultPortraitId(IGameResourcesProvider resources, string unitBlueprint)
        {
            if (Reroutes.TryGetValue(unitBlueprint, out var portraitId)) {
                return portraitId;
            }
            portraitId = resources.GetCharacterPotraitIdentifier(unitBlueprint);
            if (portraitId != unitBlueprint) {
                return portraitId;
            }

            var name = resources.GetCharacterName(unitBlueprint);
            if (name.HasValue()) {
                string key = name + "_Portrait";
                var entry = resources.Blueprints.GetEntries(BlueprintTypeId.Portrait).FirstOrDefault(e => e.Name.Original.Eq(key));
                if (entry != null) {
                    return entry.Id;
                }
            }
            if (resources.Blueprints.TryGet(unitBlueprint, out var unit) && unit.Type == W40KRTBlueprintProvider.Starship) {
                return "ebadc55b015a41c689a60b60b1c4d5c7"; // Imperial Frigate Sword
            }
            return unitBlueprint;
        }

        public bool IsSupported => UiSettings is object;

        public void Set(Portrait portrait)
        {
            var accessor = UiSettings.GetAccessor();
            if (portrait.IsCompanion) {
                accessor.Value(null, "m_Portrait");
                accessor.SetObjectToNull("m_CustomPortrait");
            }
            else if (portrait.IsCustom) {
                accessor.Value(null, "m_Portrait");
                var c = accessor.Object("m_CustomPortrait", a => new CustomPortraitModel(a), createIfNull: true);
                c.CustomPortraitId = portrait.Key;
            }
            else {
                accessor.Value(portrait.Key, "m_Portrait");
                accessor.SetObjectToNull("m_CustomPortrait");
            }
        }
    }
}