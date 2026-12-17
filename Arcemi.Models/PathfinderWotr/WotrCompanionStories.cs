using System.Collections.Generic;
using System.Linq;

namespace Arcemi.Models.PathfinderWotr
{
    public sealed partial class WotrStoryGuide
    {
        private sealed record StoryQuest(string Id, string TitleKey, string Title);
        private sealed record Outcome(string Etude, string Title);
        private sealed record Story(string Name, StoryQuest[] Quests, Outcome[] Outcomes);
        private static readonly Story[] Stories = [
            new("Lann", [
                new("4111a326336677041acaa26d28f00608", "dc1adab1-0a84-4439-9897-342501d330ee", "Back to the Roots"),
                new("2420162aa2a58d84fa76d92857e56d25", "10b12ad9-40a8-40a6-9c2e-b61ec6ba0e86", "Seeking Forgiveness"),
                new("7c34b1c9108eddb43935d13cb4c65ca0", "8b178eab-5183-445a-832d-22652602fe32", "Bad Blood"),
                new("df19bef39c8aa6a4b9dcaf40450b94dc", "5e681061-628f-4f2c-a361-75df2c89c44d", "The Last Resort"),
            ], []),
            new("Wenduag", [
                new("f7e03a41a7280db4dba44d981e65f312", "51f595f6-2929-4ec2-82f9-933c56aaaba6", "Underground Army"),
                new("72b1ede33bb8cf24bb0f24e526e9f887", "3190f598-aad2-4f11-b1b4-2b9b1a34e6da", "Blood Whispers"),
                new("5ba83bd1a6b1c884794fbb4858480e7f", "5abbc211-2172-41f0-a73a-bc2be3688973", "The Root of Betrayal"),
            ], []),
            new("Sosiel", [
                new("a7bf37ec5a11adc478dee868e7466ec0", "ee3ce8ab-742c-4dcb-abf7-afeb2a358237", "A Farewell"),
                new("3b2116dc509d04c42a9302b2d1acbbff", "9e7c09dd-7e43-42ba-a00e-ff31c693adcb", "From a Dead Woman's Hands"),
                new("80d43447df7c85c42a6b1c106d5404b1", "ae096bb0-888c-4718-9305-5501034aa0f8", "The Impostor"),
                new("cb9359098799bfc4b91b58fe427f9136", "55794869-00ef-4fc5-a404-a6f45d9a1f84", "Prisoner of the Abyss"),
            ], []),
            new("Arueshalae", [
                new("95959bdc1ff82ce4da068684e80603a0", "33884405-4413-47b0-af52-c265cccea9c9", "Borrowed Dreams"),
                new("4b3cd5b2aefaa8b4ba87e72937a0e89e", "e5055ad2-0e86-409f-9539-2741f3ed7237", "Arueshalae Imprisoned"),
                new("b9e34688c759696499f2c826056a3678", "13697579-c517-4b5a-8f01-880e5a5afcea", "Dreams in Ruin"),
                new("a836a86056d777b418cf421aebbc6030", "341158a6-1529-46f9-a70b-af5e1471ecba", "What Do You Dream Of?"),
            ], [
                new("ArueshalaeIsEvil", "Corruption"),
            ]),
            new("Camellia", [
                new("189129cc7a4afa6418ef0c162598e935", "b6d0a1ae-60f3-47fb-9e68-72a496df34a6", "A Noble Intent"),
                new("880d5c0aedfe99544b3d6a7f5aaad94c", "a4f6fa72-380a-406d-82b3-03d0ff915fbc", "What Is Your Heart's Desire?"),
                new("72d7618aeec2e134db7e9728e9fea90a", "7b0b961f-faba-4525-9b5c-65c6f075e3c9", "The Final Drop"),
            ], [
                new("CamelliaLeftAeon", "Left the Aeon commander"),
                new("Camellia_NewName", "New identity"),
            ]),
            new("Daeran", [
                new("0dc8893421712824d813d6bae3a9493c", "64cf7971-596c-47ba-8f10-271621c2da08", "While the World Burns"),
                new("60aa5f75b2a1e2b4c8f1850a676ec371", "8f5fa021-3269-483f-b0a1-53798c59857c", "One Final Breath"),
            ], [
                new("Daeran_Q3_Final_HappyEnd", "Daeran freed by fighting Liotr"),
                new("Daeran_Q3_Final_Dead", "Daeran killed"),
                new("Daeran_Q3_Final_GoodEnd", "Good ending"),
                new("Daeran_Q3_Final_Lobotomy", "Lobotomy"),
                new("Daeran_Q3_Final_ArchEvil", "Evil ending"),
            ]),
            new("Ember", [
                new("1fdf404b17d464a489267f69d58b846d", "ca001456-968e-4dca-8ba5-2ee3ef9cffe4", "The Wayward"),
                new("a3f445a64ee130f4396c20a07c30ece0", "94d70f1d-cd35-4b29-9295-bc4e33bb3949", "The Wicked"),
                new("49b7496143daed149ab4557a9684dd53", "6df91bb7-c875-4eff-82df-3b5af69f1d50", "The Blessed"),
            ], [
                new("EmberEnd_Good", "Good"),
                new("EmberEnd_Law", "Lawful"),
                new("EmberEnd_Evil", "Evil"),
            ]),
            new("Finnean", [
                new("eac41e4707186904fa70293031f2879f", "d1ef693b-2d82-4410-a11c-d54f561560b4", "Finnean's Awakening"),
            ], [
                new("FinneanQuestDecision_A", "Soul released"),
                new("FinneanQuestDecision_B", "Remains a sentient weapon"),
                new("FinneanQuestDecision_C", "Given to the Bladesmith"),
                new("FinneanQuestDecision_A_Lich", "Lich transformation"),
            ]),
            new("Greybor", [
                new("63c336039e510f7488a61b5a41d769d2", "0cf5e0e3-2d9a-4fb2-8968-089fe8d3dbc1", "The Dragon Hunt"),
                new("6377e00508d4c9243a7b89d743d7914c", "a23e34c2-8486-4781-b43e-d95d5f86598e", "A Matter of Reputation"),
                new("bee846a37e6b5c948b93b2feb1e27374", "b4befea6-2263-4ef8-b541-6d0d01b4676a", "The Price of Loyalty"),
            ], [
                new("GreyborEnd_Family_Good", "Family · good"),
                new("GreyborEnd_Family_Bad", "Family · bad"),
                new("GreyborEnd_Crusader_Good", "Crusader · good"),
                new("GreyborEnd_Crusader_Bad", "Crusader · bad"),
                new("GreyborEnd_Guild_Good", "Guild · good"),
                new("GreyborEnd_Guild_Bad", "Guild · bad"),
                new("GreyborEnd_Loner_Good", "Loner · good"),
                new("GreyborEnd_Loner_Bad", "Loner · bad"),
            ]),
            new("Nenio", [
                new("fcf68dc28a7e9df43961d067937e3935", "3bada2b9-3a80-407f-86f8-00f15d195f46", "More than Nothing"),
            ], [
                new("NenioFriend", "Friendship"),
            ]),
            new("Regill", [
                new("9ca7bd68d132db34ba4c9e236a2672a1", "5af90b5b-eb60-4a70-8217-529bd36f7737", "Watch Your Step"),
                new("f1005a8ab9d57704d959605e25ef9383", "081e091e-4251-46b4-a17d-4490feb672de", "The Final Verdict"),
            ], [
                new("AttackAllHellknights", "Hostilities with the Hellknights"),
                new("RegillNotProlictor", "Regill lost his rank"),
            ]),
            new("Seelah", [
                new("f64bbcd67e4d5a1448da06a62af659f8", "c35886fd-be09-4024-877a-d0d7cfea8f57", "A Friend in Need Is a Friend Indeed"),
                new("e6e3a7821c30a7441a1729555a250b23", "858470c5-97fd-4a2f-8cf6-11e349ec4e59", "The League of the Inspiring Cart"),
                new("a1024628f074e4d4f9d2b15956975459", "ef4686d3-8bbd-4a25-95a8-6c23b8db2849", "Till Death Do Us Part"),
                new("5a5a533c9ce630a48b877f9a194840cb", "01aff8c8-ec21-4685-b6a2-0371bdc4aefe", "The Weight of My Sword"),
            ], [
                new("Seelah_BestEnding", "Best"),
                new("Seelah_ModerateEnding", "Moderate"),
                new("Seelah_LawfulEnding", "Lawful"),
                new("Seelah_BadEnding", "Bad"),
            ]),
            new("Ulbrig", [
                new("a2b527551a92452988a02bdb1bfaaa30", "46bcb653-81d6-4385-834a-814d37db25b6", "Call of Stone"),
                new("c10683cb0e234b96a425d9c64a223488", "0b6410eb-4661-4bfd-8f19-6289f771e28e", "Call of Memory"),
                new("9e0e09f593b247a790e7230ae1cf1355", "f5e1eef8-c081-4e57-90af-4c084043e9af", "Call of Kin"),
            ], [
                new("DLC4_HappyEnding", "Ulbrig’s compromise"),
                new("DLC4_Shaman_Ending", "Ysenna’s proposal"),
                new("DLC4_Warlord_Ending", "Sigvorn’s proposal"),
                new("DLC4_Nobody_Ending", "Neither proposal"),
            ]),
            new("Woljif", [
                new("18e9a1a0cdbc0b1499abc12c146ae389", "6200fcde-7f3b-46d4-b8c8-5caa68736f4c", "Stolen Moon"),
                new("fbef28077988e8049a2e9d3d9dd3fd79", "b20c5a54-afa8-4044-a14d-451f0cff5010", "Crescent of the Abyss"),
                new("69e48ef9f17a43b4f935c13864dee8f7", "fe1be5bf-a529-4371-9c5e-29e6481004ca", "Dark Moon Rising"),
            ], [
                new("WoljifHumanEndingGood", "Human · good"),
                new("WoljifHumanEndingBad", "Human · bad"),
                new("WoljifDemonEndingGood", "Demon · good"),
                new("WoljifDemonEndingBad", "Demon · bad"),
            ]),
        ];

        private static readonly Reply Brother = new("a90edf0aff078694d8bbd3e008e3510f", "25a8d9fe-0990-4c87-8808-6e35f62eda93", "Ask whether it is Trever.");
        private static readonly Reply Shield = new("aa0015b23c1acca4bb2a8038867106a4", "ad3dae88-5ea9-45f8-876f-9f76273a181a", "Raise the shield.");
        private static readonly Reply Home = new("dc94c7babb5d7904790f36535e8c29b7", "3d62788c-5c35-41e4-a6de-e2fc593d48b9", "Reassure Trever that he is safe and ask him to come home.");
        private static readonly Reply Betray = new("5ba4694bc04759c498ea7b7cbfa9a75c", "5281fd56-37fe-418a-9633-2efef3159556", "Accuse him of betrayal.");
        private static readonly Reply Hero = new("8ba43af3fc6c14446a01094c0a51c81d", "30dd40a5-d88f-4d4d-97ea-adb23aa6d45a", "Tell him he chose his own path.");
        private static readonly Reply Attack = new("52e28306b066e574d8b4065fbce56cb0", "95e9fbac-b754-419e-b979-2015d529ff9a", "Attack Trever.");
        private static readonly Reply Endured = new("8e5020539305f0d4082bfbb736e2acd0", "48e91b50-f4e8-4f53-86f1-794a93f2a88e", "Consider what the war did to him.");
        private static readonly Reply War = new("cdc075a1ffff0054c84643f19a0d7444", "d5cb2856-3f20-4472-bf92-2d63586e595f", "Explain how war can change a person.");
        private static readonly Reply Talk = new("fb42776ee410415438b1400b644a0203", "6682cb7b-2e2a-495b-b3a8-70edc8de04c6", "Ask what there is to discuss.");
        private static readonly Reply Unworthy = new("5af0a44cbebe7154cbdc789d51ded88b", "762201a7-804b-4318-8e9d-d8e244e36c82", "Say she was too easily defeated to deserve a place.");
        private static readonly Reply SendAway = new("e1c3053e6232d3c43924494a6189f624", "048c1f13-0056-42d7-ab1c-42b3408a46e5", "Send her away after the lesson.");
        private static readonly Reply AcceptEarly = new("65f9948e320213d4791aff828c5ddf93", "9ad29ef1-9a75-4248-ac48-4174076cb359", "Allow her to join immediately.");
        private static readonly Reply Invite = new("3cb1f5e6e6711bf459b2dc0eed2a2800", "24660ced-e332-406a-ac7e-e7b5c493bfb9", "Thank her and invite her into the party.");
        private static readonly Reply Worthy = new("48d87a8ee78b8024da05df89b67ac194", "224ec8ab-f915-41e7-999b-205dcbf42907", "Tell her she is worthy of serving you.");
        private static readonly Reply Kin = new("20ee9c7ee834ef14a9a9017358709e08", "72a84aaa-f39c-4dde-ba7e-85586c5c7019", "Point out that the tribe has sided with you.");
        private static readonly Reply Plans = new("cb105e898c361aa438fc3b9f70a586b3", "8fffca18-2440-46f9-b791-14f2090d7d5b", "Ask Lann what he plans to do.");
        private static readonly Reply InviteLann = new("a7074015c778e724ca55c85344da8777", "c042b943-5ba7-460e-9a79-556bdcedd6fa", "Welcome Lann as a companion.");
        private static readonly Reply Kneel = new("d3daef3e80b23274fa61b6511f23d16a", "ff9b11cf-e33b-435d-9485-77bc75b270d7", "Order Wenduag to kneel during training.");
        private static readonly Reply Book = new("794322736d911344cb9f95e5a78faad7", "6fd0d016-854d-4e96-86c6-1787d7e9d43f", "Entrust Dyra’s book to Wenduag.");
        private static readonly Reply GuardBook = new("eb8807e8816a29f49a13f0a5adc4cefd", "6e6744cc-fcd6-45ed-918a-d77a87ed6f56", "Ask Wenduag to guard the book.");
        private static readonly Reply BetrayEnemy = new("aed87fd15cf929b4e9ef39f20ed47f03", "a2368b20-bef9-453a-9fe7-2c3a8d8da388", "Explain why betraying your enemy benefits her.");
        private static readonly Reply DemonPower = new("b46030781768fd548be55f99bb620077", "c2ac100d-b66c-4a67-a10b-dc5672089aaf", "Encourage Woljif to take the power.");
        private static readonly Reply HumanFriends = new("3b0f628f40161eb4e951421635859fee", "140483c2-8b27-42b8-bf22-4c73cfe8323e", "Remind Woljif of his loyal friends.");

        private static IEnumerable<string> CompanionKeys =>
            Stories.SelectMany(s => s.Quests).Select(q => q.TitleKey)
                .Concat(Conversations.SelectMany(c => c.Choices).Select(c => c.Reply.Key))
                .Concat(new[] { Brother, Shield, Home, Betray, Hero, Attack, Endured, War, Talk, Unworthy, SendAway, AcceptEarly, Invite, Worthy, Kin, Plans, InviteLann,
                    Kneel, Book, GuardBook, BetrayEnemy, DemonPower, HumanFriends }.Select(r => r.Key));
    }
}
