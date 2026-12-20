using Arcemi.Models;
using Arcemi.Models.PathfinderWotr;
using Newtonsoft.Json.Linq;
using System.Linq;
using Xunit;

namespace Arcemi.Tests
{
    [Collection("SharedGameResources")]
    public class WotrRomanceGuideTests
    {
        private const string Arueshalae = "6a3fdd0758fe78d4aa2c3b26d7614fbc";
        private const string Parent = "d6a90c0f6536331498cafa1f3195d886";
        private const string Mistake = "543a6e475aeb9bf4eafb43903e3e186b";
        private const string Galfrey = "c9358d866e0b3844b8d72536ca60e4b4";

        private static (PlayerModel Player, IGameDataTabs Tabs) Guide(params string[] ids)
        {
            var data = new JObject {
                ["Chapter"] = 3,
                ["m_Dialog"] = new JObject { ["ShownCues"] = new JArray(), ["SelectedAnswers"] = new JArray() },
                ["EtudesSystem"] = new JObject {
                    ["$id"] = "1",
                    ["m_EtudesData"] = new JArray(ids.Select(id => new JObject { ["Key"] = id, ["Value"] = "Started" })),
                    ["Facts"] = new JObject {
                        ["$id"] = "2",
                        ["m_Facts"] = new JArray(ids.Select((id, i) => new JObject {
                            ["$id"] = (3 + i).ToString(), ["$type"] = EtudeFactItemModel.TypeRef, ["Blueprint"] = id, ["IsActive"] = true
                        }))
                    }
                }
            };
            var refs = new References();
            refs.VisitTree(null, data);
            var player = new PlayerModel(new ModelDataAccessor(data, refs));
            return (player, Assert.IsAssignableFrom<IGameDataTabs>(Assert.Single(WotrRomanceGuide.Create(player).Properties)));
        }

        private sealed record QuestBook(params IGameStateQuestEntry[] Quests) : IGameStateQuestBook
        {
            public System.Collections.Generic.IReadOnlyList<IGameStateQuestEntry> Entries => Quests;
        }

        private static IGameDataTabs Story(PlayerModel player) =>
            (IGameDataTabs)WotrStoryGuide.Create(player, null, new QuestBook(), () => []).Properties.Single();

        private static IGameDataAction[] Changes(IGameDataTabs tabs) => tabs.Pages
            .SelectMany(page => page.Properties.OfType<IGameDataRecommendation>())
            .Where(r => r.Action != null).Select(r => r.Action).ToArray();

        [Theory]
        [InlineData("c5f337bfd0498dc4c96e8ab4618f805b", "8a2958dd31ec83144a1b1343e4971856")]
        [InlineData("25a4ce7bd565df54aa3429a48bfedfe8", "7bb567c76a2f361409c941ea127c6314")]
        public void BothDrezenQuestVariantsTrackTheirOwnRescueResults(string tavern, string prison)
        {
            var (player, _) = Guide("f6c1fee79b747214dbbf69b8f49a4b74", "7a5ca3e1daba1ee42b92ce312a9fae7c");
            player.Chapter = 4;
            player.GetAccessor().UnderlyingObject["m_QuestBook"] = new JObject {
                ["$id"] = "51",
                ["Facts"] = new JObject {
                    ["$id"] = "52",
                    ["m_Facts"] = new JArray(new JObject {
                        ["$id"] = "53", ["$type"] = QuestFactItemModel.TypeRef,
                        ["PersistentObjectives"] = new JArray(
                            new JObject { ["$id"] = "54", ["Blueprint"] = tavern, ["m_State"] = "Failed" },
                            new JObject { ["$id"] = "55", ["Blueprint"] = prison, ["m_State"] = "Completed" })
                    })
                }
            };
            var tabs = Story(player);
            Assert.Empty(Changes(tabs));
            var rows = tabs.Pages.Single(p => p.Name == "Important decisions").Properties
                .OfType<IGameDataChecklist>().Single(c => c.Title.Contains("Return to Drezen")).Items;
            Assert.Contains(rows, row => row.Label.Contains("tavern") && row.State == GameDataCheckState.Failed);
            Assert.Contains(rows, row => row.Label.Contains("Hilor") && row.State == GameDataCheckState.Complete);
        }

        private static IGameDataTabs Companions(PlayerModel player) =>
            (IGameDataTabs)WotrStoryGuide.CreateCompanions(player).Properties.Single();

        private const string Victim = "597ecdcfecf342c4a8c5d1d5c3fc15d5";
        private const string Sosiel = "da7ac65b8172ed249b1ad8628c62e982";

        private static PlayerModel ArenaPlayer(int? victim, params string[] other)
        {
            var (player, _) = Guide(other.Prepend(Sosiel).ToArray());
            player.Chapter = 4;
            var flags = new JArray(
                new JObject { ["Key"] = "3093cf258c017434bb8783e6e9624745", ["Value"] = 4 },
                new JObject { ["Key"] = "6b6e20f6da196804ea2505d6bf9037e6", ["Value"] = 7 });
            if (victim.HasValue) {
                flags.Add(new JObject { ["Key"] = Victim, ["Value"] = victim.Value });
            }
            player.GetAccessor().UnderlyingObject["m_UnlockableFlags"] = new JObject {
                ["$id"] = "777", ["m_UnlockedFlags"] = flags
            };
            return player;
        }

        private static void CompleteQuest(PlayerModel player, string id)
        {
            player.GetAccessor().UnderlyingObject["m_QuestBook"] = new JObject {
                ["$id"] = "51",
                ["Facts"] = new JObject {
                    ["$id"] = "52",
                    ["m_Facts"] = new JArray(new JObject {
                        ["$id"] = "53", ["$type"] = QuestFactItemModel.TypeRef, ["Blueprint"] = id, ["m_State"] = "Completed"
                    })
                }
            };
        }

        private static void AddScore(PlayerModel player, string key, int value)
        {
            var flag = player.UnlockableFlags.Items.Add();
            flag.Key = key;
            flag.Value = value;
        }

        [Theory]
        [InlineData(0, 0, 0, "Good")]
        [InlineData(1, 2, 2, "Lawful")]
        [InlineData(1, 2, 3, "Evil")]
        [InlineData(2, 2, 1, "Good")]
        public void EmberUsesQuestTieOrderAndCanRaiseGoodAfterTheWicked(int good, int law, int evil, string lead)
        {
            var player = ArenaPlayer(1, "3a708ad53771a2d44ac506361fb7aafc");
            CompleteQuest(player, "a3f445a64ee130f4396c20a07c30ece0");
            AddScore(player, "143421f69c04df047ab0e537640d9e69", good);
            AddScore(player, "5efbfae4bcf7aa74792da0423fb02bac", law);
            AddScore(player, "b388259df998a2a4183b12304eafb4b3", evil);
            var tabs = Companions(player);
            string Lead() => tabs.Pages.Single(p => p.Name == "Ember").Properties.OfType<IGameDataRecommendation>().First().Title;
            Assert.Equal("Current lead · " + lead, Lead());
            if (lead != "Good") {
                Assert.Single(Changes(tabs)).Invoke();
                Assert.Equal("Current lead · Good", Lead());
            }
            Assert.Empty(Changes(tabs));
        }

        [Theory]
        [InlineData(15, "Daeran turns on Liotr")]
        [InlineData(16, "Lobotomy risk")]
        [InlineData(24, "Lobotomy risk")]
        [InlineData(25, "Favorable verdict")]
        public void DaeranTrustRequiresSupportAndAnEligiblePath(int trust, string result)
        {
            const string daeran = "e49732bbb3126ec4280cf7f12946abad";
            const string support = "805c46a62daee954983e1e3ab42f4ab8";
            const string demon = "9a3739370f84b0b4196d0e4d326ea3a8";
            var player = ArenaPlayer(1, daeran, support);
            AddScore(player, "7257f5a4c85c3814fb5fb26fe87f2fd4", trust);
            var tabs = Companions(player);
            Assert.Contains(tabs.Pages.Single(p => p.Name == "Daeran").Properties.OfType<IGameDataRecommendation>(),
                r => r.Title.EndsWith(result));
            if (trust < 25) {
                Assert.Single(Changes(tabs)).Invoke();
            }
            Assert.Empty(Changes(tabs));
            Assert.Empty(Changes(Companions(ArenaPlayer(1, daeran))));
            Assert.Empty(Changes(Companions(ArenaPlayer(1, daeran, support, demon))));
        }

        [Fact]
        public void GreyborCorrectionRechecksActAndRejectsDuplicateCounters()
        {
            const string loyalty = "34f0f22738c283240af69dabf825dd21";
            var player = ArenaPlayer(1, "bad3705ac7bb7bc43ba7e67db75c2245");
            AddScore(player, loyalty, -1);
            var tabs = Companions(player);
            var change = Assert.Single(Changes(tabs));
            player.Chapter = 5;
            change.Invoke();
            Assert.Equal(-1, player.UnlockableFlags.Items.Last().Value);
            player.Chapter = 4;
            AddScore(player, loyalty, 0);
            Assert.False(change.IsEnabled);
            Assert.Empty(Changes(tabs));
        }

        [Fact]
        public void FriendshipAndCompletedLoyaltyQuestLeaveLaterConversationsAvailable()
        {
            var player = ArenaPlayer(1, "94503247ce3979a468c54a42a4b862bd", "9748dacf968fdbf408af504d00e3e38e",
                "bad3705ac7bb7bc43ba7e67db75c2245", "130007ace09c9034989035d77b4b1564", "84b4471249a48d84c822d38396c698d9");
            CompleteQuest(player, "bee846a37e6b5c948b93b2feb1e27374");
            player.Chapter = 5;
            var tabs = Companions(player);
            string[] Scenes(string name) => tabs.Pages.Single(p => p.Name == name).Properties.OfType<IGameDataObject>()
                .SelectMany(o => o.Properties.OfType<IGameDataChecklist>()).Select(c => c.Title).ToArray();
            Assert.Contains("Enigma · Bringing Nenio back", Scenes("Nenio"));
            Assert.Contains("Loyal Greybor · Plans after the war", Scenes("Greybor"));
            Assert.Contains("Elan’s request", Scenes("Seelah"));
            player.GetAccessor().UnderlyingObject["m_Dialog"]["ShownDialogs"] = new JArray("e17e0900947b47b47aacd875f6490626");
            Assert.DoesNotContain("Elan’s request", Scenes("Seelah"));
        }

        private static string TreverStatus(IGameDataTabs tabs) => tabs.Pages.Single(p => p.Name == "Trever")
            .Properties.OfType<IGameDataChecklist>().First().Items.First().Status;

        [Theory]
        [InlineData(null, 1)]
        [InlineData(-2, 1)]
        [InlineData(0, 1)]
        [InlineData(11, 10)]
        public void ArenaCorrectionChangesOnlyTheVictimCounter(int? before, int expected)
        {
            var player = ArenaPlayer(before);
            var tabs = Companions(player);
            Assert.Equal("Recruitment reply locked", TreverStatus(tabs));
            var action = Assert.Single(Changes(tabs));
            action.Invoke();
            action.Invoke();
            Assert.False(action.IsEnabled);
            Assert.Equal(new[] { 4, 7, expected }, player.UnlockableFlags.Items.Select(i => i.Value));
            Assert.Equal("Recruitment reply unlocked", TreverStatus(tabs));
            Assert.Empty(Changes(tabs));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(10)]
        public void OtherCountersDoNotBlockTrever(int victim)
        {
            var tabs = Companions(ArenaPlayer(victim));
            Assert.Equal("Recruitment reply unlocked", TreverStatus(tabs));
            Assert.Empty(Changes(tabs));
        }

        [Theory]
        [InlineData("81acdfdea46f56d49b39f140f23a242c")]
        [InlineData("fa115f0f0fab488c93b67fac574801c7")]
        [InlineData("47f616821269bb14bb8dc7ea3684a425")]
        [InlineData("e3293cedc4da49129bd724d0e0d71e4a")]
        [InlineData("52f7c62f8de24fd1a8ca6f2e366a2f28")]
        public void NoCorrectionForAnArenaInProgressOrAnExistingOutcome(string marker)
        {
            var tabs = Companions(ArenaPlayer(null, marker));
            Assert.Empty(Changes(tabs));
        }

        [Fact]
        public void WoljifTieAfterTheReplyFavorsTheDemon()
        {
            var player = ArenaPlayer(1, "c1327dad3c1897f46aa7a4717d513f24");
            var demon = player.UnlockableFlags.Items.Add();
            demon.Key = "a578c3c54f334dd408a12125c23516c0";
            demon.Value = 1;
            var tabs = Companions(player);
            GameDataCheck HumanChoice() => tabs.Pages.Single(p => p.Name == "Woljif").Properties
                .OfType<IGameDataObject>().Single(o => o.Name.StartsWith("Dark Moon Rising")).Properties
                .OfType<IGameDataChecklist>().Single().Items.First();
            Assert.Equal(GameDataCheckState.Warning, HumanChoice().State);
            demon.Value = 0;
            Assert.Equal(GameDataCheckState.Complete, HumanChoice().State);
        }

        [Fact]
        public void TreverCorrectionRequiresSosielAndAnOpenQuestWindow()
        {
            var player = ArenaPlayer(0);
            var tabs = Companions(player);
            var action = Assert.Single(Changes(tabs));
            player.Chapter = 5;
            Assert.False(action.IsEnabled);
            player.Chapter = 4;
            player.EtudesSystem.Facts.Items.Single().IsActive = false;
            Assert.False(action.IsEnabled);
            Assert.Empty(Changes(tabs));
        }

        [Fact]
        public void ArenaConfirmationRechecksCounterAndDialogue()
        {
            var player = ArenaPlayer(0);
            var tabs = Companions(player);
            var action = Assert.Single(Changes(tabs));
            player.UnlockableFlags.Items.Last().Value = 15;
            Assert.False(action.IsEnabled);
            action.Invoke();
            Assert.Equal(15, player.UnlockableFlags.Items.Last().Value);
            player.UnlockableFlags.Items.Last().Value = 0;
            player.GetAccessor().UnderlyingObject["m_Dialog"]["ShownDialogs"] = new JArray("2aaf5942687b4754a8a53229ecc0884f");
            Assert.False(action.IsEnabled);
            Assert.Empty(Changes(tabs));
        }

        [Fact]
        public void DuplicateCountersDisableTreverCorrection()
        {
            var player = ArenaPlayer(0);
            var duplicate = player.UnlockableFlags.Items.Add();
            duplicate.Key = Victim;
            duplicate.Value = 1;
            var tabs = Companions(player);
            Assert.Equal("Conflicting counters", TreverStatus(tabs));
            Assert.Empty(Changes(tabs));
        }

        [Fact]
        public void RedeemedWenduagShowsAnInvitationWithoutAddingHerToTheParty()
        {
            var (player, _) = Guide("aa18347814a16f943a734f4f67c9032d", "52576309e24d8024fbc08c2ff7016c2f",
                "dc908c2490d6f4c4393ff26967aa6566");
            player.Chapter = 4;
            var tabs = Companions(player);
            IGameDataObject Page() => tabs.Pages.Single(p => p.Name == "Wenduag");
            Assert.Contains(Page().Properties.OfType<IGameDataObject>(), o => o.Name.Contains("Invite Wenduag"));
            Assert.Empty(Changes(tabs));
            player.GetAccessor().UnderlyingObject["m_Dialog"]["ShownDialogs"] = new JArray("4ca935baf58573945bc94ef4865ec7eb");
            Assert.DoesNotContain(Page().Properties.OfType<IGameDataObject>(), o => o.Name.Contains("Invite Wenduag"));
            Assert.Equal(3, player.EtudesSystem.Facts.Items.Count);
        }

        [Fact]
        public void WenduagFirstUsesDuelRouteAndOtherStoriesFollowTheRoster()
        {
            var (player, _) = Guide("44266407bc1241e4bb108fc03a01d8df", "c4dc919313ab8de4f9f4adbe8826d801");
            var tabs = Companions(player);
            var lann = tabs.Pages.Single(p => p.Name == "Lann");
            Assert.Contains(lann.Properties.OfType<IGameDataObject>(), o => o.Name.Contains("Invite Lann"));
            Assert.DoesNotContain(lann.Properties.OfType<IGameDataChecklist>(), c => c.Title.Contains("Savamelekh"));
            Assert.DoesNotContain(tabs.Pages, p => p.Name == "Seelah");
            Assert.DoesNotContain(Story(player).Pages, p => p.Name == "Companion outcomes");
        }

        [Fact]
        public void WardstoneSwitchKeepsBothEtudesStartedAndLinksTheNewFact()
        {
            const string stone = "bc1ae93482ba83a4dbf2c0e38a4cdca2";
            const string noStone = "7a5ca3e1daba1ee42b92ce312a9fae7c";
            var (player, _) = Guide("f6c1fee79b747214dbbf69b8f49a4b74", noStone);
            var tabs = Story(player);
            Assert.Empty(Changes(tabs));
            player.Chapter = 4;
            var action = Assert.Single(Changes(tabs));
            player.Chapter = 5;
            Assert.False(action.IsEnabled);
            action.Invoke();
            Assert.Equal(2, player.EtudesSystem.Facts.Items.Count);
            player.Chapter = 4;
            action.Invoke();
            Assert.False(action.IsEnabled);
            Assert.Empty(Changes(tabs));
            Assert.All(player.EtudesSystem.EtudesData, e => Assert.Equal(EtudeStates.Started, e.Value));
            var facts = player.EtudesSystem.Facts.Items;
            Assert.False(facts.Single(f => f.Blueprint == noStone).IsActive);
            var added = Assert.Single(facts, f => f.Blueprint == stone);
            Assert.True(added.IsActive);
            Assert.Equal("3", (string)added.GetAccessor().UnderlyingObject["SourceFact"]["$ref"]);
        }

        [Theory]
        [InlineData("eb0d42923a0cf6c4281b0925337e8591")]
        [InlineData("fcf0dadf1cff4cd4db068bdcbad70479")]
        [InlineData("48b3d1b7ac1c69343b38366e14b02709")]
        [InlineData("7a5ca3e1daba1ee42b92ce312a9fae7c")]
        public void WardstoneNeverChangesDuringSiegeOrWithDuplicateRecords(string extra)
        {
            var (player, _) = Guide("f6c1fee79b747214dbbf69b8f49a4b74", "7a5ca3e1daba1ee42b92ce312a9fae7c", extra);
            player.Chapter = 4;
            Assert.Empty(Changes(Story(player)));
        }

        [Fact]
        public void CampUnlockDoesNotSelectAPathOrRecruitNurah()
        {
            var (player, _) = Guide("f7e48eaf81461f546a2257c2b4b21584", "7700c853aa0c35a409525001cb4c4a22");
            player.Chapter = 2;
            var tabs = Story(player);
            Assert.Single(Changes(tabs)).Invoke();
            Assert.Empty(Changes(tabs));
            Assert.Equal("f6dce66b61f98eb4dbe6388e16b1de11", player.EtudesSystem.Facts.Items.Last().Blueprint);
            Assert.Equal(3, player.EtudesSystem.Facts.Items.Count);
        }

        [Fact]
        public void PuluraRequiresRecruitmentAndStopsOfferingItAfterTheChoice()
        {
            var (player, _) = Guide("4e304b60adae45542960f794e48fea92", "9852934b574e14e4e82cd487f996d864", "a86ab44f1a4d3f54fbeb51f5568bbb5c");
            var tabs = Story(player);
            var action = Assert.Single(Changes(tabs));
            var answers = (JArray)player.GetAccessor().UnderlyingObject["m_Dialog"]["SelectedAnswers"];
            answers.Add("2b16ddf68d3ff0e4aa1d2a4d92b8de8d");
            Assert.False(action.IsEnabled);
            Assert.Empty(Changes(tabs));
            answers.Clear();
            action.Invoke();
            Assert.Empty(Changes(tabs));
            Assert.Equal("a879a3a637a7eeb43b40677e4a8c4450", player.EtudesSystem.Facts.Items.Last().Blueprint);
        }

        [Theory]
        [InlineData("af394a43ba7c1314bb31aea74a5e4c0e", 0)]
        [InlineData("30d30b2160efd0d40a787a72dedddf41", 1)]
        [InlineData("94d9b1d3a56829640ab649f65fe5c893", 1)]
        public void LannNeedsBothMilestonesOrAnActiveRomance(string marker, int expected)
        {
            var (player, _) = Guide("2aed8294f29aaca44b9bdd66af11cbec", "dc908c2490d6f4c4393ff26967aa6566", marker);
            player.Chapter = 5;
            var tabs = Companions(player);
            Assert.Equal(expected, Changes(tabs).Length);
            foreach (var action in Changes(tabs)) {
                action.Invoke();
            }
            Assert.Empty(Changes(tabs));
            var outcomes = tabs.Pages.Single(p => p.Name == "Lann");
            Assert.Contains(outcomes.Properties.OfType<IGameDataChecklist>().Single(c => c.Title.Contains("Savamelekh")).Items,
                row => row.Label.Contains("survival") && row.State == GameDataCheckState.Complete);
        }

        [Fact]
        public void LannCorrectionsExpireWhenHeAsksToGoAlone()
        {
            var (player, _) = Guide("2aed8294f29aaca44b9bdd66af11cbec", "dc908c2490d6f4c4393ff26967aa6566");
            player.Chapter = 5;
            var tabs = Companions(player);
            var actions = Changes(tabs);
            Assert.Equal(2, actions.Length);
            player.GetAccessor().UnderlyingObject["m_Dialog"]["ShownDialogs"] = new JArray("3df3c4796f901da4f8acfaea8a187eb3");
            Assert.Empty(Changes(tabs));
            Assert.All(actions, a => Assert.False(a.IsEnabled));
        }

        private const string AeonParent = "a8c4e21fcab214149b6f347d160052a4";
        private const string AeonPower = "d85f7367b453b7b468b77e5e708297ae";
        private const string AeonFailed = "55a1d5a0cb3f6d847803863c16fdeefd";
        private const string TricksterParent = "f7e48eaf81461f546a2257c2b4b21584";
        private const string TricksterUnlock = "f6dce66b61f98eb4dbe6388e16b1de11";
        private const string LichParent = "f53a2a3af99353b44baf808b60d02e6e";
        private const string LichLocked = "a58f792aa21a99740b0ff774109027b6";

        private static IGameDataTabs Mythic(PlayerModel player, params ClassModel[] classes) =>
            (IGameDataTabs)WotrStoryGuide.CreateMythicPaths(player, null, () => classes).Properties.Single();

        private static string PathStatus(IGameDataTabs tabs, string name) =>
            tabs.Pages[0].Properties.OfType<IGameDataChecklist>().SelectMany(list => list.Items).Single(i => i.Label == name).Status;

        [Fact]
        public void AeonRepairReactivatesTheExistingFactAndPreservesTheWardstone()
        {
            const string fixedStone = "ee8eb65f7f2feb848ae546778fdedc0f";
            var (player, _) = Guide(AeonParent, AeonPower, AeonFailed, fixedStone);
            player.Chapter = 2;
            var power = player.EtudesSystem.Facts.Items.Single(i => i.Blueprint == AeonPower);
            power.IsActive = false;
            var tabs = Mythic(player);
            Assert.Equal("Blocked", PathStatus(tabs, "Aeon"));
            var action = Assert.Single(Changes(tabs));
            action.Invoke();
            action.Invoke();
            Assert.Equal("Unlocked", PathStatus(tabs, "Aeon"));
            Assert.Empty(Changes(tabs));
            Assert.True(power.IsActive);
            Assert.True(player.EtudesSystem.Facts.Items.Single(i => i.Blueprint == fixedStone).IsActive);
            Assert.DoesNotContain(player.EtudesSystem.EtudesData, e => e.Key == AeonFailed);
            Assert.DoesNotContain(player.EtudesSystem.Facts.Items, f => f.Blueprint == AeonFailed);
            Assert.Single(player.EtudesSystem.Facts.Items, f => f.Blueprint == AeonPower);
        }

        [Theory]
        [InlineData(EtudeStates.Completed)]
        [InlineData(EtudeStates.PreCompleted)]
        public void RestoreAzataReusesTheClosedEntryAndClearsRejection(string state)
        {
            const string accepted = "e6669aad304206c4d969f6602e6b412e";
            const string rejected = "8ababf51a4e25174e88c471f7677a835";
            var (player, _) = Guide("f0bdf961bc799394a8c2a01fe25ed345", rejected);
            player.Chapter = 2;
            var item = player.EtudesSystem.EtudesData.Add();
            item.Key = accepted;
            item.Value = state;
            var tabs = Mythic(player);
            Assert.Single(Changes(tabs)).Invoke();
            Assert.Equal("Unlocked", PathStatus(tabs, "Azata"));
            Assert.Equal(EtudeStates.Started, Assert.Single(player.EtudesSystem.EtudesData, e => e.Key == accepted).Value);
            Assert.DoesNotContain(player.EtudesSystem.Facts.Items, f => f.Blueprint == rejected);
            var fact = Assert.Single(player.EtudesSystem.Facts.Items, f => f.Blueprint == accepted);
            Assert.Equal("3", (string)fact.GetAccessor().UnderlyingObject["SourceFact"]["$ref"]);
        }

        [Fact]
        public void LibraryOffersNaturalChoicesThenAllowsAnUnlockWithoutSelectingTrickster()
        {
            var (player, _) = Guide(TricksterParent);
            player.Chapter = 1;
            var tabs = Mythic(player);
            Assert.Empty(Changes(tabs));
            var page = tabs.Pages.Single(p => p.Name == "Trickster");
            Assert.Contains(page.Properties.OfType<IGameDataObject>(), o => o.Name.StartsWith("Blackwing Library"));
            player.GetAccessor().UnderlyingObject["m_Dialog"]["ShownDialogs"] = new JArray("36f4d2c5e53171d4e9bcfb2a54beffef");
            Assert.Single(Changes(tabs)).Invoke();
            Assert.Equal("Unlocked", PathStatus(tabs, "Trickster"));
            Assert.Single(player.EtudesSystem.Facts.Items, f => f.Blueprint == TricksterUnlock);
            Assert.Empty(Changes(tabs));
        }

        [Fact]
        public void UnlockRechecksClassesAndActAtConfirmation()
        {
            var (player, _) = Guide(TricksterParent);
            player.Chapter = 2;
            var angel = new ClassModel(new ModelDataAccessor(new JObject {
                ["CharacterClass"] = "a5a9fe8f663d701488bd1db8ea40484e", ["Level"] = 0
            }, new References()));
            var tabs = Mythic(player, angel);
            var action = Assert.Single(Changes(tabs));
            angel.Level = 1;
            Assert.False(action.IsEnabled);
            action.Invoke();
            Assert.Empty(Changes(tabs));
            angel.Level = 0;
            player.Chapter = 3;
            action.Invoke();
            Assert.Empty(Changes(tabs));
            Assert.Single(player.EtudesSystem.Facts.Items);
        }

        [Theory]
        [InlineData("3a82aba4de71b89458ac82949ed957c4")]
        [InlineData("99622b80d692457890f58f73ed864f30")]
        [InlineData(TricksterParent)]
        public void ChosenPathStandaloneCampaignOrDuplicateParentDisableChanges(string marker)
        {
            var (player, _) = Guide(TricksterParent, marker);
            player.Chapter = 2;
            Assert.Empty(Changes(Mythic(player)));
        }

        [Theory]
        [InlineData("ef0c98bcce6201f4dbf17e141ffa4e44")]
        [InlineData("244fc34bba8b7d241b46fc0f39151261")]
        [InlineData("f5b94006cf94aca41ae4546367775468")]
        [InlineData(null)]
        public void LichRequiresTheWandHandoverAndIntactQuest(string blocker)
        {
            var player = ArenaPlayer(1, blocker == null ? [LichParent] : [LichParent, blocker]);
            player.Chapter = 2;
            AddScore(player, LichLocked, 1);
            var tabs = Mythic(player);
            Assert.Empty(Changes(tabs));
            player.GetAccessor().UnderlyingObject["m_Dialog"]["SelectedAnswers"] = new JArray("6bdbf6a00cf922449a40f544da1341c1");
            if (blocker == null) {
                Assert.Single(Changes(tabs)).Invoke();
                Assert.DoesNotContain(player.UnlockableFlags.Items, f => f.Key == LichLocked);
                Assert.Equal("Unlocked", PathStatus(tabs, "Lich"));
            }
            Assert.Empty(Changes(tabs));
        }

        [Fact]
        public void StoryGuideSeparatesPotentialEvidenceFromPersuasionAndUsesPathSpecificLevels()
        {
            var (player, _) = Guide("872600ab8da5d5a44af268870445d1d9", "e6669aad304206c4d969f6602e6b412e");
            player.Chapter = 5;
            var dragon = new ClassModel(new ModelDataAccessor(new JObject {
                ["CharacterClass"] = "daf1235b6217787499c14e4e32142523", ["Level"] = 2
            }, new References()));
            var story = WotrStoryGuide.Create(player, null, new QuestBook(), () => [dragon]);
            var tabs = (IGameDataTabs)story.Properties.Single();
            var pages = tabs.Pages;
            Assert.Equal(3, pages.Count);
            Assert.Equal("Unlocked", PathStatus(Mythic(player), "Azata"));
            var lists = pages[0].Properties.OfType<IGameDataChecklist>().ToArray();
            Assert.Single(lists.Single(l => l.Title.StartsWith("Possible arguments")).Items, i => i.State == GameDataCheckState.Complete);
            Assert.Equal("Not recorded", lists.Single(l => l.Title == "Final conversation").Items.Single().Status);
            dragon.Level = 3;
            player.GetAccessor().UnderlyingObject["m_Dialog"]["ShownDialogs"] = new JArray("246a775cece781740be00eed028086cf");
            var arguments = tabs.Pages[0].Properties.OfType<IGameDataChecklist>().Single(l => l.Title.StartsWith("Possible arguments")).Items;
            Assert.Equal(3, arguments.Count(i => i.State == GameDataCheckState.Complete));
        }

        private static GameDataCheck AscensionCheck(IGameDataTabs tabs, string label) =>
            tabs.Pages[0].Properties.OfType<IGameDataChecklist>().SelectMany(list => list.Items).Single(c => c.Label == label);

        [Fact]
        public void AscensionRecognizesTheLexiconTransferToGalfrey()
        {
            var (player, _) = Guide("6507504aed4f4ee47955799dee561b19");
            player.Chapter = 3;
            var tips = Story(player).Pages[0].Properties.OfType<IGameDataRecommendation>();
            Assert.Contains(tips, tip => tip.Title == "Lexicon · Galfrey");
            Assert.DoesNotContain(tips, tip => tip.Title.Contains("Areelu’s laboratory"));
        }

        [Fact]
        public void AscensionDoesNotCountPresentedArgumentsTwice()
        {
            var player = ArenaPlayer(null, "872600ab8da5d5a44af268870445d1d9");
            player.Chapter = 6;
            AddScore(player, "9c2c5700ed967f545926f14410e05885", 4);
            player.GetAccessor().UnderlyingObject["m_Dialog"]["SelectedAnswers"] = new JArray("bfd50492ceac7bd4e9053c3f8626b0d3");
            var tabs = Story(player);
            Assert.Equal("Presented", AscensionCheck(tabs, "Take the crossbow in the prologue").Status);
            Assert.Equal("4", AscensionCheck(tabs, "Persuasion points").Status);
            Assert.Contains("0 of 7 arguments ready", tabs.Pages[0].Properties.OfType<IGameDataRecommendation>().First().Detail);
        }

        [Fact]
        public void AscensionKeepsFutureChoicesCollapsedAndRefreshesTheCurrentAct()
        {
            var (player, _) = Guide();
            player.Chapter = 2;
            var tabs = Story(player);
            var page = tabs.Pages[0];
            Assert.Contains(page.Properties.OfType<IGameDataRecommendation>(), r => r.Title.Contains("Drezen"));
            Assert.DoesNotContain(page.Properties.OfType<IGameDataRecommendation>(), r => r.Title.Contains("palace"));
            Assert.Contains(page.Properties.OfType<IGameDataObject>(), o => o.IsCollapsable && o.Name == "Later acts · Spoilers");
            player.Chapter = 4;
            var palace = tabs.Pages[0].Properties.OfType<IGameDataChecklist>().Single(c => c.Items.Count == 6);
            Assert.All(palace.Items, c => Assert.Equal(GameDataCheckState.Pending, c.State));
            player.GetAccessor().UnderlyingObject["m_Dialog"]["SelectedAnswers"] = new JArray("439da14dd2f7274428bc741f771319cc");
            palace = tabs.Pages[0].Properties.OfType<IGameDataChecklist>().Single(c => c.Items.Count == 6);
            Assert.Single(palace.Items, c => c.Status == "Selected");
        }

        [Theory]
        [InlineData(14, false)]
        [InlineData(15, true)]
        [InlineData(21, true)]
        [InlineData(22, false)]
        public void AscensionDateUsesThePlayerStartDateAndInclusiveBounds(int day, bool inRange)
        {
            var (player, _) = Guide();
            player.Chapter = 6;
            player.GetAccessor().UnderlyingObject["StartDate"] = "2024-04-01T00:00:00";
            player.GameTime = System.TimeSpan.FromDays(day - 1);
            Assert.Equal(inRange, AscensionCheck(Story(player), "15–21 Gozran (April)").State == GameDataCheckState.Complete);
        }

        [Theory]
        [InlineData(0, "You alone")]
        [InlineData(1, "You and Areelu")]
        [InlineData(3, "You and Areelu")]
        [InlineData(4, "You and companions")]
        [InlineData(5, "Everyone")]
        public void AscensionInventoryCountsStacksAndAtMostOneKnife(int crystals, string outcome)
        {
            var (player, _) = Guide();
            player.Chapter = 5;
            static ItemModel Item(string id, int count) => new(new ModelDataAccessor(new JObject {
                ["m_Blueprint"] = id, ["m_Count"] = count
            }, new References()));
            var items = new[] {
                Item("b4d15b762b88e714bb61e6e182a050e2", crystals),
                Item("d9385822b9871ac468e00aa01b68d45a", 3)
            };
            var story = WotrStoryGuide.Create(player, null, new QuestBook(), () => [], () => items);
            var tabs = (IGameDataTabs)story.Properties.Single();
            Assert.Equal(outcome, AscensionCheck(tabs, "Ascension choices").Status);
            items[0].Count = 6;
            Assert.Equal("7", AscensionCheck(tabs, "Crystal total").Status);
        }

        [Theory]
        [InlineData("047d71e3e928d454bbd168497ee7c17f")]
        [InlineData("7219f5c11d9172545ba3f2db23d7b236")]
        public void AscensionAcceptsEitherDeskariDefeatAndChecksTheCalendarDefault(string id)
        {
            var (player, _) = Guide(id);
            player.Chapter = 6;
            player.GameTime = System.TimeSpan.FromDays(245);
            var tabs = Story(player);
            Assert.Equal(GameDataCheckState.Complete, AscensionCheck(tabs, "Deskari defeated").State);
            Assert.Contains("17 April", AscensionCheck(tabs, "15–21 Gozran (April)").Detail);
        }

        [Fact]
        public void AscensionStopsSuggestingPastChoicesAndUsesTheRecordedOutcome()
        {
            var (player, _) = Guide("07ad18ffb08145b69522f8eee0230857");
            player.Chapter = 6;
            var tip = Assert.Single(Story(player).Pages[0].Properties.OfType<IGameDataRecommendation>());
            Assert.Equal("Ascension recorded", tip.Title);
            Assert.Contains("Areelu and your companions", tip.Detail);
        }

        [Fact]
        public void CompanionChoicesFollowTheActAndDisappearAfterTheConversation()
        {
            var (player, tabs) = Guide("e49702f590611644580f09c8f9ef0e5b", "8541453b31379964e834cf2309444388",
                "af394a43ba7c1314bb31aea74a5e4c0e", "efb130b8a22c9534ca40a1e41ef8e931",
                "14650554734f4adc81af61e442fd628b", "33c4c2f66f2461e4993df21566252079");
            foreach (int chapter in new[] { 5, 4, 3 }) {
                player.Chapter = chapter;
                Assert.All(tabs.Pages.Skip(1), page => Assert.Contains(Dialogue(page).SelectMany(c => c.Items), i => i.State == GameDataCheckState.Complete));
            }
            Assert.Contains(Assert.Single(Dialogue(tabs.Pages[1])).Items, i => i.State == GameDataCheckState.Failed);
            player.GetAccessor().UnderlyingObject["m_Dialog"]["ShownDialogs"] = new JArray("1502f9e852ead9448885301deca676e1");
            Assert.Empty(Dialogue(tabs.Pages[1]));
        }

        [Fact]
        public void CounterCanOnlyBeChangedBeforeTheConfrontation()
        {
            const string jealousy = "4799a25da39295b43a6eefcd2cb2b4a7";
            var (player, tabs) = Guide(Arueshalae, Galfrey, "af394a43ba7c1314bb31aea74a5e4c0e", jealousy);
            player.GetAccessor().UnderlyingObject["m_UnlockableFlags"] = new JObject {
                ["$id"] = "777", ["m_UnlockedFlags"] = new JArray(new JObject { ["Key"] = "5db9ec615236f044083a5c6bd3292432", ["Value"] = 2 })
            };
            var fact = player.EtudesSystem.Facts.Items.Single(f => f.Blueprint == jealousy);
            fact.IsActive = false;
            IGameDataAction Change() => tabs.Pages[0].Properties.OfType<IGameDataRecommendation>().Single().Action;
            var suppress = Change();
            suppress.Invoke();
            Assert.Equal(1, player.UnlockableFlags.Items.Single().Value);
            Assert.False(suppress.IsEnabled);
            Change().Invoke();
            Assert.Equal(2, player.UnlockableFlags.Items.Single().Value);
            fact.IsActive = true;
            Assert.False(suppress.IsEnabled);
            Assert.Null(Change());
        }

        [Fact]
        public void GalfreyRequiresRefusalAndDrezenAndCanBeCancelledBeforeLoading()
        {
            const string scene = "2d770c435b524ef40a759f361a7c8dfb";
            var (player, _) = Guide(Galfrey, Arueshalae, "133842cc9812fc74f88a21e12ec2c6f8");
            player.Chapter = 5;
            var header = new HeaderModel(new ModelDataAccessor(new JObject(), new References()));
            var tabs = (IGameDataTabs)WotrRomanceGuide.Create(player, header: header).Properties.Single();
            IGameDataAction Action() => tabs.Pages.Single(p => p.Name == "Galfrey").Properties
                .OfType<IGameDataRecommendation>().SingleOrDefault(r => r.Action != null)?.Action;
            Assert.Null(Action());
            player.GetAccessor().UnderlyingObject["m_Dialog"]["ShownCues"] = new JArray("f4acc1a428ffbee42965a6f13fe270ac");
            Assert.Null(Action());
            header.Area = "2570015799edf594daf2f076f2f975d8";
            var queue = Action();
            queue.Invoke();
            Assert.False(queue.IsEnabled);
            queue.Invoke();
            var fact = Assert.Single(player.EtudesSystem.Facts.Items, f => f.Blueprint == scene);
            Assert.False(fact.IsActive);
            Assert.Equal("5", (string)fact.GetAccessor().UnderlyingObject["SourceFact"]["$ref"]);
            Action().Invoke();
            Assert.Equal(3, player.EtudesSystem.Facts.Items.Count);
            Assert.Equal(3, player.EtudesSystem.EtudesData.Count);
            Assert.True(queue.IsEnabled);
        }

        [Fact]
        public void OnlyPlayingRoutesHavePagesAndCamelliaUsesStart()
        {
            var (player, tabs) = Guide(Arueshalae, Galfrey, "e49702f590611644580f09c8f9ef0e5b",
                "8541453b31379964e834cf2309444388", "af394a43ba7c1314bb31aea74a5e4c0e", "efb130b8a22c9534ca40a1e41ef8e931",
                "14650554734f4adc81af61e442fd628b", "33c4c2f66f2461e4993df21566252079");
            Assert.Equal(9, tabs.Pages.Count);
            player.EtudesSystem.EtudesData.First().Value = EtudeStates.Completed;
            player.EtudesSystem.Facts.Items.Single(x => x.Blueprint == Galfrey).IsActive = false;
            var pages = tabs.Pages;
            Assert.Equal(8, pages[0].Properties.OfType<IGameDataChecklist>().Single().Items.Count);
            Assert.DoesNotContain(pages, p => p.Name == "Galfrey" || p.Name == "Arueshalae");
            Assert.Contains(pages, p => p.Name == "Camellia");
        }

        [Fact]
        public void WarningRepairOnlyRemovesMistakeAndRefreshesStatus()
        {
            var (player, tabs) = Guide(Parent, Arueshalae, Mistake, Galfrey);
            var pages = tabs.Pages;
            Assert.Equal(new[] { "Overview", "Arueshalae", "Galfrey" }, pages.Select(p => p.Name));
            Assert.Contains(Tips(pages[2]), tip => tip.Detail.Contains("Arueshalae"));
            Assert.Contains(Tips(pages[1]), tip => tip.Detail.Contains("will end this romance"));
            var action = pages[1].Properties.OfType<IGameDataRecommendation>().Single().Action;
            Assert.True(action.IsEnabled);
            action.Invoke();
            Assert.False(action.IsEnabled);
            action.Invoke();
            Assert.Equal(new[] { Parent, Arueshalae, Galfrey }, player.EtudesSystem.EtudesData.Select(e => e.Key));
            Assert.Equal(new[] { Parent, Arueshalae, Galfrey }, player.EtudesSystem.Facts.Items.Select(f => f.Blueprint));
            Assert.Equal("Active", tabs.Pages[1].Properties.OfType<IGameDataChecklist>().First().Items.Single().Status);
        }

        private static IGameDataRecommendation[] Tips(IGameDataObject page) => page.Properties.OfType<IGameDataObject>()
            .Where(p => p.IsCollapsable).SelectMany(p => p.Properties).OfType<IGameDataRecommendation>().ToArray();

        [Fact]
        public void FinishedRomanceOverridesOldWarning()
        {
            var (_, tabs) = Guide(Parent, Arueshalae, Mistake, "e81129bb979b3dd47bf9459ee03663d8");
            var page = tabs.Pages[1];
            Assert.Equal("True ending", page.Properties.OfType<IGameDataChecklist>().First().Items.Single().Status);
            Assert.Empty(Tips(page));
            Assert.Empty(page.Properties.OfType<IGameDataRecommendation>());
        }

        [Fact]
        public void DreamHistorySuppressesStaleActionAndOldAdvice()
        {
            var (player, tabs) = Guide(Parent, Arueshalae, Mistake);
            var action = tabs.Pages[1].Properties.OfType<IGameDataRecommendation>().Single().Action;
            player.Chapter = 4;
            player.GetAccessor().UnderlyingObject["m_Dialog"]["SelectedAnswers"] = new JArray("5a4409293595ba6469d479694d9c61e0");
            Assert.False(action.IsEnabled);
            action.Invoke();
            Assert.Contains(player.EtudesSystem.EtudesData, e => e.Key == Mistake);
            Assert.DoesNotContain(Tips(tabs.Pages[1]), tip => tip.Title.StartsWith("Chapter 4"));
        }

        [Fact]
        public void GalfreyUsesDialogueHistoryAndLexiconState()
        {
            var (player, tabs) = Guide(Galfrey, "6507504aed4f4ee47955799dee561b19");
            Assert.DoesNotContain(Tips(tabs.Pages[1]), t => t.Detail.Contains("bluff"));
            Assert.Contains(Tips(tabs.Pages[1]), t => t.Detail.Contains("farewell letter"));
            player.Chapter = 5;
            player.GetAccessor().UnderlyingObject["m_Dialog"]["ShownCues"] = new JArray("23e9fde5f0600e84d99bf44267fced13");
            Assert.Contains("Threshold", Assert.Single(Tips(tabs.Pages[1])).Title);
        }

        private static IGameDataChecklist[] Dialogue(IGameDataObject page) => page.Properties.OfType<IGameDataObject>()
            .Where(p => p.IsCollapsable && p.Name.StartsWith("Act ")).SelectMany(p => p.Properties).OfType<IGameDataChecklist>().ToArray();

        [Fact]
        public void CurrentActUsesShownDialogsAndSelectedAnswers()
        {
            var (player, tabs) = Guide(Parent, Arueshalae);
            var prison = Dialogue(tabs.Pages[1]).Single(x => x.Title.Contains("prison"));
            Assert.Contains(prison.Items, x => x.State == GameDataCheckState.Complete);
            Assert.Contains(prison.Items, x => x.State == GameDataCheckState.Failed);
            Assert.DoesNotContain(Dialogue(tabs.Pages[1]), x => x.Title.Contains("Dream"));
            var dialog = player.GetAccessor().UnderlyingObject["m_Dialog"];
            dialog["ShownDialogs"] = new JArray("236c03b731a071d4da064274f04c1260", "123e0c349c93a874e9d6fb057f071bc8", "4d812cb00e7ad794d907273f8db54b1e");
            var companion = Assert.Single(Dialogue(tabs.Pages[1]));
            Assert.Equal(3, companion.Items.Count);
            dialog["SelectedAnswers"] = new JArray("b4b37a1b45240cf4c9ac52eade66c35a");
            Assert.Empty(Dialogue(tabs.Pages[1]));
        }

        [Fact]
        public void DreamMistakeDependsOnPriorWarningAndRefreshesAfterRepair()
        {
            var (player, tabs) = Guide(Parent, Arueshalae, Mistake);
            player.Chapter = 4;
            var page = tabs.Pages[1];
            Assert.Contains(Dialogue(page).SelectMany(l => l.Items), row =>
                row.State == GameDataCheckState.Failed && row.Detail == "A mistake is already recorded.");
            page.Properties.OfType<IGameDataRecommendation>().Single().Action.Invoke();
            Assert.Contains(Dialogue(tabs.Pages[1]).SelectMany(l => l.Items), row => row.State == GameDataCheckState.Warning);
            player.GetAccessor().UnderlyingObject["m_Dialog"]["SelectedAnswers"] = new JArray("5a4409293595ba6469d479694d9c61e0");
            Assert.DoesNotContain(Dialogue(tabs.Pages[1]), l => l.Title.Contains("invitation"));
        }

        [Theory]
        [InlineData("3a82aba4de71b89458ac82949ed957c4", GameDataCheckState.Complete)]
        [InlineData("d3b47e973d65c6c46af1cce815d1f6ce", GameDataCheckState.Failed)]
        public void GalfreyFriendshipDependsOnPlayingMythicPath(string path, GameDataCheckState expected)
        {
            var (player, tabs) = Guide(Galfrey, path);
            player.Chapter = 5;
            var choices = Dialogue(tabs.Pages[1]);
            var row = choices.SelectMany(l => l.Items).Single(i => i.Detail?.Contains("Gold Dragon") == true);
            Assert.Equal(expected, row.State);
            Assert.Equal(expected == GameDataCheckState.Complete, choices.Any(l => l.Title.Contains("Invitation")));
            player.Chapter = 6;
            var threshold = Assert.Single(Dialogue(tabs.Pages[1]));
            Assert.Contains(threshold.Items, i => i.State == GameDataCheckState.Failed);
            Assert.Contains(threshold.Items, i => i.State == GameDataCheckState.Complete);
        }

        [Fact]
        public void JealousyListsOnlyActiveCompanionsAndDisappearsAfterScene()
        {
            var (player, tabs) = Guide(Galfrey, Arueshalae, "af394a43ba7c1314bb31aea74a5e4c0e");
            player.Chapter = 5;
            var choices = Assert.Single(Dialogue(tabs.Pages.Single(p => p.Name == "Lann")), c => c.Title.Contains("companions ask"));
            Assert.Equal(4, choices.Items.Count);
            Assert.Single(choices.Items, i => i.State == GameDataCheckState.Complete);
            player.GetAccessor().UnderlyingObject["m_Dialog"]["ShownDialogs"] = new JArray("9ce7c9655f7d1e848a25f7eadaa9b48b");
            Assert.DoesNotContain(Dialogue(tabs.Pages.Single(p => p.Name == "Lann")), c => c.Title.Contains("companions ask"));
        }

        [Fact]
        public void DuplicateMistakesAreNeverAutomaticallyRemoved()
        {
            var (_, tabs) = Guide(Parent, Arueshalae, Mistake, Mistake);
            Assert.Empty(tabs.Pages[1].Properties.OfType<IGameDataRecommendation>());
        }
    }
}
