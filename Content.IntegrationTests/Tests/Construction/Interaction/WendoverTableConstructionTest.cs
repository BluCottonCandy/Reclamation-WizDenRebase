using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Construction.Interaction;

public sealed class WendoverTableConstructionTest : InteractionTest
{
    [TestCase("N14TableCasinoDice")]
    [TestCase("N14TableCasinoDiceDirty")]
    public async Task RemoveDiceTableCloth(string prototype)
    {
        await SpawnTarget(prototype);
        await InteractUsing(Cut);
        AssertPrototype("N14TableWoodRound", Target);
        await AssertMaterialCount("Cloth", 2);
    }

    [Test]
    public async Task ReinforceOrdinaryWoodTable()
    {
        await SpawnTarget("TableWood");
        await InteractUsing("WoodPlank", 2);
        AssertPrototype("TableWoodReinforced", Target);
        await AssertMaterialCount("WoodPlank", 0);
        await InteractUsing(Pry);
        AssertPrototype("TableWood", Target);
        await AssertMaterialCount("WoodPlank", 2);
    }

    [TestCase("N14TableMetalGrate", "Steel")]
    [TestCase("N14TableWoodSettler", "WoodPlank")]
    [TestCase("N14TableCounterBar", "WoodPlank")]
    public async Task BuildSmoothedTable(string prototype, string material)
    {
        await StartConstruction(prototype);
        await InteractUsing(material, 2);
        AssertPrototype(prototype, Target);
    }

    private Task AssertMaterialCount(string material, int expected)
    {
        return Server.WaitAssertion(() =>
        {
            var count = 0;
            var stacks = SEntMan.AllEntityQueryEnumerator<StackComponent, TransformComponent>();
            while (stacks.MoveNext(out var stack, out var transform))
            {
                if (stack.StackTypeId == material && transform.MapID == MapId)
                    count += stack.Count;
            }
            Assert.That(count, Is.EqualTo(expected));
        });
    }
}
