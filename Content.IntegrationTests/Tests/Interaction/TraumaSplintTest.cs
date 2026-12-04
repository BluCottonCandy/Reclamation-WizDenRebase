using System.Linq;
using Content.Server._ReclamationProject.Medical;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Body;
using Content.Shared.Damage.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Interaction;

public sealed class TraumaSplintTest : InteractionTest
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task SplintMendsOneInjury(bool injured)
    {
        var patient = ToServer(await SpawnTarget("MobHuman"));
        EntityUid leg = default;
        EntityUid arm = default;
        await Server.WaitAssertion(() =>
        {
            var trauma = SEntMan.System<TraumaRecoverySystem>();
            trauma.InitializeBody(patient);
            var organs = SEntMan.System<BodySystem>().EnumerateOrgans<LimbIntegrityComponent>(patient).ToArray();
            leg = organs.Single(p => p.Comp1.Category?.Id == "LegLeft").Owner;
            arm = organs.Single(p => p.Comp1.Category?.Id == "ArmRight").Owner;
            if (injured)
            {
                trauma.Fracture(patient, arm);
                trauma.Fracture(patient, leg);
            }
        });
        var splint = ToServer(await PlaceInHands("ReclamationMedicalSplint"));
        await Interact(awaitDoAfters: false);
        if (injured)
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.EntityExists(splint), Is.True);
                Assert.That(SEntMan.HasComponent<FractureComponent>(leg), Is.True);
                Assert.That(ActiveDoAfters.Single().Args.Delay.TotalSeconds, Is.EqualTo(8));
            });
            await AwaitDoAfters();
        }
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(splint), Is.EqualTo(!injured));
            Assert.That(SEntMan.HasComponent<FractureComponent>(leg), Is.False);
            Assert.That(SEntMan.HasComponent<FractureComponent>(arm), Is.EqualTo(injured));
            if (injured)
            {
                var scar = SComp<ScarredLimbComponent>(leg);
                var damage = SEntMan.System<DamageableSystem>().GetTotalDamage(leg).Float();
                Assert.That(scar.Failed, Is.False);
                Assert.That(scar.MaximumHealth - 100 * damage / scar.OriginalCritical, Is.InRange(9.8, 10.3));
            }
        });
    }
}
