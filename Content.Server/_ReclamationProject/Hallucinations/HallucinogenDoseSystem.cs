using System.Linq;
using Content.Shared._ReclamationProject.Hallucinations;
using Content.Shared._ReclamationProject.Symptoms;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.EntityEffects.Effects.StatusEffects;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._ReclamationProject.Hallucinations;

public sealed partial class HallucinogenDoseSystem : EntitySystem
{
    private static readonly Robust.Shared.Prototypes.ProtoId<SymptomSpeechPrototype> SymptomDrugHighId = "SymptomDrugHigh";
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;

    private Dictionary<string, FixedPoint2> _current = new();
    private HashSet<string>? _hallucinogens;

    public override void Initialize()
    {
        SubscribeLocalEvent<BloodstreamComponent, SolutionChangedEvent>(OnBloodChanged);
        _prototypes.PrototypesReloaded += OnPrototypesReloaded;
    }

    public override void Shutdown()
    {
        _prototypes.PrototypesReloaded -= OnPrototypesReloaded;
        base.Shutdown();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args) => _hallucinogens = null;

    private HashSet<string> FindHallucinogens()
    {
        var messages = _prototypes.Index<SymptomSpeechPrototype>(SymptomDrugHighId).SourceMessages.ToHashSet();
        return _prototypes.EnumeratePrototypes<ReagentPrototype>()
            .Where(r => r.Metabolisms?.Metabolisms.Values.Any(m => m.Effects.Any(effect =>
                effect is ModifyStatusEffect { Type: StatusEffectMetabolismType.Add } status &&
                    status.EffectProto == "StatusEffectSeeingRainbow" ||
                effect is AmbientDrugFlavorText flavor && flavor.MessageKeys.Any(key => messages.Contains(key)))) == true)
            .Select(r => r.ID).ToHashSet();
    }

    private void OnBloodChanged(Entity<BloodstreamComponent> body, ref SolutionChangedEvent args)
    {
        if (args.Solution.Comp.Id != body.Comp.BloodSolutionName)
            return;
        _hallucinogens ??= FindHallucinogens();
        _current.Clear();
        foreach (var reagent in args.Solution.Comp.Solution.Contents)
        {
            var id = reagent.Reagent.Prototype;
            if (_hallucinogens.Contains(id))
                _current[id] = _current.GetValueOrDefault(id) + reagent.Quantity;
        }

        if (!TryComp<BodyDrugDosesComponent>(body, out var history))
        {
            if (_current.Count == 0)
                return;
            history = EnsureComp<BodyDrugDosesComponent>(body);
        }
        var freshDose = false;
        foreach (var (id, amount) in _current)
        {
            if (amount > history.Amounts.GetValueOrDefault(id))
            {
                freshDose = true;
                break;
            }
        }
        (_current, history.Amounts) = (history.Amounts, _current);
        if (freshDose && !HasComp<DrugHallucinationResistanceComponent>(body) &&
            !HasComp<UnstableComponent>(body) && _random.Prob(0.05f))
            EnsureComp<UnstableComponent>(body);
    }
}

/// <summary>Last observed blood levels. Belongs to the body, never the saved character.</summary>
[RegisterComponent]
public sealed partial class BodyDrugDosesComponent : Component
{
    public Dictionary<string, FixedPoint2> Amounts = new();
}
