#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Mining;
using Content.Shared.Mining.Components;
using Content.Shared.Random;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Interaction;

public sealed class WendoverMiningTest : GameTest
{
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";
    private static readonly ProtoId<OrePrototype> Copper = "N14OreCopper";
    private static readonly ProtoId<OrePrototype> Plasma = "OrePlasma";

    [TestCase("N14OreCopper")]
    [TestCase("OreFertilizer")]
    [TestCase("OreSulfur")]
    [TestCase("N14OreGold")]
    public async Task MineRichVein(string deposit)
    {
        var tile = (await Pair.CreateTestMap()).GridCoords.Offset(new Vector2(0.5f, 0.5f));
        await Server.WaitAssertion(() =>
        {
            var rock = SSpawnAtPosition("N14RockGreyMiningRich", tile);
            var vein = SComp<OreVeinComponent>(rock);
            var ores = SProtoMan.Index<WeightedRandomOrePrototype>(vein.OreRarityPrototypeId!.Value).Weights;
            Assert.That(ores.ContainsKey(Copper));
            Assert.That(ores.ContainsKey(Plasma), Is.False);
            Assert.That(vein.CurrentOre.HasValue && ores.ContainsKey(vein.CurrentOre.Value));
            // The vault map also has hand-placed deposits with a saved ore type.
            vein.CurrentOre = new ProtoId<OrePrototype>(deposit);
            var ore = SProtoMan.Index(vein.CurrentOre.Value);

            var damage = SEntMan.System<DamageableSystem>();
            damage.TryChangeDamage(rock, new DamageSpecifier(SProtoMan.Index(Blunt), 399), true);
            Assert.That(SEntMan.IsQueuedForDeletion(rock), Is.False);
            damage.TryChangeDamage(rock, new DamageSpecifier(SProtoMan.Index(Blunt), 1), true);
            Assert.That(SEntMan.IsQueuedForDeletion(rock), Is.True);

            var drops = SEntMan.System<EntityLookupSystem>().GetEntitiesInRange(tile, 1f)
                .Where(e => SComp<MetaDataComponent>(e).EntityPrototype?.ID == ore.OreEntity!.Value.Id)
                .ToArray();
            Assert.That(drops.Length, Is.InRange(ore.MinOreYield, ore.MaxOreYield));
            Assert.That(drops.All(e => SComp<StackComponent>(e).Count == 1));

            var asteroid = SSpawnAtPosition("AsteroidRockMining", tile);
            var stationTable = SComp<OreVeinComponent>(asteroid).OreRarityPrototypeId!.Value;
            var stationOres = SProtoMan.Index(stationTable).Weights;
            Assert.That(stationOres.ContainsKey(Plasma));
            Assert.That(stationOres.ContainsKey(Copper), Is.False);
        });
    }
}
