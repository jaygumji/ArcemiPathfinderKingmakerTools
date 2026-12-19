using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Arcemi.Models.PathfinderWotr
{
    // World/Dialogs in the July 2025 GOG blueprints.zip. Answer IDs track history, text keys include shared strings.
    internal static class WotrRomanceAnswers
    {
        internal sealed record Answer(string Id, string TextKey, string Summary);
        internal static readonly Dictionary<(string Scene, int Number), Answer> Entries = new() {
            [("BalconyAwaits", 17)] = new("d2d65ec503c16624d93e61c65bc7daf3", "cb9b2140-1e70-4624-852f-3696c394687b", "Accept her terms for now."),
            [("BalconyAwaits", 29)] = new("f3cd608cb0ec16c4fa72e47934924d91", "21ab48b4-b2de-4c1d-8f01-f9ad54df0db8", "Drink the wine."),
            [("BalconyAwaits", 16)] = new("f34f968c3012c614e8b941d1828dba36", "5f73454e-2790-4d10-bfd8-d551da6129cf", "Reject her terms."),
            [("BalconyAwaits", 30)] = new("78bbb464fd0474d46af81a008a575114", "0d3d2624-27de-4b53-a1f0-b7d7dbb4b769", "Decline her invitation."),
            [("WhatsThisAbout", 25)] = new("879120fe092bd0f4dafbd1524eb44d4d", "69b51352-660a-4316-b76f-63c42e1fae05", "Keep the surprise."),
            [("WhatsThisAbout", 24)] = new("9b271d12b98d33640ad48b57f7d7b60a", "7ba868aa-87f2-46ce-a335-fb2d981e0145", "End the relationship."),
            [("ImNotNormal", 45)] = new("69ee52b7a71e0a64f9c5a5610ba7c2b3", "1279da2e-e627-49a9-9d36-7233dbe17475", "Tell her you love her."),
            [("ImNotNormal", 7)] = new("2ced3f9ac68ab4644a8ec404422d0dbf", "2e75e72c-9d87-4895-af86-48686fd3586b", "Confirm you want to separate."),
            [("ImNotNormal", 9)] = new("023c8263005364841bd3fc8542643ee5", "12dd8409-42e5-480e-8b43-f3d3242847c0", "Ask her to leave."),
            [("ImNotNormal", 16)] = new("6e5c5348396b35547be2f13fc2859e3d", "202eeda4-c2a3-4cc6-b505-27b570606c5b", "Say you have nothing to say."),
            [("ImNotNormal", 21)] = new("63ce13ac13a5ddc43b483096f490d34a", "3dc9876a-a452-46c1-aaba-68b77055b6ed", "Make up but leave."),
            [("TempleAwaits", 11)] = new("0aa966b3d4bf7a24783ba94cdf4c5e4f", "9008fe61-fbf8-4180-adb9-12b4f164d4f4", "Accept the bottle."),
            [("TempleAwaits", 12)] = new("57e1f843fee947e4e8630821cbce211e", "cf87ca3b-5cbc-409e-92f5-f72fd6137eb2", "Decline for today."),
            [("TempleSexWhy", 54)] = new("2ef8b8ef0e20672498a4074da814f206", "20a4b28c-4ec7-4900-aba6-d9a8104d3654", "Embrace her and offer help."),
            [("TempleSexWhy", 42)] = new("8c69cd275086fab4c90f63dcc5c5b6bd", "867ab364-89fe-4ab4-88fe-0fd5f618ff00", "Agree to wait."),
            [("TempleSexWhy", 17)] = new("340a7d89159ba9148975d26c69227761", "8bfa4137-9652-447a-95b8-2779dbeef2a9", "Reject her."),
            [("Event1_MillionRedRoses", 6)] = new("7e6e8cbdd96bca84b94f78c1267525ca", "656dfea5-5d22-4b78-acf1-a0196dd18294", "Smile."),
            [("Event1_MillionRedRoses", 16)] = new("669967b7b6497ef47ac1ce1129c33f50", "39d8eaab-5a18-4a95-b50a-b47e52d28d5f", "Welcome his courtship."),
            [("Event1_MillionRedRoses", 1)] = new("f01268e0a12942de9aba2b5de336f653", "3e2ab2d5-cf3e-4c3b-840f-693eadaf66ce", "Reject him."),
            [("Event1_MillionRedRoses", 9)] = new("c662e9e6b772e1e4c98089b38fdfabfe", "4dc0bb8a-ae55-4304-97ba-efbadc76ba66", "Remove the roses."),
            [("Event1_MillionRedRoses", 18)] = new("66bcfa3426c738c49a3baf746e2c1f87", "913731af-28d9-44b7-a946-c29ca58217ad", "Dismiss the idea of courtship."),
            [("Event2_LetsHide", 20)] = new("c50ac00a3672db94da3e4d11a46a1fed", "8c008ce4-142f-44cf-9054-e3f59d136eb8", "Admit you care."),
            [("Event2_LetsHide", 28)] = new("9dc73164501b10e4fa5c8c4cbfcd0344", "7f7b35b9-668a-49e2-af66-0b21996b5c56", "Show your concern."),
            [("Event2_LetsHide", 13)] = new("dedf0248c76dc3e429bacea5215be595", "f56165ee-84df-4c4a-8ea7-0934b7db702c", "Kiss him."),
            [("Event3_TeachMeHowToBreathe", 11)] = new("19964cb4bb2e6bb40964a51aa0f031bb", "f150e633-4f29-4728-afcf-3b1047999a26", "Mention his fear of being alone."),
            [("Event3_TeachMeHowToBreathe", 12)] = new("3c5d719658d463941840c3f413de78f1", "48a2e5e9-4fe4-4b56-9477-a1889ce93d88", "Recall Chivarro."),
            [("Event3_TeachMeHowToBreathe", 13)] = new("cae03b3c6217d7c43988197029f3aac1", "8fe452e6-bcb1-4785-8fcc-63e6acc5a876", "Recall the dream."),
            [("Event3_TeachMeHowToBreathe", 14)] = new("5d36e35fb3b36be4f989c0010b0c45c6", "d1f41dfa-e648-4ad0-8b72-42bfa348a9bd", "Mention his note."),
            [("Event3_TeachMeHowToBreathe", 32)] = new("fcde6d2ce07351844a1e1daa9bf5f6f9", "5825aa8e-23fb-422f-b5a8-6b68cda7a022", "Recall his concern."),
            [("Event3_TeachMeHowToBreathe", 55)] = new("9202fc9545339f44292a8640662ff386", "3f60913b-ada3-4ef1-85ce-e04dc0df049e", "Finish talking."),
            [("Event3_TeachMeHowToBreathe", 6)] = new("7ff2d19e56314554dbb08d8dc5b0857d", "0b01a32e-d8ad-4cf1-8076-fb1d9649074c", "Dismiss his worries."),
            [("Event3_TeachMeHowToBreathe", 7)] = new("60f80e45d2a3a5a4db2e24b708e0d5f7", "c7a40027-48be-4577-808a-6b0ba76214e3", "Reassure him about your future."),
            [("LannWantsTraining_KTC", 5)] = new("ca9a9d60c0819cf4eb459b09ffc0db2e", "8117acae-85fa-42a4-845b-83c09c2ef3fa", "Agree to train."),
            [("LannWantsTraining_KTC", 6)] = new("3fc0228df127d8d4dbe5f2ddc2759db8", "f99e3fbb-7ebf-418c-ac7d-799905122914", "Refuse to train."),
            [("LannSparring", 10)] = new("1805d2370311d1947b296f56e1e89c6c", "219cfa6c-322e-41c2-8474-27eea25ac60b", "Take the hit and yield."),
            [("LannSparring", 12)] = new("59012b79512e2ef4bab80fef95275d33", "979823f8-88bf-4e9f-abba-8d327011eda6", "Admit defeat and yield."),
            [("LannSparring", 9)] = new("bf27d4eaaabe2bd46973444a202bbadf", "75ba73da-9276-4759-89ee-88d37d28cda2", "Prepare to strike."),
            [("LannSparring", 11)] = new("2c44863f65ad8e44db41541cb2b7e22e", "23ff2605-4772-4b76-a44d-e76a8244defa", "Refuse to back down."),
            [("LannVasted", 11)] = new("33dd8244dc4911944a613962d5159c6f", "b5d5c8fc-2c6c-4ccb-a808-7aa3a2bdc11d", "Suggest going inside."),
            [("LannVasted", 12)] = new("93f9cb55cfb3b7940b8affa694ef004a", "be645559-4571-471a-bdb5-b3f95abf6d88", "Call him useless."),
            [("LannAndDateKTC", 4)] = new("d06f934270a071a4cad3719c2c84ab56", "9331c5a3-89a9-40f8-bd73-49976ce66b3c", "Accept the invitation."),
            [("LannAndDateKTC", 5)] = new("2fa0b42640111854483cb3fc0436cff2", "e5407a7a-e117-4ac2-be96-7d529f50f677", "Refuse."),
            [("DateWithLann", 14)] = new("b3278b33262a33e44b28a92140fb3303", "8008491d-25e6-4c05-b8e1-d6e1780c5a8b", "Express confidence in him."),
            [("DateWithLann", 21)] = new("4e76c14efd4974442b2018527f3a5fc0", "8c844955-dcb0-44fa-beee-b6b77c3ea6f4", "Offer to try one."),
            [("DateWithLann", 6)] = new("e09be0ae3c06b5b49907eccf9ca62123", "ae3242d7-1b55-44a9-bb17-9827080321e5", "Dismiss his plans."),
            [("DateWithLann", 31)] = new("d47023b192f210245973d4bd453a78d3", "243f95e7-5988-49a1-9127-290130473744", "Decline his offer."),
            [("DateWithLann", 32)] = new("65c05fb99cc35ed418e3064200801fde", "f98f4fb4-7e59-4cbd-ba05-3d1dced85573", "Express reservations."),
            [("DateWithLann", 36)] = new("514460583f24d8d4b857daf4b4a762d0", "ae84ec8e-c132-4907-ad67-776f1e8017e0", "Mock the date."),
            [("LannMyLove", 11)] = new("c7e72be501801b140b4e1a4fa4f09126", "6b2c9819-6354-493d-9446-787c1e1ad5fc", "Propose marriage."),
            [("LannMyLove", 7)] = new("db85a09c595aeef4baeaca509c4dd26f", "653c8829-fe8e-49bc-aea0-ae1c9acb5555", "Declare your love."),
            [("LannMyLove", 9)] = new("3378b05c418fa054690085535bda961a", "51a15b71-c543-4fa4-80ca-29e4b056d66d", "Reject him."),
            [("LannMyLove", 14)] = new("ba42dadcf014bf9439a2002f4c59345a", "37719add-1f59-4fb4-8a2c-13061a995f6c", "Only want a physical relationship."),
            [("ArsinoeWedding", 7)] = new("6baf0a7f25bc08b4db465a38365877e8", "828352dc-ea59-455e-a12f-e76747bb478d", "Say yes."),
            [("ArsinoeWedding", 8)] = new("3f48270a18649bf4faaabcacd2edebb1", "ca90be6c-366f-4978-ac25-0eaf39d02c20", "Say no."),
            [("Eskiz_KTC", 3)] = new("65c52b0fa4e153741b874369024424e5", "c294cb83-6871-4cb0-9cbb-43402500dd0e", "Go with him."),
            [("Eskiz_KTC", 13)] = new("3e4d6e4d751b76a4eab181d141b57176", "5b2760a5-ae4a-4090-bc01-936233210989", "Reject the idea of a relationship."),
            [("Eskiz", 6)] = new("c6ac29102aa9eac4caa3b0e56a7a015a", "eae9ab14-bf52-493f-92b9-1bf15ca6f880", "Ask about his confession."),
            [("Eskiz", 8)] = new("6ce13688874636346ba618fd29eed565", "6c984d9e-a6c8-4851-a8f8-5184f5e63f35", "Thank him."),
            [("Eskiz", 19)] = new("d2294607a82b5014d876a79aaf27dd27", "f74523b5-8467-4031-89d5-3aa942cee726", "Decline politely."),
            [("Eskiz", 20)] = new("45befcbc91d5be248bf41df0475dbf2f", "c40ec06e-3887-4163-9bac-b3b91708ca1c", "Dismiss his gesture."),
            [("Sosiel_Romance_Etyud", 10)] = new("00fcaa8d6da8829499552f21138bc774", "43d5a5ba-501c-4b79-a012-83abeb4cf1b7", "Admire his work."),
            [("Sosiel_Romance_Etyud", 27)] = new("27d1ac7acb224dd43a8c216eef9dde80", "eacc05ac-d40d-4259-aa04-8064bea64895", "Agree to be painted."),
            [("Sosiel_Romance_Etyud", 28)] = new("a57f33e8b6eff7a439507b7aa4f82863", "518db20a-de18-472f-b031-39e6a9fa24b5", "Say you have had enough."),
            [("KTC_Portrait_Invitation", 5)] = new("2b9b876ef3f32a84fad10eb54744041c", "0f3b29fd-0fc4-4dc2-b88b-bbf1190682fa", "Accept the invitation."),
            [("Portrait", 41)] = new("87e84f8f73ace4c44acaf4803a90feb2", "5174e977-fd5a-4ce4-af55-b62033a2973c", "Kiss Sosiel and propose marriage."),
            [("Portrait", 43)] = new("eb8d76e82d5411a4c971033a69fdf4f4", "421c0f2e-f59f-4bea-a387-ac5d38d04e0d", "Suggest waiting until after victory."),
            [("Portrait", 74)] = new("74237a99b1c12ac41b2901471c36772d", "91ade986-2768-47a2-a69e-425262034b12", "Choose marriage."),
            [("KTC_DatingMonster", 19)] = new("3077ebf2368db444482a8ee12e70172a", "d5c0ef69-5901-4957-bf17-d3dd08ca5081", "Ask for a final kiss."),
            [("KTC_DatingMonster", 22)] = new("2cd9e8b908ce0d240a791da93a8a46ad", "81ea3c0b-75b3-40a6-9059-6386fc02a270", "Let him go."),
            [("KTC_DatingMonster", 33)] = new("354bf0ed441be744e87cad25f7f37144", "1f3f7d92-c1bf-46be-8e06-26764e379d33", "Allow him to stay."),
            [("Ulbrig_GardenGods_First", 12)] = new("b1b9e5e8c4174f05bd6bbcc8db27aff1", "6f9f4d33-9a75-4cbd-ae67-7306db0cbf1b", "Sit with Ulbrig."),
            [("Ulbrig_GardenGods_Second", 3)] = new("bc2bd4f369054a4597cdad8debc58122", "d77559f4-713f-494b-816f-6fc2b71d25c5", "Kiss him."),
            [("Ulbrig_GardenGods_Second", 7)] = new("b3197b52807743fe8f5ae2b8e072992a", "053c7401-2661-4fb2-8ba1-ea0fe57239b1", "Reject the relationship."),
            [("Nexus_UlbrigFly", 4)] = new("6f1ea88e8b7443d6ac2c4ffa4b452e87", "b8a2bb60-c037-434b-8cab-b36215068ee5", "Agree to go."),
            [("KTC_UlbrigCallsToGarden", 3)] = new("2e5ca572115d439bb7f2d609b33f1726", "ecb541d0-2836-4955-add4-1b09c0d11d4d", "Make time for him."),
            [("Ulbrig_GardenGods_Final", 4)] = new("95b9bdf1b72c487fb74940d7a91f3dfa", "97ca859e-00af-47c7-8cda-2f493bdef108", "Embrace him."),
            [("Ulbrig_GardenGods_Final", 14)] = new("9910ed7face747e59e30bd15955ebb87", "6c444cf9-8b5d-4eaa-8724-afab7daae341", "Accept the wedding."),
            [("Ulbrig_GardenGods_Final", 15)] = new("5f922d856c05400cab1f8b0ca3fd94a1", "2cb3b151-cc6c-4a73-9cff-62a01f693cea", "Decline the ceremony."),
            [("Ulbrig_GardenGods_Final", 16)] = new("6c754b199011443697c06567bea01156", "e5093615-2826-45ab-9a63-bb63726561ec", "Postpone the decision."),
            [("CantUnderstand", 38)] = new("3899edf352028544596b60dc50f46e5b", "cd489870-6d69-44cc-a651-83be26e29e1d", "Let her keep the knife."),
            [("CantUnderstand", 37)] = new("a0983cab14bdaeb4d95bcbd2c950fddd", "82a2650c-88e2-4652-a969-f02de45b9c20", "Offer compensation."),
            [("CantUnderstand", 23)] = new("b8f56873a53f14a44aa5bbd9d355dc1a", "ec78248d-f55c-427a-b6b8-41a9ea525186", "Call her a savage."),
            [("KTC_TroublesInTheTavern", 7)] = new("ecc29b2d3e133264ebac828af782aaf7", "39fdf783-f58a-4872-a5eb-c2848d0fc106", "Handle it personally."),
            [("KTC_TroublesInTheTavern", 5)] = new("03f481b4c94551c4e950a1df2c80ff4f", "330fe297-73c9-4e1a-b120-a232e60c3fd2", "Order lashes."),
            [("KTC_TroublesInTheTavern", 6)] = new("1ebfe730a2110b744a8fc4a42679753a", "4856a2e2-c6a6-4b13-b8e4-b1cd1e378514", "Delegate the matter."),
            [("HavocInTheTavern", 37)] = new("244c6ddabbead0c439d837a4de47b6f9", "c0f91e3f-e4e7-48a4-b21a-a3f10017a594", "Tell her to follow you."),
            [("TooMuchStress", 81)] = new("1834df72947d5d84881c682b499f4601", "e35a0291-08e4-4b42-b7f9-394b7466d7c4", "Comfort her."),
            [("TooMuchStress", 15)] = new("e84b74fa97ee57442bc5dadb50fc989c", "2946674b-f0d7-4e50-b1c6-ff4e0a8d23d5", "Refuse to help."),
            [("TooMuchStress", 25)] = new("a08b99531344a98469a051d317186158", "92d68ad4-311e-4dab-8b83-434e0f7e64f6", "Say you cannot continue."),
            [("TooMuchStress", 35)] = new("c7655990bfcad7f438ac927c5208809b", "9e75c0b5-fdb1-4f7f-9653-71110252480d", "Draw your weapon."),
            [("TooMuchStress", 49)] = new("609219575ae6f8742ad36e5d300c7c25", "c54cf107-9c1c-4aaf-bb65-a3b3f536ba3c", "Ask if she is done."),
            [("TooMuchStress", 59)] = new("d64116ad8db72954f97a02c63bb9879d", "bfaa2dc9-e79c-43a6-9c20-0251c695ebc0", "Call her a leashed beast."),
            [("TooMuchStress", 71)] = new("7ac25b4b7972c1c40ab24f044e6e8b10", "1f7a70d4-4791-45f4-96d0-c76e3f7d266b", "Insult her appearance."),
            [("ThatIsFinal", 24)] = new("0c6c5aa55b481a94e98ca8b518a696d9", "46b69e2b-5d54-4abb-99b6-472860786f82", "Accept the poison."),
            [("ThatIsFinal", 25)] = new("0e6aa510c309eff498bbf2930de2b036", "02db0321-6ed3-4bdb-afe1-114360e64a74", "Refuse the poison."),
            [("ThatIsFinal", 55)] = new("e3f0e242a99622c46a43fd6529d44a41", "80c10cd6-b6f4-4ee9-b341-cd889e0b7e64", "Ask if she will change."),
            [("After_Wintersun", 14)] = new("7b171e8ccd3df024389e42aae39b04fc", "e13d9b9b-b2fe-45af-86a6-0cdae71b6c33", "Reassure her by touching her hand."),
            [("After_Wintersun", 15)] = new("9e47810e9e8cca04da2f976e1517d557", "2fe67e89-53e3-45e1-8ff0-61bb54db408f", "Invite her to your tent."),
            [("After_Wintersun", 26)] = new("855a1f755b01cfa4686696be695f4867", "2fe67e89-53e3-45e1-8ff0-61bb54db408f", "Invite her to your tent again."),
            [("After_Wintersun", 32)] = new("0efecace8a5bb044292e3f6cf57255d4", "b2d5ccec-5df2-4d36-a56f-3f8794dcde2b", "Encourage her to spend time with friends."),
            [("After_Lab", 28)] = new("0aea31a0b51e230438e723a3369266d2", "27814190-789d-405d-9f9e-ac8a898599ec", "Encourage her to live among mortals."),
            [("Arueshalae_Jailed", 13)] = new("04531f7f5ebff6e41a2e6fc0f3eea0ff", "f94892b9-a685-4e7b-bf58-8290e7b7d844", "Ask her to tell you what is wrong."),
            [("Arueshalae_Jailed", 14)] = new("1de496ae5a765e044a12fa91ae11abcf", "00453369-6828-494d-9bc3-cefad23212aa", "Leave her alone without asking more."),
            [("Arueshalae_Jailed", 29)] = new("ab1a1e90585557f498db95ee0fcaee10", "63f02912-2659-4042-8f1a-6271eecef67d", "Tell her you understand and are not angry."),
            [("Arueshalae_Jailed", 32)] = new("e8c2a6b9719aea445800b636a16a78f4", "cc4aeb6d-dd63-4ffb-b993-bf54af7e3e16", "Ask her to come out of the cell."),
            [("Arueshalae_Jailed", 54)] = new("fd5df8d65288741418dbd834aae89605", "b99c731b-1488-469e-a998-9758059b2146", "Agree she should stay locked up."),
            [("Arueshalae_Jailed", 57)] = new("f78d89e30d1929d42b01be7d4c3c592c", "3338dcbe-6680-476d-b9fb-c0e0582e6109", "Suggest satisfying some of her desires."),
            [("Arueshalae_Jailed", 61)] = new("aad84a5ab8e126e4babe1e2fa5f5d7c0", "c7e7ad69-70ec-4334-a9a6-dfc70baa7029", "Question whether she needs to control her desires."),
            [("Arueshalae_Jailed", 65)] = new("960f6d821e0b856468db1cd4908f036d", "8537b81f-94d8-49ce-9f24-3d2f42e12103", "Explain that desires are not deeds."),
            [("Arueshalae_Jailed", 66)] = new("0ac5ab851ca32f54dac4832e492799c2", "d0bb6949-9f8f-4351-b898-0273e93f9e76", "Remind her that some desires are good."),
            [("Arueshalae_Jailed", 67)] = new("40d80e4e31fb5d24bb872f00a2c130b0", "7d1e1cc4-7eb8-4ace-a8e1-23617a94a137", "Encourage her to live among people."),
            [("Arueshalae_Jailed", 68)] = new("6c61cb9f8f82eb644a534128e0d73fca", "5474ca4e-55b2-4af9-9580-3b31d9e84320", "Offer to help her overcome her nature."),
            [("Arueshalae_Jailed", 69)] = new("4898d3ae474d3434792b1457ae1e44b8", "60050ecf-8d58-4622-9003-9e123928d692", "Agree she should stay in the cell."),
            [("Arueshalae", 237)] = new("110f4150cd4aeba469b20663a386d581", "a59bfb09-f5cc-4fc8-8b67-1800dfdcc445", "Raise your fear of growing too close."),
            [("Arueshalae", 240)] = new("b4b37a1b45240cf4c9ac52eade66c35a", "85ec81a2-b7f8-4421-90b8-db32fe012016", "Say you believe in her despite your fears."),
            [("Arueshalae", 241)] = new("7cdc65d66f8eea045a6021406739f10d", "2ed775f9-1e63-451f-8627-b69ff182933d", "Suggest remaining friends and comrades."),
            [("Beggar", 28)] = new("3b050fc8894357342971ba5dfc667ebc", "721bff74-de9a-42bc-9c08-320ab5bd5bf3", "Remind her how long it took her to understand."),
            [("KTC_Arusha", 6)] = new("8bfa8e3386d12e0458b84af219a35af8", "c7bcbf43-6aa5-4b68-a824-88a52a87d893", "Tell her she is wasting your time."),
            [("KTC_Arusha", 16)] = new("39c78b2a04f12e948af54f7860cceccc", "bea4888d-4df8-4175-b6ac-02d64a4c09e9", "Refuse to help with her dreams."),
            [("KTC_Arusha", 24)] = new("90ef4c55cea452047b2f5776773559e1", "48e2a9b1-0514-4119-82c1-39fd2599988f", "Suggest a kiss inside the dream."),
            [("KTC_Arusha", 26)] = new("5a4409293595ba6469d479694d9c61e0", "4a1f94ba-64df-4044-b28b-3a835d8d1c78", "Agree to help and enter the dream."),
            [("KTC_Arusha", 27)] = new("3dadfdb94aa2f014683423cd2e624fcd", "fe649d06-92a2-486b-8842-5b4716e7d2d5", "Tell her to ask someone else."),
            [("Nightmares", 5)] = new("ba6542cacb69ad7498484025fb0ad74c", "070d0b03-5f87-4806-ace0-46746e1ad483", "Promise to stand guard as she sleeps."),
            [("Nightmares", 6)] = new("86c0ddfdcc23a4a46b8d19400ca70e39", "e598e5a6-cbe5-42c2-870f-19ba85ac68fb", "Kiss her on the lips while she sleeps."),
            [("Nightmares", 41)] = new("2acade6ac2c20154b8bcb2e18b4e4a08", "6a835b54-26f8-4a26-9f03-fc62562e3f3e", "Offer friendship instead of love."),
            [("Nightmares", 50)] = new("531c7c934b2e11143993ea64c1bff746", "80957799-088c-445a-9e69-14f2c021f87a", "Declare that you love her."),
            [("BackToReality", 43)] = new("96b9d7fc65fe01b4c8f17457f49d8601", "3b21f1b2-50dd-4d93-a4bc-700fddbdfcba", "Promise to fight for a home together."),
            [("BackToReality", 44)] = new("eaea4928d44f19d42831c933e611891b", "94ce1fdc-eac8-4f72-ab72-677647cde353", "Tell her you want to be together even without a home."),
            [("BackToReality", 47)] = new("21db9ee847ebb294787e7e46fbd72128", "10f74e81-33f1-4992-97f7-fe48adb25776", "Speak of building a future together."),
            [("BackToReality", 41)] = new("6639609abc8b6ed468260c4e3b92e5c0", "85f03191-9184-45dc-9e10-740c01ce0d26", "Kiss Arueshalae."),
            [("BackToReality", 29)] = new("76ebb260c4831404992146ef3e3bdec3", "e4ed19a9-22ba-4c17-b59e-41539f7379d8", "Say that the war leaves no room for a future together."),
            [("BackToReality", 30)] = new("fcb533148e7e96b4abaea2653907396f", "d102de0a-d617-49c3-a53d-f96274dd9f44", "Say you lied."),
            [("BackToReality", 31)] = new("9f9d2fdf4a2ceaf44b39f0a703fc434b", "a522b8df-27a6-4a7e-95c1-2cd860191dbb", "Apologize without committing."),
            [("BackToReality", 32)] = new("f0866e6b8386b254d829253b5e0315f4", "33decd0f-fe3b-4a71-b14c-05ebbad68639", "Reaffirm your love."),
            [("BackFromDream", 5)] = new("5be38e2276e91184b9c5d1270f704bad", "d6bd0a52-fc4c-4630-901b-9510c601292a", "Take Arueshalae to your study."),
            [("GalfreyArrives", 70)] = new("3af835c5c876ef74bb022615c62f394d", "9a9747ee-8cf6-4716-8cc7-21307173d94f", "Agree to go with her."),
            [("GalfreyArrives", 71)] = new("c33e942b7b14bd24c8932467c34a662b", "b1818ac2-182c-4ad3-9aa7-ff53e66f5508", "Insist on attacking the Fane first."),
            [("FaneFinal", 78)] = new("87eb8693643f5ec439ba681fb0ebd3f4", "7b7fde6c-4495-400a-9bb0-86b7b7f88839", "Hand over half of the Lexicon."),
            [("FaneFinal", 80)] = new("46e2395ae2df0fb49ae9cebd9a37aa50", "84c4a209-b551-486f-a53d-f7f7f13626a2", "Claim the Lexicon is still in the laboratory."),
            [("StoryTeller_MainDialogue", 881)] = new("fb4d10c788c71ac478909584969b6d9a", "afec857c-3651-4f79-8237-c59c596f2555", "Ask the Storyteller to read Galfrey’s letter."),
            [("GalfreyAfter", 23)] = new("25357292142eb32479a4536c31156c8e", "112ce583-2c08-41e5-9c1f-e732f928a72f", "Insult her as a ruler."),
            [("GalfreyAfter", 62)] = new("01dfb36474f1d624b8a840700577f942", "78902a7c-27b0-4fa7-8800-9ff7a0736f0f", "Mention her letter from Drezen."),
            [("GalfreyAfter", 65)] = new("1ccf3a9a53c393b41a40e3654ef68c8f", "db2c520a-a437-40a8-9500-9278cbb45054", "Discuss what the Storyteller discovered."),
            [("Galfrey", 37)] = new("72f9dd7f7c311f24eb5cb6fd11493310", "03c8d936-c7dd-47c2-9825-27ef3e25402a", "Shake hands and accept friendship."),
            [("Galfrey", 40)] = new("3dbec8498c3db9b458fbb6e5984ff861", "addde304-4d7d-441d-85b2-903418629e28", "Say you thought your bond was deeper."),
            [("Galfrey", 47)] = new("8ad71b0e773882c43b33de827c01b043", "de585487-8864-4663-9c32-1d9dcfaff358", "Point out that she did not deny her feelings."),
            [("Galfrey", 48)] = new("951bcb47345a08f4fb22f6fd8ffa3de3", "af12e725-ef61-4cd2-8ba4-0162ccb62b1e", "Agree to be friends."),
            [("Galfrey", 57)] = new("4583d6111497aa9419cc2e9575e32521", "6ccba5dd-2893-49b0-86c1-3e2fbce68978", "Describe the feelings revealed by the Storyteller."),
            [("Galfrey", 61)] = new("66fc7e355262d3b4983da7d48cdbbe25", "5f2a05a4-b51e-4696-ac53-658db83f16dc", "Ask to spend time alone."),
            [("Galfrey", 63)] = new("39bd3b1e9fb6fef4c8e92674c02295df", "231b66d3-7de4-4e30-bff4-a69534732461", "Tell her you are free of other obligations."),
            [("GalfreyDrink", 18)] = new("507bc3bd31cb83b4ebdd7267d93891e5", "1985fe9b-282b-43b2-9232-526e8b76bc86", "Tell her you liked her at first sight."),
            [("GalfreyDrink", 19)] = new("f04d870497dacc54eab42d28a89c8772", "d8b4ba76-1cb3-49cc-bb97-8b45ffd532b9", "Say your first meeting meant nothing special."),
            [("GalfreyDrink", 58)] = new("a93f0566a89620642a7393e5a10c5ee3", "537c768a-2cd7-470b-8919-d77dc77be254", "Say you had no particular feelings."),
            [("GalfreyDrink", 63)] = new("7571825d2fea68f47ac2863881abf0a6", "a145da01-1e7b-43f4-8bed-573d35eac721", "Say you did not care."),
            [("GalfreyDrink", 69)] = new("8ef2e93b5f97be0418f54db792761b4e", "4b492f09-0d95-4913-b809-19bcada25961", "Agree that everyone is whispering about her."),
            [("GalfreyDrink", 21)] = new("2773f1d188b87ab42b8c3d772bb3b32c", "e4d2cbab-43b2-4643-bf57-ba62cc00db00", "Say meeting here was a bad idea."),
            [("GalfreyDrink", 29)] = new("68913d8a3ea28954aa6073f0392744e3", "034f489d-8d3e-4b5f-a8b3-9733954b14af", "Take her hand and suggest a stroll."),
            [("GalfreyDrink", 30)] = new("eb85ef422d1347e43a9868d41f35295f", "15ad2a3e-a126-45f9-a5b0-7189855dfbb5", "Thank her for the evening."),
            [("GalfreyDrink", 44)] = new("89ecd3457ffaa9648bb6b207b4a79663", "625e08b8-89d2-41b1-9412-7582cf9c2b51", "Kiss Galfrey."),
            [("GalfreyThreshold", 28)] = new("cb9c857f03259f8479d5c30142d06825", "8ca7227e-2bce-4d2a-88fd-5742e8aed4cf", "Declare your love and invite her into battle."),
            [("GalfreyThreshold", 29)] = new("4ace2fac51bcc084eb9ecf3d353178e6", "a4026a2a-f2cf-412e-8064-c34496b3fb65", "Tell her you cannot return her feelings."),
            [("Jealousy", 1)] = new("b856bd92824348dcb376b6077d01b4a9", "911847a7-e94e-49de-8b58-d400007315c5", "Choose Ulbrig."),
            [("Jealousy", 24)] = new("e2f8eca4d1413e94392d482057692c3b", "7697fb96-e45c-4e89-8cf4-aac0c4397822", "Choose Sosiel."),
            [("Jealousy", 25)] = new("a4c7d27ec3117114683fbec7c5b7b413", "941a64ef-e4b2-49ab-9e60-f025d11e8883", "Choose Wenduag."),
            [("Jealousy", 26)] = new("b18cf3ef54f5cff45a5553c8f158a65e", "2629847e-2250-40a5-b5db-5b553dfe511e", "Choose Lann."),
            [("Jealousy", 27)] = new("1953c294863805e48932c4d8a05429be", "e3b32a64-7783-476b-8937-25ca2780611a", "Choose Arueshalae."),
            [("Jealousy", 28)] = new("3f2350fc8f4b04f4f91e7415a2121fce", "cc86503b-b9c5-4922-ab55-1c11cfd5f1dc", "Choose Daeran."),
            [("Jealousy", 29)] = new("6ad9dce57025edc4f8ba38e9036739bc", "2070ec4e-3731-42ce-9747-d4cc372dfd46", "Choose Camellia."),
            [("Jealousy", 30)] = new("ff1b7853e56bc22439fb48fa199b5ca8", "9fb9d9af-6fd0-48b3-bf58-317ee5b2ba9e", "Decline everyone present."),
            [("Jealousy", 31)] = new("49d46039853452b46bcc17798e23c42f", "71484d03-e38f-4c95-95f9-0bc02aa937de", "Decline to choose a partner."),
        };

        internal static IReadOnlyDictionary<string, string> LoadText(string folder)
        {
            var result = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(folder)) {
                return result;
            }
            string path = Path.Combine(folder, "Wrath_Data", "StreamingAssets", "Localization", "enGB.json");
            if (!File.Exists(path)) {
                return result;
            }
            try {
                var wanted = Entries.Values.Select(answer => answer.TextKey).Concat(WotrStoryGuide.DialogueKeys)
                    .Concat(WotrCrusadeRelics.TextKeys).ToHashSet();
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.SequentialScan);
                using var stream = new StreamReader(file);
                using var reader = new JsonTextReader(stream) { DateParseHandling = DateParseHandling.None };
                while (reader.Read() && wanted.Count > 0) {
                    if (reader.TokenType == JsonToken.PropertyName && reader.Value is string key && wanted.Contains(key)
                        && reader.Read() && reader.Value is string text && !string.IsNullOrWhiteSpace(text)) {
                        result[key] = text;
                        wanted.Remove(key);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) {
                Logger.Current.Warning("Could not read all Wrath dialogue text. Using choice summaries where needed.", ex);
            }
            return result;
        }
    }
}
