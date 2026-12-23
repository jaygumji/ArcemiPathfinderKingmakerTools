namespace Arcemi.Models.Warhammer40KRogueTrader
{
    internal sealed partial class W40KRTStoryGuide
    {
        // Unit, quest, flag and etude IDs from cheatdata and the modding blueprints.
        // Choices include direct actions and replies leading to a cue. Chapter ranges group scenes, not availability checks.
        private sealed record Record(string Id, string Label, string Key);
        private sealed record Choice(string Id, string Summary, string Effect, string Scene, int From, int Through);
        private sealed record Romance(string ActiveId, Record[] Breakups, Record[] Endings);
        private sealed record Story(string Name, string UnitId, Record[] Quests, Record[] Counters,
            Record[] Milestones, Choice[] Choices, Romance Route = null);

        private static readonly Story[] Companions = [
            new("Abelard", "51604d37ac0e499da70e2c4a4f086066",
                Quests: [
                    new("a0241ab76757434d8d484e971ee0dd64", "Dark Echelons", "Seneschal_Q1_DarkEchelons_quest"),
                    new("b8d5549b7e734d5c9b25da4e9d782f0f", "Blood Ties", "Seneschal_Q2_BloodAffairs_quest")
                ],
                Counters: [],
                Milestones: [
                    new(OldWays, "Old Ways", "SeneschalOldWays"),
                    new(NewWays, "New Ways", "SeneschalNewWays"),
                    new("983ed4b821274d5db407dbb25653efe9", "Werserian innocence proved", "ProvedWerserianInnocent"),
                    new("5e0550ba229b4a1db324ce1826e56fa1", "Werserian execution", "WerserianExecuted"),
                    new("b5ab75c5b33b489bac95a26e44cb4683", "Werserian and Gaprak marriage", "WerserianGaprakMarriage"),
                    new("8eab1f987f2b42bcbee4844e4dca3ec4", "House Werserian lost", "AllWerserianDead"),
                    new("2d59b94df2814016bf5a4f5699124b5d", "House honoured at the ceremony", "Ceremony_HouseVerserian")
                ],
                Choices: [
                    new("6936de9bc9d643fda835fb5b5cb69ad8", "Tell Abelard that Theodora trusted in established procedures and died.", "New Ways", "Dark Echelons · Reprimand", 1, 1),
                    new("7180d6883bc34852af8f7cf97f8ab594", "Ask him to respect you as Lord Captain and make new decisions together.", "New Ways", "Dark Echelons · Reprimand", 1, 1),
                    new("b2cd69836dde469cad19c28930dbbe1c", "Agree to follow his recommendations in future.", "Old Ways", "Dark Echelons · Reprimand", 1, 1),
                    new("23df29fdb1e449c1ab861e9aac8c14b7", "Say you value what Theodora created and see no reason to change procedures.", "Old Ways", "Dark Echelons · Reprimand", 1, 1),
                    new("6cb88c193b1c47e1a8440663e1e52206", "Tell the governor of Dargonus that you will bestow the honour on the Werserians.", "House honoured", "Dargonus", 2, 2),
                    new("0c26886459a24f7b9403d3760104e89a", "With Old Ways active, ask if he wishes to return to his family.", "Opens follow-up", "Blood Ties · Family", 4, 4),
                    new("7def6a89894a4a9fa18f32f0678b0f62", "Grant him leave to return to Dargonus when things settle down.", "New Ways", "Blood Ties · Family", 4, 4)
                ]),
            new("Argenta", "ec7f34b2ef6d4624af3e5024f4fc8e6e",
                Quests: [
                    new("5eb70312d9ce419cb7598cf9ab945280", "Astray", "Astray_Sororitas_Q1_quest"),
                    new("ce2c178797a94a91806582a8e809a841", "Driven", "Aimed_Sororitas_Q2_quest")
                ],
                Counters: [
                    new("2e55e436b415488babaf019256e29691", "Fire", "Sororitas_Fire"),
                    new("003d8b5812144dbf9b54689549caa09b", "Fury", "Sororitas_Fury"),
                    new("4b3441e68bd04df2a3d735ecb11206d7", "Humility", "Sororitas_Humility")
                ],
                Milestones: [
                    new("002d5982afc745d2abd6c3d55b1a41ac", "Fire", "Argenta_FinalAlignment_Fire"),
                    new("703a596542fb46ad909d5e3493841043", "Fury", "Argenta_FinalAlignment_Fury"),
                    new("471724f1b8f747f5a2a5bd1e35bbfe19", "Humility", "Argenta_FinalAlignment_Humility")
                ],
                Choices: [
                    new("19f3f73d2d134816b6634a073df2b1b2", "Tell the orphans how you took command and fought back.", "Fire", "Orphans", 1, 2),
                    new("1fc1851170da46d595c8a31c2135e87e", "During her confession, ask if she regrets the innocent deaths.", "Humility", "Commorragh · Confession", 3, 3),
                    new("694df16da7db41a38e3b8c929728e6ea", "During her confession, say Theodora deserved to die.", "Fury", "Commorragh · Confession", 3, 3)
                ]),
            new("Cassia", "df918c2d635446e8ba6cba0123d2cb6e",
                Quests: [
                    new("9a429ba139d14ae8a3cac6c30d4e0370", "Duty of the Navis Nobilite", "NavigatorQ1_quest"),
                    new("dac47e7965e347ef97fe9953ad49643f", "The Price of Power", "NavigatorQ2_quest")
                ],
                Counters: [
                    new("4def167bbfdd4fec82250455fe7023c1", "Freedom", "Cassi_Freedom"),
                    new("567cfa9308e84ddb882c74c6ca335a98", "Hatred", "Cassi_Hatred"),
                    new("604cdd6937034eb2964bcf02c0ffba03", "Not me", "Cassi_NotMe")
                ],
                Milestones: [
                    new("94b3ee0ff7a14b0fb151ae43a50e5a7c", "Freedom", "CassiaFreedom"),
                    new("9d93172184c041bdbfeb79fe21784b9c", "Hatred", "CassiaHatred"),
                    new("ddf8ea10ca5d47868e41b92db26a56a7", "Not me", "Cassia_ImNotMe")
                ],
                Choices: [
                    new("d74b3ceb68284b52b57015899c42b3d4", "Offer to return Cassia to House Orsellio in exchange for her help.", "Freedom", "Navis Nobilite station", 1, 1),
                    new("65eedfc4f5674c3a945b39ce1ecb229a", "Challenge her right to give orders on your ship.", "Hatred", "Navigator preparations", 1, 1)
                ]),
            new("Heinrix", "70e4973d9cef400da93e0b5672dcd014",
                Quests: [
                    new("076456295fd24548a079b4e04fa22ab2", "Secrets of the Cult", "Interrogator_Q1_SecretsOfTheCult"),
                    new("ce9a766dc7e34e3093688dd6c8a00bdc", "Price of Humanity", "Interrogator_Q2_DeadMensLast")
                ],
                Counters: [
                    new("71d252c9bb4f472c9a01baf6dd96a004", "Doubt", "DoubtfulHeinrix"),
                    new("a01e27d424ad4257bdffd693e8a26236", "Stoicism", "StoicHeinrix"),
                    new("a6df9a4a738147bc85a217aff510b612", "Mercy", "InquisitirMercyCounter"),
                    new("74562b9918f94aa387da1dac398905a9", "Corruption", "CorruprionInterrogator")
                ],
                Milestones: [
                    new("bc9e5c5aba73418f82aacc12c531db8a", "Killed Achilleas", "HeinrixKilledAhilleas"),
                    new("2bbb9cc7974a4d64993832846c742f73", "Heinrix died", "HeinrixDead")
                ],
                Choices: [
                    new("5e209bf107d447309e2a80f5162a17fa", "Ask whether there is evidence of her guilt.", "Mercy −1", "Coronation · Inquisitor", 2, 2),
                    new("27f51293e3dc49c4a870d071df4b3935", "Tug on the strings holding Heinrix.", "Death", "Commorragh · The Pit", 3, 3)
                ]),
            new("Idira", "948abdeffc744794589d6b3f59a1cd0f",
                Quests: [
                    new("5677e41fdb62078469a4eae8bd022f94", "Echo of the Past", "Psyker_Q1_EchoOfThePast"),
                    new("c7bfa67bacc345cca53cd1c6b7d37e4f", "The Door", "Psyker_Q2_TheDoor_quest")
                ],
                Counters: [
                    new("6795bf670d664cad84870164c0135064", "Humanity", "IdiraHumanity"),
                    new("5f14fd8c090b4d408151f2262729d44f", "Effectiveness", "IdiraEffectiveness")
                ],
                Milestones: [
                    new("80834ae9fe3b408ca691d506bb373f23", "The Door", "IdiraTheDoor"),
                    new("3857a75a5b324a178c6285a4635b6f04", "Freed by the Haemonculus", "IdiraFreedByHem"),
                    new("03d0423abf7849008652841acd352bb8", "Handed to the Inquisition", "IdiraGiven2Inquisition")
                ],
                Choices: [
                    new("b814512131524b468c5efabe93334311", "When discussing the lens, defend Idira against accusations of heresy.", "Humanity", "Prison planetoid · The lens", 1, 1),
                    new("82f6d020ed1842d4a345d106eb4b1ac4", "During the same conversation, threaten to silence her with a bolter.", "Effectiveness", "Prison planetoid · The lens", 1, 1)
                ]),
            new("Jae", "768a816a8b734882af399f8258ffcada",
                Quests: [
                    new("3ab6616c6e074fc4a13bffe787f38f73", "Mercatum Tabula Officiale", "Jae_Q1_MercatumTabulaOfficiale"),
                    new("234073e451d34c48bba0590172abc6fd", "Rat Hunting", "JaeQ2_quest")
                ],
                Counters: [
                    new("60d1c5f5f66a4755be74aec395cf181f", "Independence", "Jae_Independent"),
                    new("f2dee7be533a4975af77812dff46b1ca", "Shadow", "Jae_Shadow"),
                    new("e2036f0fccab4233925c98b47e021809", "Approval", "Jae_Approval")
                ],
                Milestones: [
                    new("e27fd395cbc44764b6d6004919062797", "Independent", "Jae_Independent"),
                    new("2fd6708c037c453f8226d8cc513a7026", "Shadow Baron", "Jae_ShadowBaron")
                ],
                Choices: [
                    new("374dd78c54b14f5482df1312a3706673", "Tell Tocara’s people the cargo belongs to Jae and she has your protection.", "Independence", "Footfall · Cargo", 2, 2),
                    new("e8a789beecc446a39cb3e5c2fc4a77ef", "Claim her cargo for the von Valancius dynasty.", "Shadow", "Footfall · Cargo", 2, 2)
                ]),
            new("Kibellah", "88d4190122cd4b6c9c91d7fef4066651",
                Quests: [
                    new("4054ea924639471abc20af6ec1938b13", "A Card Inverted", "Kibellah_Q1_quest"),
                    new("329353a98b6d4815ae3097b3f462ace4", "Death Has Whispered Your Name", "Kibellah_Q2")
                ],
                Counters: [
                    new("e95bb6157851485aa290ca94c6a7019a", "Distortion", "Kibellah_Distortion"),
                    new("4079615ea407424988997a2a0ef7c6d0", "Humility", "Kibellah_Humility"),
                    new("c39c4b00e1a44d66a5ad668c657ecd01", "Fanaticism", "Kibellah_Fanatic")
                ],
                Milestones: [
                    new("0797c9939e394e9096940b0dd28e6673", "Chaos", "KibellahFinal_Chaos"),
                    new("b2a2d20176ce483aa47075643d19abd1", "Humility", "KibellahFinal_Humility"),
                    new("16d905800c714455abd536e28aa951fe", "Fanaticism", "KibellahFinal_Fanatic")
                ],
                Choices: [
                    new("767107d9d76a440d80773f93a960b065", "Offer condolences for the loss of her mentor.", "Humility", "Death Has Whispered Your Name", 4, 4),
                    new("8916b7b79de14b93bb3e30dedf9b472c", "Tell her she did her duty to the Emperor.", "Fanaticism", "Death Has Whispered Your Name", 4, 4),
                    new("b7fa43e5e63e4784a5c6de777335be7c", "Encourage her to abandon the Bloodspun Web to survive.", "Distortion", "Bloodspun Web", 1, 4)
                ]),
            new("Marazhai", "d2b74abcac1d497992e4cacd2fae1467",
                Quests: [
                    new("5e1e5d0b284b46a0b0d448a38aa2066d", "Soulless", "Marazhai_Q1_Hollow"),
                    new("fa46597d384e434faf775fb5d08e5e10", "Shards of the Tempest", "MarazhaiKindred_errand"),
                    new("12c3057dd81a410ab358ac27d25501d3", "Runaway", "Marazhai_Q2_Bloodright")
                ],
                Counters: [
                    new("0701d197974a45fc9972ba9483edec31", "Disagreements", "MarazhaiDisagree")
                ],
                Milestones: [
                    new("f754aa4a626b4937a67f1eb60285dbce", "Handed to the Inquisition", "MarazhaiGiven2Inquisition"),
                    new("034d76ac4ee847cf8ed30f6288fc6be4", "Killed in the arena", "MarazhaiKilledOnArena"),
                    new("b8f823d5bff64d8ebc68fddf06f6a1a3", "Banished", "MarazhaiBanished")
                ],
                Choices: [
                    new("03d138eac045460eaf467bcfcaa0afc8", "Ask Heinrix to take Marazhai, then confirm that you withdraw your protection.", "Inquisition", "Heinrix · Inquisition", 3, 5)
                ]),
            new("Pasqal", "e1cfcddc1dc447278762a0725753c394",
                Quests: [
                    new("72ff883651e54972bf4d61d199173e94", "Request and Response", "Q1_SaveAvel_quest"),
                    new("d32b62ba1dc742d48820bac48e56bb41", "Let the Cycle Be Discontinued", "DiscontinuedCycle_quest")
                ],
                Counters: [
                    new("a4d5eeced27e486b92b93d9dcaaded1f", "Amarnat", "PasqalAmarnathCounter"),
                    new("a73fd42a24fc4d0e9a38cd4442e63fba", "Ego", "PasqalEgoCounter"),
                    new("49db3978f4484bdc98afecf7cde3d685", "Loyalty", "PasqalLoyalCounter")
                ],
                Milestones: [
                    new("5349b820ca6d43bab37af680550f5615", "Amarnat", "Pasqal_Amarnath"),
                    new("c5de7950d5604c18a763987a15ce5c2b", "Ego", "Pasqal_Ego"),
                    new("0c6aefa8c3484c6097ec1dd2d3e30d06", "Loyalty", "Pasqal_Loyal")
                ],
                Choices: [
                    new("ec76127328194f2a8efa7b87b9e70189", "Ask Pasqal to study the living machine before it dies.", "Amarnat", "Commorragh · Living machine", 3, 3),
                    new("3552e9e7200c400383812ed460987b2f", "Let him decide whether to end its suffering.", "Ego", "Commorragh · Living machine", 3, 3),
                    new("5aebd3c82ffa464b9ff366bc30692dd6", "Order him to purge the corruption.", "Loyalty", "Commorragh · Living machine", 3, 3)
                ]),
            new("Solomorne", "a699795d21f74159abb00f9a217fa97d",
                Quests: [
                    new("53bf24bf5e7d40769f4c5f5008bcef44", "Glaito's Prize", "ArbitesNotebook_quest"),
                    new("683b38b4f706464299cb67359e797a27", "Condemned", "ReturnSolomorne_Errand")
                ],
                Counters: [
                    new("c04377c8e5604d1f9c29f49b6000f462", "Respect", "SolomorneRespectsYou"),
                    new("297827eef2804c1bb55d59cd9bf43a5b", "Hatred", "SolomorneHatesYou"),
                    new("32cb24f6263a4bf3abd1f9c6b0869f0a", "Impressed", "SolomonrneImpressed")
                ],
                Milestones: [
                    new("f419d0d081114c6689a4a79abcacccbe", "Glaito found", "SolomornePetFound"),
                    new("25d803b3d1ee4ffe912e0caec802800e", "Away on assignment", "Solomorne_AwayOnMission"),
                    new("4556ab7ab97347578eff2d8d4ae79ff2", "Abandoned on the penal world", "Solomorne_Abandon_PenalWorld"),
                    new("28b8af8eef4442679e6b5eb9e286d74f", "Killed on the penal world", "Solomorne_Killed_PenalWorld"),
                    new("9319e2f46a7f40fc8e58992663950800", "Banished", "SolomorneBanished")
                ],
                Choices: [
                    new("fbb077d55a3b4bfab485752dc059514d", "Offer to set aside a training ground for Solomorne and Glaito.", "Respect", "Glaito", 2, 4),
                    new("8b2eb803601649ba9e5cb47d47f3ddab", "Smile through the pain and praise Glaito.", "Respect", "Glaito", 2, 4),
                    new("300a83af0c984edd98e4bfa075d9411d", "Reach for your weapon and threaten Glaito.", "Hatred", "Glaito", 2, 4)
                ]),
            new("Ulfar", "daaf3d6bae644af8a9128ea09044bb99",
                Quests: [
                    new("e3a842127ebc4531b08eb518267f8008", "Fury in Chains", "RecruitUlfar_errand"),
                    new("3a5cf269bca643c088b6822a9083c801", "The Baleful Howl", "AngerAndValor_quest"),
                    new("54540e804c4a4d21816c31a0632253e5", "Fenrys Hjolda", "Ulfar_Q2_LonelyWolf_quest")
                ],
                Counters: [
                    new("c2c90a5ba89f486d8cdce2875f37f47c", "Chapter", "Ulfar_Chapter"),
                    new("e53b509e3b4b46d4ae22a079a0d59d9f", "Loner", "Ulfar_Loner"),
                    new("5c793fd8408e47bfb66cc4b0f7ae3695", "Wulfen", "Ulfar_Wulfen")
                ],
                Milestones: [
                    new("0dd8494b1fde48f59a0cb6df80daed37", "Chapter Wolf", "UlfarBecomeChapterWolf"),
                    new("b59b2960650e40aa859b0564d73c9a89", "Lone Wolf", "UlfarBecomeLoneWolf"),
                    new("e991d3853be0494cb01595c5e4d01d2e", "Wulfen", "UlfarBecomeWulfen"),
                    new("a0e07733c4a243bb8e8890df16dcb7aa", "Promised to fight together", "UlfarHasPromise")
                ],
                Choices: [
                    new("41badcd9051a4edab69adc284fd7adc2", "During Torbald’s visit, promise Ulfar you will go into battle together.", "Promise", "Torbald’s visit", 4, 4)
                ]),
            new("Yrliet", "20c5ce9f1e2bcf9448a7a0fd0850f5d2",
                Quests: [
                    new("14ea9c864afe499fa2f3839eefd80598", "Aeldari in Distress", "AeldariInTrouble_Yrliet_quest"),
                    new("7a5254d1026449c8932eedc4a7098adb", "The Path We Lost", "Yrliet_Q1_ThePathWeLost_quest"),
                    new("14126a8805a047be9071911482159e27", "Outcast's Duty", "Yrliet_Q2_quest")
                ],
                Counters: [
                    new("0b3264fa42134ce4aca48891bcb6a7af", "Patience", "YrlietPatienceCounter")
                ],
                Milestones: [
                    new("09ea0fb80a9c4c4b9f6f621501661864", "Spirit stone broken", "YrlietStoneIsBroken"),
                    new("242853d396534c78b84e3bef4f5eac60", "Spirit stone corrupted", "YrlietSoulStone_Corrupted"),
                    new("7605fa1086a648cab445929e7fa96706", "Handed to the Inquisition", "YrlietGiven2Inquisition"),
                    new("12abc6230326486e8907320a88307e01", "Banished", "YrlietBanished")
                ],
                Choices: [
                    new("624babca0d7e48999da4d90c86069f2e", "On Janus, ask about mutations found on the rebels’ bodies.", "Patience", "Janus · Rebel evidence", 2, 2),
                    new("4f71f7c8cd99412da6dd182b61b44436", "Ask about the experiments described by the surviving rebel.", "Patience", "Janus · Rebel evidence", 2, 2)
                ]),
            new("Eogunn", "2e5e746cc6d043ab8d395c67d07ac56b",
                Quests: [
                    new("ba6b1d7a0ba34fffac5c7d456dad6555", "The Price of Righteousness", "PriceOfLife_quest"),
                    new("c97d65e69dee458cae3b765b85d92f35", "Nuncius's Faults", "BrokenNuncius_errand"),
                    new("ee83de0859be4f21b8077214e0ee950d", "The Nuncius Question", "TalkToEogan_errand"),
                    new("484dd7f5a98d4d83aad809c7b6ef989d", "Self-Knowledge", "ManipulusSelfsurgery_errand"),
                    new("943d66809452400f92095de3fd3a87bb", "Those We Left Behind", "ThoseWhoLeft_quest")
                ],
                Counters: [],
                Milestones: [
                    new("3685007b5940443a9cc7f442d12efdbb", "Self-surgery", "MB_EogannSelfSurgery"),
                    new("63864b94da864a2abc7e8b6d2467bcc9", "Nuncius repair", "Q2_NunciusRepair"),
                    new("cabe2e2585454d04a8da98d48a68848a", "Nuncius at rest", "ML_NunciusRestInPeace"),
                    new("445565dc953c4ddc8b6659a4e82ac9f9", "Nuncius and the Triosomata", "ML_NunciusTriosomata"),
                    new("f665d6f36f30450595a69eaedea7f0f2", "Left the retinue", "EogannLeft"),
                    new("4a81038b4912443baae01d0fe7bc2be4", "Left behind", "EoganLeftBehind")
                ],
                Choices: [
                    new("a1156bdf3d864d3ab80eeba0b3e6c911", "Say nothing as Eogunn takes Nuncius’s hand.", "At rest", "Those We Left Behind · Nuncius", 4, 4),
                    new("e82f33b8ef6246f28ac5b51e6341dfd8", "Draw your weapon and offer to end his suffering.", "Triosomata", "Those We Left Behind · Nuncius", 4, 4)
                ]),
            new("Stella", "749a845097f94b0186c2a30db8ce620f",
                Quests: [],
                Counters: [
                    new("032db1a571f9409eba3423d214e36254", "Dogmatic", "StellaDogmatic_counter"),
                    new("aa929537a1cd4311829bf3e642e8c710", "Heretical", "StellaHeretical_counter"),
                    new("dbb81a31dcbd4641bf109fb9de181b52", "Iconoclast", "StellaIconoclast_counter")
                ],
                Milestones: [
                    new("666eb40c298b47ec9cc99a71493c0af2", "Recruited", "StellaRecruited"),
                    new("2dae7ef1ccc24d48a0a8f764ebee92bb", "Banished", "StellaBanished")
                ],
                Choices: [
                    new("4957a0f082844f28aedd3b9b4be7cce0", "In the bathchamber, praise her righteousness.", "Dogmatic", "Bathchamber", 1, 4),
                    new("c1811788c5b846bf9ccfb8206230e45a", "Tell Stella only she can judge her desires.", "Iconoclast", "Bathchamber", 1, 4),
                    new("edde26883af9479d8e265e8a9a80d319", "Suggest penitential prayers for her thoughts.", "Heretical", "Bathchamber", 1, 4)
                ])
        ];

        private static readonly Story[] Romances = [
            new("Cassia", "df918c2d635446e8ba6cba0123d2cb6e",
                Quests: [],
                Counters: [
                    new("2c1b64135ed645ec84d3b50d0f9ac30c", "Melting", "CassiaMelting"),
                    new("ed3ce3c579e4402cbbacc0f13dd3aa72", "Defences", "CassiaDefenses"),
                    new("07da316ec3b14bdebde2b608fb49ef48", "Courtly love", "AmourCourtois")
                ],
                Milestones: [
                    new("1a611cb32c334138a8d8cd5ca33732ca", "Cassia saved", "CassiaRomanceCassiaSaved"),
                    new("7d96d4592a384bca90e4425d243693c5", "Dynasty", "CassRomanceDinasty")
                ],
                Choices: [
                    new("df8e6ae5096a42d3b37b04b8550d5b96", "Tell Cassia she captivated you from the moment you saw her.", "Start", "Personal conversation", 1, 2),
                    new("e783004141654605ad3f627d8ab378d5", "Tell Cassia the sight of her gives you improper thoughts.", "Start · Insult", "Personal conversation", 1, 2),
                    new("dfc0681f9cba45bf99ad2c92d6f754ba", "Reject her immortalium.", "Failure", "Immortalium", 1, 4),
                    new("15e851aa7aac46ee89c425882ca41df4", "Formally accept her friendship.", "Failure", "Immortalium", 1, 4),
                    new("30838cd3f0844301966d1f80c085401c", "Ask the High Factotum to give the Sanctum Navis a superior library.", "Courtly love +1", "High Factotum", 1, 4),
                    new("f3b91e9c75d44ad3ba28f1dc5624bbb0", "Kiss the handkerchief before returning it.", "Courtly love +1", "Handkerchief", 1, 4),
                    new("418df4e606b94e3d84cb3d7d668e2809", "Say that holding her feels like home.", "Melting +1", "Love until death", 4, 4),
                    new("e471823ef5734d4395f4ddaa6f3352c8", "Praise her raised chin and refined manners.", "Melting +1", "Love until death", 4, 4),
                    new("04da397b964c4ba7bcc025695709b3fc", "Praise her eagerness to learn.", "Melting +1", "Love until death", 4, 4),
                    new("27e41cbc5a6e411e92ba5bae61538265", "Tell her how her voice and touch affect you.", "Melting +1", "Love until death", 4, 4),
                    new("9472f6c1985341c0b0bc74e7dd122aac", "Compare her eyes to rubies at sunset.", "Melting +1", "Love until death", 4, 4)
                ],
                Route: new("471142502edc45b5b5b7855f5b85cf5b", [
                    new("ec6246e8242e4bcf80ca012700e05fcb", "Romance failed", "CassiaRomanceFailed"),
                    new("3b41d6a3cedf491ebff054d53790abb4", "Jealousy breakup", "JealousyBrokenCassia")
                ], [
                    new("6b5e84d0215a4adc8749c4168d98702a", "Special route", "CassRomanceSpecial"),
                    new("546123741d2d493692d9c4ded5907ba6", "True romance", "CassRomanceTrue"),
                    new("a9639cda426e498a977ad4015057b2a6", "Finale recorded", "CassiaRomance_Completed")
                ])),
            new("Heinrix", "70e4973d9cef400da93e0b5672dcd014",
                Quests: [],
                Counters: [
                    new("cddeda67d4b140e29c6da7267319553c", "Closeness", "Heinrix_Romance_Closeness"),
                    new("38a2fa5fb6b04065ac015f0c3c592c57", "Devil", "Heinrix_Romance_Devil")
                ],
                Milestones: [
                    new("8f57608ccfb74c67840498b98ce0c951", "Opening encounter", "StartingEventHeinrix"),
                    new("eb8634300c844b77b78757409e8ef3fa", "Regicide", "PlayingRegicide"),
                    new("b566ccdcbe804c59ae9ed4b5f9b9051d", "Quiet evening", "QuietEvening"),
                    new("5cd38f4caf3840a0b2072efe155bab9d", "After Commorragh", "AfterCommorraghHeinrix"),
                    new("e63105165cef48c092fdf572737b0fc0", "Icy abyss", "IcyAbyss")
                ],
                Choices: [
                    new("936014a97844461988662601d9d342b4", "Offer to keep Heinrix company if he wants someone to talk to.", "Start", "Personal conversation", 1, 2),
                    new("b3c1fad367e64200bca14510253e057a", "Ask Heinrix to tell you a secret.", "Closeness check", "Private conversation", 2, 2),
                    new("a2bd4faefc66472b91d64aadaebf9cb7", "Point out that his life also changed beyond recognition.", "Closeness check", "Private conversation", 2, 2),
                    new("40b0e4c0ffd94d249b0c2dc962072cac", "Step closer and quietly welcome him back.", "Closeness", "Footfall · Docks", 2, 2),
                    new("9ebd4cc92b9043319c482fec221c1aed", "After the truth comes out, condemn his duplicity and keep him at a distance.", "End", "Coronation · Inquisitor", 2, 2)
                ],
                Route: new("8e60d129e70e40fa9ea4f61c3caeb37a", [
                    new("ce23f426a42344bd8c867f388283f42c", "Jealousy breakup", "JealousyBrokenHeinrix")
                ], [])),
            new("Jae", "768a816a8b734882af399f8258ffcada",
                Quests: [
                    new("5331fe31193a46acbd7780488136023f", "A Gift for Jae Heydari", "JaeGift_errand"),
                    new("d9a6a98018074331880d70e05f119b97", "Jae Heydari's Celebration", "JaeParty_errand")
                ],
                Counters: [
                    new("a81bab7f4cb047a6a289ace6a4b4ca6d", "Sincerity", "SincerityCounter")
                ],
                Milestones: [
                    new("2a395d0467b64943b81a2b6abd13abae", "Private visit", "JaeRomance_JaeVisits"),
                    new("b42dee26a1ef44c6af46663dd1db712e", "Tiger", "JaeRomance_Tiger"),
                    new("31a282e3008e4e52a467a5d428db1c55", "Attended the party", "VisitedJaeParty")
                ],
                Choices: [
                    new("6f9f593b4b184d23bc3d60af04be990f", "Compliment Jae’s beauty during the Ammaricar conversation.", "Start", "Ammaricar", 2, 2),
                    new("3abc6fa019ba4296b93939631ea8abe1", "Ask for a kiss when the opportunity arises.", "Start", "Ammaricar", 2, 2),
                    new("9979b593297e4503b696e2d7ffd6bff5", "Tell Jae she went too far after the broadcast.", "End", "Vox broadcast", 2, 4),
                    new("40b4fb80ec48499cb2c7706af9a6f7e4", "Tell Jae that you both grew into your roles and suggest pretending together.", "Sincerity +1", "Returned gifts", 4, 4),
                    new("c5d6a282ee8148e9b3957638af7eb3d5", "Explain that Jae has changed since she needed protection.", "Sincerity +2", "Footfall · Whiteness", 4, 4)
                ],
                Route: new("112436eb0cce413dba57462aa2c2ad22", [
                    new("0fac7a1ae8824bdb8a164d3a79c45397", "Breakup over graffiti", "RomanceBrokenHideGraffiti"),
                    new("3b4592871ab54753bc7a2558ab406ecf", "Jealousy breakup", "JealousyBrokenJae")
                ], [
                    new("f5ef8f897a844ccc943e108dceecb1d1", "True love", "JaeRomance_TrueLove"),
                    new("cd99adb2737e4a67b5a86ac885a86e04", "Standard ending", "JaeRomance_NoramlLoveEnd")
                ])),
            new("Kibellah", "88d4190122cd4b6c9c91d7fef4066651",
                Quests: [
                    new("ac273aa932074267b2b3bb95cd95b0ae", "Rituals of the Upper Decks", "RendezvousKibellah_errand"),
                    new("8c8d4a3f8f94407aba1509075ab87606", "A New Event for Kibellah", "Rendezvous2_Kibellah_errand"),
                    new("67c5b46f93894533b0296e30d7672b54", "Survivor's Confession", "CommorraghKibellah_errand"),
                    new("b5e1051ba55443f7af891a3f6528f740", "Ritual of Binding", "RitualEvent_errand")
                ],
                Counters: [
                    new("224c54e50e3b461aabc6ac4067caa90a", "Synchronicity", "Synchronicity"),
                    new("b5e1ce64fc3e46d7b5edb054f13a74e5", "Taint", "KibellahTaint")
                ],
                Milestones: [
                    new("bf4eccafc699458c8f3978aedc631261", "Invitation accepted", "KibellahAcceptInvitation"),
                    new("7f70cf08b798404e8e43f5982e3d8139", "Labyrinth dance", "LabyrinthDance"),
                    new("545617732c294c31b9d5b4750b3b6c59", "After Commorragh", "KibellahAfterCommorragh"),
                    new("8929cde3e57f4993af7d310759766c5d", "Final labyrinth", "FinalLabyrinth"),
                    new("408b45f398144640a2f2f383c6d8dd39", "Distance", "KibellahRomance_Final_Distance"),
                    new("2639ac385bc54dbc8bb1b6818390628b", "Further distance", "KibellahRomance_Final_Distance2")
                ],
                Choices: [
                    new("92153166669a43419fafe2360c03b5c8", "At the party, thank her and say you hope to spend another evening together.", "Start", "Upper decks · Party", 1, 2),
                    new("fb2a9ea93fa44dd38e1eedd28ad4e398", "At the party, ask for time alone together.", "Start", "Upper decks · Party", 1, 2),
                    new("fe842b892cbd4ed29faa3bd53d94183b", "Reassure her that Commorragh has not changed your feelings.", "Synchronicity", "After Commorragh", 4, 4)
                ],
                Route: new("9646b257597a418fa9baf37637db0278", [
                    new("9d45c2678add454f8bb2ca6ec1a45a2c", "Jealousy breakup", "JealousyBrokenKibellah")
                ], [])),
            new("Marazhai", "d2b74abcac1d497992e4cacd2fae1467",
                Quests: [],
                Counters: [
                    new("f63563bd234c4cc8b90cf1e12ef92149", "Domination", "Domination"),
                    new("f04920e6a2504678bf6fe18d4f0a9567", "Submission", "Submission")
                ],
                Milestones: [
                    new("869e0e40b25742508b7997e49287281f", "Attempted kiss", "KissAttempt"),
                    new("3b475d86ff4840ddae72c93fb9ccd647", "Mark on Marazhai", "MarkOnMarazhai"),
                    new("5f17fcedd3e548e192668d05316af112", "Mark on the Rogue Trader", "MarkOnRT"),
                    new("a60287273e7c4210a2ccc68d19758100", "Ascension gift", "AscentionGift")
                ],
                Choices: [
                    new("1b6a56a8f3154b749366af80ec1b4fbe", "Stay close and say you want to understand him better.", "Start · Submission", "Personal conversation", 3, 4),
                    new("59507e637b4f46b19a6c58273707401b", "Squeeze his wrist and insist he satisfy your curiosity.", "Start · Domination", "Personal conversation", 3, 4),
                    new("f6c6efc6a7d44722bcca6bc3ae631e70", "In the woods, demand he remember his place.", "Domination", "Quetza Temer · Woods", 4, 4),
                    new("44a04129e86c4b04a81bd7167c31baa3", "In the woods, ask him to stay and give you another chance.", "Submission", "Quetza Temer · Woods", 4, 4)
                ],
                Route: new("8d2ea9b3291a4275b130885f52aafa2a", [
                    new("c44144e9ea5d4d8bb93bc5b8f5bd7b62", "Killed by the Rogue Trader", "MarazhaiKilledByRT"),
                    new("700083e817f341d39501659c488d1c16", "Jealousy breakup", "JealousyBrokenMarazhai")
                ], [
                    new("d4b7854ba18b4171b51caa574fa63036", "Ascension", "Ascension")
                ])),
            new("Solomorne", "a699795d21f74159abb00f9a217fa97d",
                Quests: [
                    new("be977c2ada644fc596b85a5b49893a72", "Solomorne's Report", "TalkToSolomorneReport_errand")
                ],
                Counters: [
                    new("32cb24f6263a4bf3abd1f9c6b0869f0a", "Impressed", "SolomonrneImpressed")
                ],
                Milestones: [
                    new("059a3865d09f4fcc980d8327b86607b6", "Boarding flirtation", "BoardingFlirt"),
                    new("f82d2d97d0c24cb98fa72d9e8717bbdf", "Dance", "ArbitesRomance_DanceHappened"),
                    new("72c003bc6f4c4014bbd6f855354972b8", "Data-slate", "ArbitesRomance_Dataslate"),
                    new("d9161b13714440b799c17e5a479facf0", "Glaito wounded", "ArbitesRomance_DogWounded")
                ],
                Choices: [
                    new("a463acdf1aba4c72bea04cfc65ffca21", "Smile and thank Solomorne for drawing enemy fire.", "Flirt", "Boarding", 2, 4),
                    new("b76bbd78fafb43319b75c8553ed4a6a6", "Take his hand and ask if he wants to find out. Another romance may change his response.", "Possible start", "Personal conversation", 2, 4),
                    new("f313929abe68479a83ebe359e5eba1a2", "During his report, end the relationship while insisting he perform his duties.", "End", "Report", 2, 4),
                    new("f1db1801167048bcac2d40a521c45956", "At the finale, kiss him and offer forgiveness.", "Success", "Final conversation", 4, 4),
                    new("b848894fa6524c218c693258aa1da109", "Ask Solomorne to be your consort.", "True ending", "Final conversation", 4, 4)
                ],
                Route: new("eccdb3f0d3ae400e97712235c695b76d", [
                    new("b53d5aaa13674d998b7b9a52209b0a7c", "Breakup", "ArbitesRomance_Break"),
                    new("d5497f03191c4c7ca5faaceae04db6da", "Jealousy breakup", "JealousyBrokenSolomorne")
                ], [
                    new("4a1475089ea549b087bc0597e5db2aa3", "True ending", "ArbitesRomance_TrueEnding"),
                    new("37800bced60b456caccac73c7c0a4c83", "Success", "ArbitesRomance_Success")
                ])),
            new("Stella", "749a845097f94b0186c2a30db8ce620f",
                Quests: [],
                Counters: [
                    new("30c83d2f9fd24f90ab092b5ca7819527", "Attention", "AttentionToStella_counter"),
                    new("981aa3e404c343c991d63e3ba071b46d", "Romance difficulty", "StellaRomanceDiff_counter")
                ],
                Milestones: [
                    new("c83b78fe46e14f238e59a85c0d835a57", "Kiss", "BA_StellaKisses"),
                    new("13b04c8a0577444c97377fa0264a90e4", "True romance blocked", "StellaTrueRomanceBlocked")
                ],
                Choices: [
                    new("557fe902114a4308bb7bcaa971fa720e", "Draw back gently and promise a real kiss outside the illusion.", "Start", "Anomaly · Aegis", 1, 4),
                    new("a4a4149ee494407a932ce627594ac224", "Pull away and insist that what happened in the illusion must stay there.", "Failure", "Illusion", 1, 4),
                    new("b1b9b9f0f46d45129bf6c3bf7ecc28cb", "Agree to finish praying and never discuss the confession again.", "Failure", "Warrant chamber", 1, 4),
                    new("87a03b487a6344d2a45fcd10df80af60", "Apologise and promise an excess of attention.", "Blocks true ending", "Stella and Aegis", 1, 4),
                    new("56da362a74bb4ee1908acea7e698cbe9", "Send Stella back to sleep in her own quarters.", "Blocks true ending", "Night visit", 1, 4)
                ],
                Route: new("6090fac2812a422b9e6bfbac48f6baa2", [
                    new("114ba62000bd456aa0d2ac7111ff50fc", "Romance failed", "StellaRomanceFailed")
                ], [
                    new("935ecc6a6cad432db2ac7a8d46eafe47", "True ending", "StellaRomanceTrueEnding"),
                    new("678c4a7c4e9a43d28dfb8c54475dd516", "Finale recorded", "StellaRomanceCompleted")
                ])),
            new("Yrliet", "20c5ce9f1e2bcf9448a7a0fd0850f5d2",
                Quests: [],
                Counters: [
                    new("eef0d775a21d4b639c0208f546a9d52f", "Accordance", "Accordance"),
                    new("0bb31941611a40fe834515f6b7a7f6a2", "Too mon-keigh", "TooMonKeigh")
                ],
                Milestones: [
                    new("a973de2481994d4f8356da520ed5eab5", "Opening encounter", "Romance_StartingEvent"),
                    new("bca18b9432f848da87f31893c4538e80", "First encounter", "Romance_FirstEvent"),
                    new("39bdbb88a26c4770846741679c50b9d5", "Second encounter", "Romance_SecondEvent"),
                    new("b856e3a52803431581cbc802048e334f", "Shard of Me", "Romance_ShardOfMe"),
                    new("c10965b66c5c470d98b6a0caae7632ce", "Fourth encounter", "Romance_FourthEvent")
                ],
                Choices: [
                    new("8fa0a37925ef45b7a94cffcfbdb44b53", "Revisit your earlier conversation and acknowledge why she dislikes humans.", "Start", "After the first encounter", 2, 2),
                    new("2e92a912c82d44c691c177afdfb49bec", "In the dream, resist temptation.", "Accordance", "Dream", 2, 4),
                    new("2231a0523fe0431694ee49b95db29578", "In the Pit, kill the Drukhari while claiming Yrliet as yours.", "Failure", "Commorragh · The Pit", 3, 3),
                    new("1e1af69ba06a4318b4569b52634d00ae", "Demand an immediate answer and accuse her of disrespect.", "Failure", "Personal conversation", 2, 4),
                    new("ec5dff89de954c4aac4e4f556af6bad2", "Tell Yrliet you will be happy to see her even on your deathbed.", "True ending", "One path for both", 4, 4),
                    new("f0603c7d96b649b88db7e9ccba57210f", "Say that you will live longer than she expects.", "True ending", "One path for both", 4, 4)
                ],
                Route: new("2b870ce787b44c34a690546c8a4da1ba", [
                    new("7b14b0ac11164658b8b0ef3fcfc91c29", "Romance failed", "YrlietRomanceFailed"),
                    new("197f9433d3c44f62aea8d91b36946ad9", "Jealousy breakup", "JealousyBrokenYrliet")
                ], [
                    new("1f06d7a99f3b40dc8fed0477e7e6487c", "True ending", "YrlietRomance_TrueEnding"),
                    new("b417802f583a4d55ba94e2cf6f8f67ab", "True ending (alternate record)", "YrlietRomance_TrueEnding_LD"),
                    new("622e62f8f9b243b09fb3a09d0f8e2eca", "Finale recorded", "YrlietRomance_Completed"),
                    new("17db77065f8e4649a4e3fdc72cbf9f6a", "Finale recorded (alternate record)", "YrlietRomance_Completed_LD")
                ]))
        ];

    }
}
