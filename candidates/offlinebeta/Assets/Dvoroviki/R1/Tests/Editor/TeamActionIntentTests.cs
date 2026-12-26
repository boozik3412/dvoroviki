#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Dvoroviki.R1.Tests
{
    public sealed class TeamActionIntentTests
    {
        private const string ProfileA = "11111111-1111-4111-8111-111111111111";
        private const string ProfileB = "22222222-2222-4222-8222-222222222222";
        private const string First = "33333333-3333-4333-8333-333333333333";
        private const string Chosen = "44444444-4444-4444-8444-444444444444";
        private const string Command = "55555555-5555-4555-8555-555555555555";
        private static byte[] Schema(bool old = false)
        {
            string name = old ? "contract-v1.3-e02" : "contract-v1.3-e02-loadout02";
#if UNITY_EDITOR
            return UnityEngine.Resources.Load<UnityEngine.TextAsset>("R1Wire/" + name).bytes;
#else
            return File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "team-loadout-fixtures", name + ".json"));
#endif
        }
        private static WireCodec Codec() => new WireCodec(Schema());
        private static ProfileState Profile(params string[] equipped) => new ProfileState {
            profile_key = ProfileA, revision = 10, active_hero_id = First, meaningful_days = 7,
            heroes = new[] { new Hero { hero_id = First, archetype = "impulse", level = 6, stage = 1 },
                new Hero { hero_id = Chosen, archetype = "glyph", level = 1, stage = 1 } },
            inventory = new[] { "fixture.cosmetic.hat", "owned-but-not-equipped", "fixture.cosmetic.ribbon" }, equipped_item_ids = equipped
        };
        private static ProfileState Decode(ProfileState value) => Codec().Decode<ProfileState>(Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(value)));
        private static TeamHeroIntent Intent(long minimum = 10) => new TeamHeroIntent(ProfileA, Chosen, "glyph", minimum);

        [Test] public void FreshEquipmentIsCopiedExactlyWithoutInventoryInferenceOrAliases()
        {
            ProfileState fresh = Decode(Profile("fixture.cosmetic.ribbon", "fixture.cosmetic.hat"));
            Loadout command = Intent().PrepareLoadout(fresh, WireContractPin.Sha256, Command);
            Assert.That(command.equipped_item_ids, Is.EqualTo(new[] { "fixture.cosmetic.ribbon", "fixture.cosmetic.hat" }));
            Assert.That(command.hero_ids, Is.EqualTo(new[] { First, Chosen }));
            Assert.That(command.active_hero_id, Is.EqualTo(Chosen)); Assert.That(command.expected_revision, Is.EqualTo(10));
            fresh.equipped_item_ids[0] = "changed-after-read"; fresh.heroes[0].hero_id = "changed-after-read";
            Assert.That(command.equipped_item_ids[0], Is.EqualTo("fixture.cosmetic.ribbon")); Assert.That(command.hero_ids[0], Is.EqualTo(First));
            JObject encoded = JObject.Parse(Encoding.UTF8.GetString(Codec().Encode(command)));
            Assert.That(encoded["equipped_item_ids"]!.Values<string>(), Is.EqualTo(command.equipped_item_ids));
        }
        [Test] public void OnlyAuthoritativeEmptyIsAllowedMissingNullAndOldSchemaReject()
        {
            var empty = Decode(Profile());
            Assert.That(Intent().PrepareLoadout(empty, WireContractPin.Sha256, Command).equipped_item_ids, Is.Empty);
            JObject missing = JObject.FromObject(Profile()); missing.Remove("equipped_item_ids");
            Assert.Throws<InvalidDataException>(() => Codec().Decode<ProfileState>(Encoding.UTF8.GetBytes(missing.ToString(Formatting.None))));
            Assert.Throws<JsonSerializationException>(() => missing.ToObject<ProfileState>()); // Legacy cached ProfileState boundary.
            missing["equipped_item_ids"] = JValue.CreateNull();
            Assert.Throws<InvalidDataException>(() => Codec().Decode<ProfileState>(Encoding.UTF8.GetBytes(missing.ToString(Formatting.None))));
            var nullDto = Profile(); nullDto.equipped_item_ids = null!;
            Assert.Throws<InvalidDataException>(() => Intent().PrepareLoadout(nullDto, WireContractPin.Sha256, Command));
            Assert.Throws<InvalidDataException>(() => new WireCodec(Schema(true)));
        }
        [Test] public void StaleWrongProfileUnsupportedAndChangedHeroStopBeforeCommand()
        {
            var fresh = Decode(Profile());
            Assert.Throws<InvalidDataException>(() => Intent(11).PrepareLoadout(fresh, WireContractPin.Sha256, Command));
            Assert.Throws<InvalidDataException>(() => Intent().PrepareLoadout(fresh, "4ebeb96ee40dee7cc7ad711e58d6314f21bbb9255f620a4faebfea79703916e6", Command));
            fresh.profile_key = ProfileB;
            Assert.Throws<InvalidDataException>(() => Intent().PrepareLoadout(fresh, WireContractPin.Sha256, Command));
            fresh.profile_key = ProfileA; fresh.heroes = fresh.heroes.Take(1).ToArray();
            Assert.That(Intent().Inspect(fresh), Is.EqualTo(TeamSelectionState.HeroUnavailable));
            Assert.Throws<InvalidDataException>(() => Intent().PrepareLoadout(fresh, WireContractPin.Sha256, Command));
            fresh = Decode(Profile()); fresh.heroes[1].archetype = "bastion";
            Assert.Throws<InvalidDataException>(() => Intent().PrepareLoadout(fresh, WireContractPin.Sha256, Command));
            fresh = Decode(Profile()); fresh.active_hero_id = Chosen;
            Assert.That(Intent().Inspect(fresh), Is.EqualTo(TeamSelectionState.AlreadyActive));
            Assert.Throws<InvalidDataException>(() => Intent().PrepareLoadout(fresh, WireContractPin.Sha256, Command));
        }
        [Test] public void LoadoutReplyMustPreserveEquipmentOriginalHeroAndNewRevision()
        {
            var fresh = Decode(Profile("fixture.cosmetic.ribbon", "fixture.cosmetic.hat")); var intent = Intent();
            Loadout command = intent.PrepareLoadout(fresh, WireContractPin.Sha256, Command);
            var actual = Decode(Profile("fixture.cosmetic.ribbon", "fixture.cosmetic.hat")); actual.revision = 11; actual.active_hero_id = Chosen;
            Assert.That(intent.MatchesSelectionResult(actual, command), Is.True);
            actual.equipped_item_ids = actual.equipped_item_ids.Reverse().ToArray(); Assert.That(intent.MatchesSelectionResult(actual, command), Is.False);
            actual.equipped_item_ids = (string[])command.equipped_item_ids.Clone(); actual.revision = 10;
            Assert.That(intent.MatchesSelectionResult(actual, command), Is.False);
            actual.revision = 11; actual.profile_key = ProfileB; Assert.That(intent.MatchesSelectionResult(actual, command), Is.False);
            actual.profile_key = ProfileA; actual.active_hero_id = First; Assert.That(intent.MatchesSelectionResult(actual, command), Is.False);
        }
        [Test] public void RecruitmentUsesFreshCanonicalCountsLevelsDaysAndSameArchetype()
        {
            var intent = new TeamRecruitIntent(ProfileA, "glyph"); var p = Decode(Profile()); p.heroes = p.heroes.Take(1).ToArray();
            p.heroes[0].level = 3; Assert.That(intent.Eligible(p), Is.False);
            p.heroes[0].level = 4; p.meaningful_days = 6; Assert.That(intent.Eligible(p), Is.False);
            p.meaningful_days = 7; Assert.That(intent.Eligible(p), Is.True);
            p.heroes = new[] { p.heroes[0], new Hero { hero_id = Chosen, archetype = "bastion", level = 1 } };
            p.heroes[0].level = 5; Assert.That(intent.Eligible(p), Is.False);
            p.heroes[0].level = 6; Assert.That(intent.Eligible(p), Is.True);
            p.heroes[1].archetype = "glyph"; Assert.That(intent.Eligible(p), Is.False);
            p.heroes = p.heroes.Concat(new[] { new Hero { hero_id = Command, archetype = "bastion", level = 1 } }).ToArray();
            Assert.That(intent.Eligible(p), Is.False);
            p.profile_key = ProfileB; Assert.That(intent.Eligible(p), Is.False);
        }
        [Test] public void RecruitReplyStillRequiresSameProfileAndRequestedHero()
        {
            var intent = new TeamRecruitIntent(ProfileA, "glyph"); var actual = Decode(Profile());
            Assert.That(intent.MatchesResult(actual), Is.True);
            actual.profile_key = ProfileB; Assert.That(intent.MatchesResult(actual), Is.False);
            actual.profile_key = ProfileA; actual.heroes[1].archetype = "bastion"; Assert.That(intent.MatchesResult(actual), Is.False);
            actual.heroes[0].archetype = actual.heroes[1].archetype = "glyph"; Assert.That(intent.MatchesResult(actual), Is.False);
        }
    }
}
