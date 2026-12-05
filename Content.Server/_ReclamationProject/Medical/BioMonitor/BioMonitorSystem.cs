using Content.Server._ReclamationProject.Hallucinations;
using Content.Shared._ReclamationProject.Hallucinations;
using Content.Shared.StatusEffectNew;
// #Reclamation Project - Pip-Boy bio-monitor + bullet embedding
using System.Linq;
using Content.Shared.Body;
using Content.Shared.Temperature.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Medical.HealthAnalyzer;
using Content.Shared.Hands;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Inventory.Events;
using Content.Shared.NPC.Systems;
using Content.Shared.Nutrition.Prototypes;
using Content.Shared.PowerCell;
using Content.Shared.NPC.Prototypes;
using Content.Server.Popups;
using Content.Server.Radiation.Components;
using Content.Shared._Misfits.Special;
using Content.Shared._ReclamationProject.Medical.BioMonitor;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Metabolism;
using Content.Shared.DoAfter;
using Content.Shared.Explosion;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._ReclamationProject.Medical.BioMonitor;

/// <summary>
/// The Pip-Boy bio-monitor: a body-doll health screen.
/// A Pip-Boy can read its wearer. Skilled medics and handheld scanners can also assess other patients.
/// Also rolls bullet fragments into limbs and handles pulling them out.
/// </summary>
public sealed partial class BioMonitorSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private AimedHitSystem _aim = default!;
    [Dependency] private BodySystem _body = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedProjectileSystem _projectile = default!;
    [Dependency] private SharedSpecialSystem _special = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SatiationSystem _satiation = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private PowerCellSystem _cells = default!;
    [Dependency] private HealthAnalyzerSystem _analyzers = default!;
    private static readonly ProtoId<NpcFactionPrototype> Institute = "Institute";
    private TimeSpan _nextFragmentUpdate;

    public const string ActionProto = "ActionReclamationBioMonitor";
    /// <summary>Shrapnel left in a body by explosions.</summary>
    public const string ShrapnelProto = "ReclamationShrapnelFragment";
    /// <summary>One roll per this much blast damage (at least one, at most <see cref="MaxShrapnelRolls"/>).</summary>
    public const float ShrapnelDamagePerRoll = 25f;
    public const int MaxShrapnelRolls = 3;
    public const float ShrapnelChance = 0.5f;

    /// <summary>Blasts that don't throw metal: fire, cold, energy and the like.</summary>
    private static readonly HashSet<string> NoShrapnelExplosions = new()
    {
        "Cryo", "FireBomb", "IncineratorExplosion", "Misfits40mmIncendiary", "MisfitsPulse",
        "MisfitsPlasma", "MisfitsNukaPlasma", "PowerSink", "Supermatter",
    };

    /// <summary>Hidden container on the body that holds bullet fragments.</summary>
    public const string FragmentContainer = "bio_monitor_fragments";
    private static readonly ProtoId<TagPrototype> PipBoyTag = "MisfitsPipBoy";

    /// <summary>Synths that know their own bodies: they self-med like INT 10.</summary>
    private static readonly HashSet<string> SelfMedicSpecies = new() { "Gen3Synth", "Courser" };

    /// <summary>INT needed to read your own body without a device, and to count as "using tools" when removing objects.</summary>
    public const int SkilledIntelligence = 10;
    /// <summary>Bare hands take this much longer than a tool.</summary>
    public const float HandsOnlyMultiplier = 2f;
    /// <summary>INT needed to pull things out without the extra-bleeding penalty.</summary>
    public const int CarefulIntelligence = 7;
    /// <summary>No perk and INT under 7: rough hands.</summary>
    public const float UnskilledBleedChance = 0.5f;
    /// <summary>INT 7-9.</summary>
    public const float CarefulBleedChance = 0.3f;
    /// <summary>Field Medic / INT 10 / synth working on their own body.</summary>
    public const float SelfMedBleedChance = 0.25f;
    public const float NormalBleedAmount = 2f;
    public const float HeavyBleedAmount = 4f;
    /// <summary>A hemostat in hand halves any bleed chance.</summary>
    public const float HemostatBleedMultiplier = 0.5f;
    /// <summary>How much a stuck fragment hurts a Gen 3 synth / Courser compared to a human.</summary>
    public const float SynthEmbedDamageMultiplier = 0.2f;

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);

    private static readonly TargetBodyPart[] AllParts =
    {
        TargetBodyPart.Head, TargetBodyPart.Torso,
        TargetBodyPart.LeftArm, TargetBodyPart.LeftHand, TargetBodyPart.RightArm, TargetBodyPart.RightHand,
        TargetBodyPart.LeftLeg, TargetBodyPart.LeftFoot, TargetBodyPart.RightLeg, TargetBodyPart.RightFoot,
    };

    private sealed class Viewing
    {
        public EntityUid Target;
        public BioMonitorSource Source;
        public EntityUid? Scanner;
    }

    /// <summary>Viewer entity -> what they are looking at.</summary>
    private readonly Dictionary<EntityUid, Viewing> _viewers = new();
    private TimeSpan _nextUpdate;
    private readonly HashSet<EntityUid> _consciousnessChanged = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HallucinationConsciousnessChangedEvent>(
            (ref HallucinationConsciousnessChangedEvent ev) => QueueConsciousnessUpdate(ev.Patient));
        SubscribeLocalEvent<BodyComponent, PlayerAttachedEvent>((uid, _, _) => RefreshAction(uid));
        SubscribeLocalEvent<BodyComponent, PlayerDetachedEvent>((uid, _, _) => Close(uid, false));
        SubscribeLocalEvent<BodyComponent, DidEquipHandEvent>((uid, _, _) => RefreshAction(uid));
        SubscribeLocalEvent<BodyComponent, DidUnequipHandEvent>((uid, _, _) => QueueRefreshAction(uid));
        SubscribeLocalEvent<BodyComponent, DidEquipEvent>((uid, _, _) => RefreshAction(uid));
        SubscribeLocalEvent<BodyComponent, DidUnequipEvent>((uid, _, _) => QueueRefreshAction(uid));
        SubscribeLocalEvent<SelfMedicComponent, ComponentStartup>((uid, _, _) => RefreshAction(uid));
        SubscribeLocalEvent<SelfMedicComponent, ComponentRemove>((uid, _, _) => QueueRefreshAction(uid));
        SubscribeLocalEvent<SpecialChangedEvent>((ref SpecialChangedEvent ev) => RefreshAction(ev.ChangedEntity));
        SubscribeLocalEvent<SpecialShutdownEvent>((ref SpecialShutdownEvent ev) => QueueRefreshAction(ev.Entity));
        SubscribeLocalEvent<HealthAnalyzerComponent, HealthAssessmentCompletedEvent>(OnScannerCompleted);
        SubscribeLocalEvent<EmbeddableProjectileComponent, EmbedEvent>(OnExternalEmbed);
        SubscribeLocalEvent<EmbeddableProjectileComponent, EmbedDetachEvent>(OnExternalDetach);
        SubscribeLocalEvent<BioMonitorUserComponent, OpenBioMonitorActionEvent>(OnAction);
        SubscribeLocalEvent<BodyComponent, GetVerbsEvent<Verb>>(OnGetAssessmentVerb);
        SubscribeLocalEvent<BulletEmbedChanceComponent, ProjectileHitEvent>(OnBulletHit);
        SubscribeLocalEvent<BodyComponent, BeforeExplodeEvent>(OnExploded);
        // #Reclamation Project - admin rejuvenate also takes out every bullet fragment and bit of shrapnel.
        SubscribeLocalEvent<MobStateComponent, Content.Shared.Rejuvenate.RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<EmbeddableProjectileComponent, BioMonitorRemoveDoAfterEvent>(OnRemoveEmbedDoAfter);
        SubscribeLocalEvent<BulletFragmentComponent, BioMonitorRemoveDoAfterEvent>(OnRemoveFragmentDoAfter);

        SubscribeNetworkEvent<BioMonitorCloseMessage>(OnClientClose);
        SubscribeNetworkEvent<BioMonitorRemoveRequest>(OnRemoveRequest);
    }

    #region Access

    private readonly HashSet<EntityUid> _changedUsers = [];

    private void QueueRefreshAction(EntityUid user)
    {
        if (!TerminatingOrDeleted(user) && HasComp<ActorComponent>(user))
            _changedUsers.Add(user);
    }

    private void OnScannerCompleted(Entity<HealthAnalyzerComponent> scanner, ref HealthAssessmentCompletedEvent args)
    {
        Open(args.User, args.Patient, BioMonitorSource.Scanner, scanner.Owner);
    }

    private void OnExternalEmbed(Entity<EmbeddableProjectileComponent> ent, ref EmbedEvent args) =>
        ent.Comp.TargetBodyPart = HasComp<BodyComponent>(args.Embedded) ? RandomPresentPart(args.Embedded) : null;

    private void OnExternalDetach(Entity<EmbeddableProjectileComponent> ent, ref EmbedDetachEvent args) =>
        ent.Comp.TargetBodyPart = null;

    /// <summary>Has a Pip-Boy on or in hand, a med scanner in hand, or can self-med.</summary>
    public bool CanSelfScan(EntityUid user) => HasPipBoy(user) || HoldsScanner(user) || IsSkilled(user);

    private bool IsAssessmentAvailable(EntityUid user, EntityUid patient) =>
        user != patient && HasComp<BodyComponent>(patient) && HasComp<MobStateComponent>(patient) && IsSkilled(user);

    private void OnGetAssessmentVerb(EntityUid patient, BodyComponent component, GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !IsAssessmentAvailable(args.User, patient))
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("bio-monitor-assess-health"),
            Act = () => Open(args.User, patient, BioMonitorSource.Intelligence),
        });
    }

    /// <summary>
    /// Show the Bio-monitor button only while it works: picking up / wearing a Pip-Boy or scanner adds it,
    /// dropping it removes it. INT 10, the Field Medic perk and synths always have it.
    /// </summary>
    private void RefreshAction(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid) || !HasComp<ActorComponent>(uid) || !HasComp<BodyComponent>(uid))
            return;
        if (CanSelfScan(uid))
        {
            var user = EnsureComp<BioMonitorUserComponent>(uid);
            if (user.Action == null)
                _actions.AddAction(uid, ref user.Action, ActionProto);
        }
        else if (TryComp<BioMonitorUserComponent>(uid, out var user) && user.Action != null)
        {
            _actions.RemoveAction(user.Action);
            user.Action = null;
        }
    }

    public bool IsSynth(EntityUid uid) => TryComp<HumanoidProfileComponent>(uid, out var profile)
        && SelfMedicSpecies.Contains(profile.Species.Id);

    public bool IsInstituteViewer(EntityUid viewer) =>
        IsSynth(viewer) || _factions.IsMember(viewer, Institute);

    public bool HasPipBoy(EntityUid user)
    {
        foreach (var item in _inventory.GetHandOrInventoryEntities(user))
        {
            if (_tag.HasTag(item, PipBoyTag))
                return true;
        }

        return false;
    }

    /// <summary>
    /// "Can self-med": INT 10, the Field Medic perk, or being a Gen 3 synth / Courser.
    /// Lets you assess yourself or another patient without a device and counts as using tools when pulling things out.
    /// </summary>
    public bool IsSkilled(EntityUid user)
    {
        if (HasComp<SelfMedicComponent>(user))
            return true;

        if (IsSynth(user))
            return true;

        return _special.UsesSpecialStats(user)
               && _special.GetEffective(user, SpecialStat.Intelligence) >= SkilledIntelligence;
    }

    private int Intelligence(EntityUid user) =>
        _special.UsesSpecialStats(user) ? _special.GetEffective(user, SpecialStat.Intelligence) : 0;

    /// <summary>
    /// Chance (and how much) a wound starts bleeding when <paramref name="user"/> pulls something out of <paramref name="patient"/>.
    /// Skilled medics (Field Medic / INT 10 / synth) don't cause bleeding on others, but have a 25% chance on themselves.
    /// INT 7-9: 30% normal bleed. Anyone else: 50% heavy bleed. A hemostat halves the chance.
    /// </summary>
    public (float Chance, float Amount) BleedRisk(EntityUid user, EntityUid patient)
    {
        float chance, amount = NormalBleedAmount;
        if (IsSkilled(user))
            chance = user == patient ? SelfMedBleedChance : 0f;
        else if (Intelligence(user) >= CarefulIntelligence)
            chance = CarefulBleedChance;
        else
        {
            chance = UnskilledBleedChance;
            amount = HeavyBleedAmount;
        }

        if (HoldsHemostat(user))
            chance *= HemostatBleedMultiplier;

        return (chance, amount);
    }

    private bool HoldsScanner(EntityUid user) =>
        _hands.EnumerateHeld(user).Any(item => HasComp<HealthAnalyzerComponent>(item) && ScannerHasPower(item));

    private bool ScannerHasPower(EntityUid scanner) =>
        TryComp<HealthAnalyzerComponent>(scanner, out var analyzer) && _analyzers.CanScan((scanner, analyzer));

    private bool HoldsHemostat(EntityUid user) =>
        _hands.EnumerateHeld(user).Any(HasComp<HemostatComponent>);

    private void OnAction(Entity<BioMonitorUserComponent> ent, ref OpenBioMonitorActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;

        // Toggle: pressing the button again closes it.
        if (_viewers.ContainsKey(ent))
        {
            Close(ent, true);
            return;
        }

        BioMonitorSource source;
        if (HasPipBoy(ent))
            source = BioMonitorSource.PipBoy;
        else if (IsSkilled(ent))
            source = BioMonitorSource.Intelligence;
        else if (HoldsScanner(ent))
            source = BioMonitorSource.Scanner;
        else
        {
            _popup.PopupEntity(Loc.GetString("bio-monitor-no-access"), ent, ent, PopupType.SmallCaution);
            return;
        }

        if (source == BioMonitorSource.Scanner)
        {
            var scanner = _hands.EnumerateHeld(ent.Owner).First(ScannerHasPower);
            Open(ent, ent, source, scanner);
        }
        else
            Open(ent, ent, source);
    }

    private bool StillValid(EntityUid viewer, Viewing view)
    {
        if (Deleted(view.Target) || Deleted(viewer))
            return false;

        if (view.Scanner is {} device)
            return TryComp<HealthAnalyzerComponent>(device, out var analyzer) && _hands.IsHolding(viewer, device)
                && ScannerHasPower(device) && (analyzer.MaxScanRange is not {} range
                    || _transform.InRange(Transform(viewer).Coordinates, Transform(view.Target).Coordinates, range));

        if (view.Target == viewer)
            return CanSelfScan(viewer);

        return view.Source == BioMonitorSource.Intelligence && IsAssessmentAvailable(viewer, view.Target)
            && _blocker.CanInteract(viewer, view.Target) && _interaction.InRangeAndAccessible(viewer, view.Target);
    }

    #endregion

    #region Window

    public void Open(EntityUid viewer, EntityUid target, BioMonitorSource source, EntityUid? scanner = null)
    {
        if (!TryComp<ActorComponent>(viewer, out var actor))
            return;

        var view = new Viewing { Target = target, Source = source, Scanner = scanner };
        if (!StillValid(viewer, view))
            return;

        if (_viewers.TryGetValue(viewer, out var previous) && previous.Scanner != scanner)
            Close(viewer, false);

        _viewers[viewer] = view;
        if (scanner is {} device && Comp<HealthAnalyzerComponent>(device).RequiresPower)
            _cells.SetDrawEnabled(device, true);
        RaiseNetworkEvent(BuildState(viewer, target, source), actor.PlayerSession);
    }

    private void Close(EntityUid viewer, bool tellClient)
    {
        if (!_viewers.Remove(viewer, out var view))
            return;

        if (view.Scanner is {} device && TryComp<HealthAnalyzerComponent>(device, out var analyzer)
            && analyzer.RequiresPower && !_viewers.Values.Any(v => v.Scanner == device))
            _cells.SetDrawEnabled(device, false);

        if (tellClient && TryComp<ActorComponent>(viewer, out var actor))
            RaiseNetworkEvent(new BioMonitorCloseMessage(), actor.PlayerSession);
    }

    private void OnClientClose(BioMonitorCloseMessage msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } viewer)
            Close(viewer, false);
    }

    private void QueueConsciousnessUpdate(EntityUid target)
    {
        if (_viewers.Count > 0)
            _consciousnessChanged.Add(target);
    }

    public override void Update(float frameTime)
    {
        if (_changedUsers.Count != 0)
        {
            foreach (var user in _changedUsers)
                RefreshAction(user);
            _changedUsers.Clear();
        }
        UpdateLodgedFragments();
        if (_viewers.Count == 0)
            return;

        var periodic = _timing.CurTime >= _nextUpdate;
        if (!periodic && _consciousnessChanged.Count == 0)
            return;
        if (periodic)
            _nextUpdate = _timing.CurTime + UpdateInterval;

        foreach (var (viewer, view) in _viewers.ToArray())
        {
            if (!periodic && !_consciousnessChanged.Contains(view.Target))
                continue;
            if (!TryComp<ActorComponent>(viewer, out var actor))
            {
                Close(viewer, false);
                continue;
            }

            if (!StillValid(viewer, view))
            {
                Close(viewer, true);
                continue;
            }

            RaiseNetworkEvent(BuildState(viewer, view.Target, view.Source), actor.PlayerSession);
        }
        _consciousnessChanged.Clear();
    }

    public BioMonitorStateMessage BuildState(EntityUid viewer, EntityUid target, BioMonitorSource source)
    {
        var hasTool = HoldsHemostat(viewer);
        var skilled = IsSkilled(viewer);
        var (bleedChance, bleedAmount) = BleedRisk(viewer, target);

        var msg = new BioMonitorStateMessage
        {
            Target = GetNetEntity(target),
            TargetName = Name(target),
            Source = source,
            Self = viewer == target,
            InternalBleeding = HasComp<InternalBleedingComponent>(target),
            MetabolismPaused = HasComp<FailedMetabolicFiltersComponent>(target),
            Dead = _mobState.IsDead(target),
            Critical = _mobState.IsCritical(target),
            Unconscious = EntityManager.System<StatusEffectsSystem>().HasEffectComp<HallucinationCollapseComponent>(target),
            ViewerHasTool = hasTool,
            ViewerSkilled = skilled,
            InstituteStyle = IsInstituteViewer(viewer),
            SyntheticPatient = IsSynth(target),
        };

        // Overall health against the crit threshold.
        if (TryComp<DamageableComponent>(target, out var damageable))
        {
            var bodyDamage = _damage.GetAllDamage((target, damageable));
            if (_thresholds.TryGetThresholdForState(target, MobState.Critical, out var crit) && crit > 0)
                msg.Overall = Math.Clamp(100f - _damage.GetTotalDamage((target, damageable)).Float() / crit.Value.Float() * 100f, 0f, 100f);

            msg.Radiation = bodyDamage.DamageDict.GetValueOrDefault("Radiation").Float();
            msg.Suffocation = bodyDamage.DamageDict.GetValueOrDefault("Asphyxiation").Float();
            msg.PoisonDamage = bodyDamage.DamageDict.GetValueOrDefault("Poison").Float();

            msg.TotalDamage = _damage.GetTotalDamage((target, damageable)).Float();
            foreach (var (type, amount) in bodyDamage.DamageDict)
                if (amount > 0)
                    msg.BodyDamage[type] = amount.Float();
        }

        if (msg.Dead)
            msg.Overall = 0f;

        if (TryComp<BloodstreamComponent>(target, out var blood))
        {
            msg.Blood = Math.Clamp(_bloodstream.GetBloodLevel((target, blood)) * 100f, 0f, 100f);
            msg.BleedRate = blood.BleedAmount;

            if (_solutions.ResolveSolution(target, blood.MetabolitesSolutionName, ref blood.MetabolitesSolution, out var chems))
            {
                foreach (var reagent in chems.Contents)
                {
                    string id = reagent.Reagent.Prototype;
                    if (id.StartsWith("RadAway"))
                        msg.RadAway = true;
                    else if (id == "RadX")
                        msg.RadX = true;

                    var chem = new BioMonitorChem { Name = id, Quantity = MathF.Round(reagent.Quantity.Float(), 1) };
                    if (_proto.TryIndex<ReagentPrototype>(id, out var proto))
                    {
                        chem.Name = proto.LocalizedName;
                        chem.Kind = proto.Group switch
                        {
                            "Toxins" => BioMonitorChemKind.Poison,
                            "Medicine" => BioMonitorChemKind.Medicine,
                            "Narcotics" or "Chems" or "N14Alcohol" => BioMonitorChemKind.Drug,
                            _ => BioMonitorChemKind.Other,
                        };
                    }

                    msg.Chemicals.Add(chem);
                }

                // Worst first: poisons, then drugs, then medicine.
                msg.Chemicals = msg.Chemicals.OrderByDescending(c => c.Kind).ThenByDescending(c => c.Quantity).ToList();
            }
        }

        if (TryComp<RadiationReceiverComponent>(target, out var radiation))
            msg.RadExposure = radiation.CurrentRadiation;

        if (TryComp<TemperatureComponent>(target, out var temp))
            msg.TemperatureC = temp.Temperature - 273.15f;

        if (TryComp<SatiationComponent>(target, out var satiation))
        {
            msg.Hunger = SatiationLabel((target, satiation), SatiationSystem.Hunger, "hunger");
            msg.Thirst = SatiationLabel((target, satiation), SatiationSystem.Thirst, "thirst");
        }

        msg.Pulse = msg.Dead ? 0 : (int) MathF.Round(70f + (100f - msg.Overall) * 0.9f + (100f - msg.Blood) * 0.6f);

        // Limbs.
        var parts = new Dictionary<TargetBodyPart, BioMonitorPartState>();
        foreach (var part in AllParts)
            parts[part] = new BioMonitorPartState { Part = (ushort) part, Missing = true, Health = 0f };

        foreach (var organ in _body.EnumerateOrgans<OrganComponent>(target))
        {
            if (!TryMapPart(organ.Comp1.Category?.Id, out var part) || !parts.TryGetValue(part, out var state))
                continue;
            state.Missing = false;
            state.Health = 100f;
            if (TryComp<FractureComponent>(organ.Owner, out var fracture))
            {
                state.Fracture = true;
                state.Splinted = fracture.Splinted;
                state.FractureHealing = fracture.HealingProgress;
                state.FractureMinutesLeft = (int) MathF.Ceiling((100 - fracture.HealingProgress) /
                    EntityManager.System<TraumaRecoverySystem>().RecoveryPerMinute(target));
            }
            if (TryComp<ParentOrganComponent>(organ.Owner, out var parent))
            {
                foreach (var child in parent.Children)
                {
                    if (TryComp<TraumaOrganComponent>(child, out var trauma) && Comp<OrganComponent>(child).Body == target)
                        state.OrganInjuries.Add(new(Name(child), trauma.MaximumHealth - trauma.Damage, trauma.MaximumHealth));
                }
            }
            if (!TryComp<DamageableComponent>(organ.Owner, out var injury))
                continue;
            var criticalLimbDamage = TryComp<LimbIntegrityComponent>(organ.Owner, out var integrity) && integrity.CriticalDamage > 0
                ? integrity.CriticalDamage : 100f;
            state.Health = Math.Clamp(100f * (1f - _damage.GetTotalDamage((organ.Owner, injury)).Float() / criticalLimbDamage), 0f, 100f);
            if (TryComp<ScarredLimbComponent>(organ.Owner, out var scar))
                state.Health *= scar.MaximumHealth / 100f;
            foreach (var (kind, amount) in _damage.GetAllDamage((organ.Owner, injury)).DamageDict)
            {
                if (amount > 0)
                    state.Damage[kind] = MathF.Round(amount.Float(), 1);
            }
        }

        // Thrown knives, arrows etc. stuck on the outside of the body (vanilla embedding).
        var children = Transform(target).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!TryComp<EmbeddableProjectileComponent>(child, out var embed) || embed.EmbeddedIntoUid != target || embed.RemovalTime == null)
                continue;

            AddStuck(parts, child, embed.TargetBodyPart, false, embed.RemovalTime ?? 3f, hasTool, skilled, bleedChance, bleedAmount);
        }

        // Bullet and shrapnel fragments: inside the body (hidden container), only reachable through the bio-monitor.
        if (_container.TryGetContainer(target, FragmentContainer, out var inside))
        {
            foreach (var frag in inside.ContainedEntities)
            {
                if (TryComp<BulletFragmentComponent>(frag, out var fragment))
                    AddStuck(parts, frag, fragment.Part, fragment.Deep, fragment.RemovalTime, hasTool, skilled, bleedChance, bleedAmount);
            }
        }

        msg.Parts = parts.Values.ToList();
        return msg;
    }

    private void AddStuck(Dictionary<TargetBodyPart, BioMonitorPartState> parts, EntityUid item, TargetBodyPart? part,
        bool deep, float baseTime, bool hasTool, bool skilled, float bleedChance, float bleedAmount)
    {
        // This also makes fragments from older rounds stored under Groin accessible under Torso.
        if (!parts.TryGetValue(part ?? TargetBodyPart.Torso, out var state))
            state = parts[TargetBodyPart.Torso];

        state.Embedded.Add(new BioMonitorEmbedState
        {
            Item = GetNetEntity(item),
            Name = Name(item),
            Prototype = MetaData(item).EntityPrototype?.ID,
            Deep = deep,
            NeedsTool = deep && !hasTool,
            Seconds = RemovalSeconds(baseTime, deep, hasTool, skilled),
            BleedRisk = bleedChance,
            HeavyBleed = bleedAmount >= HeavyBleedAmount,
        });
    }

    #endregion

    #region Removing embedded objects

    private static float RemovalSeconds(float baseTime, bool deep, bool hasTool, bool skilled)
    {
        // INT 10 / Field Medic / synths count as using tools, except for deep fragments which need a real one.
        var tooled = hasTool || (skilled && !deep);
        return tooled ? baseTime : baseTime * HandsOnlyMultiplier;
    }

    /// <summary>Is this item stuck in (or on) the target? Gives how deep it is and the base removal time.</summary>
    private bool IsStuckIn(EntityUid item, EntityUid target, out bool deep, out float baseTime)
    {
        deep = false;
        baseTime = 3f;

        if (TryComp<BulletFragmentComponent>(item, out var fragment))
        {
            deep = fragment.Deep;
            baseTime = fragment.RemovalTime;
            return fragment.Target == target;
        }

        if (TryComp<EmbeddableProjectileComponent>(item, out var embed) && embed.RemovalTime != null)
        {
            baseTime = embed.RemovalTime ?? 3f;
            return embed.EmbeddedIntoUid == target;
        }

        return false;
    }

    private void OnRemoveRequest(BioMonitorRemoveRequest msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user
            || !_viewers.TryGetValue(user, out var view)
            || !TryGetEntity(msg.Target, out var target)
            || target != view.Target
            || !StillValid(user, view)
            || !TryGetEntity(msg.Item, out var item)
            || !IsStuckIn(item.Value, target.Value, out var deep, out var baseTime))
            return;

        if (!_interaction.InRangeUnobstructed(user, target.Value))
        {
            _popup.PopupEntity(Loc.GetString("bio-monitor-too-far"), user, user);
            return;
        }

        if (!_hands.TryGetEmptyHand(user, out _) && !HoldsHemostat(user))
        {
            _popup.PopupEntity(Loc.GetString("bio-monitor-need-hand"), user, user);
            return;
        }

        var hasTool = HoldsHemostat(user);
        var skilled = IsSkilled(user);

        if (deep && !hasTool)
        {
            _popup.PopupEntity(Loc.GetString("bio-monitor-needs-tool", ("item", item.Value)), user, user, PopupType.SmallCaution);
            return;
        }

        var (bleedChance, bleedAmount) = BleedRisk(user, target.Value);
        var time = RemovalSeconds(baseTime, deep, hasTool, skilled);

        if (user != target)
            _popup.PopupEntity(Loc.GetString("bio-monitor-removing-other", ("user", user), ("item", item.Value)), target.Value, target.Value, PopupType.MediumCaution);

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, time,
            new BioMonitorRemoveDoAfterEvent { BleedChance = bleedChance, BleedAmount = bleedAmount }, eventTarget: item, target: target)
        {
            DistanceThreshold = SharedInteractionSystem.InteractionRange,
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private bool CanFinishRemoval(EntityUid item, EntityUid patient, BioMonitorRemoveDoAfterEvent args)
    {
        return args.Target == patient && _viewers.TryGetValue(args.User, out var view) && view.Target == patient
            && StillValid(args.User, view) && _interaction.InRangeUnobstructed(args.User, patient)
            && _blocker.CanInteract(args.User, patient) && IsStuckIn(item, patient, out var deep, out _)
            && (HoldsHemostat(args.User) || !deep && _hands.TryGetEmptyHand(args.User, out _));
    }

    private void OnRemoveEmbedDoAfter(Entity<EmbeddableProjectileComponent> ent, ref BioMonitorRemoveDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.EmbeddedIntoUid is not { } target || !CanFinishRemoval(ent, target, args))
            return;

        args.Handled = true;
        _projectile.EmbedDetach(ent, ent.Comp, args.User);
        if (!ent.Comp.DeleteOnRemove)
            _hands.TryPickupAnyHand(args.User, ent);
        AfterRemoved(ent, target, args.User, args.BleedChance, args.BleedAmount);
    }

    private void OnRemoveFragmentDoAfter(Entity<BulletFragmentComponent> ent, ref BioMonitorRemoveDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.Target is not { } target || !CanFinishRemoval(ent, target, args))
            return;

        args.Handled = true;
        RemoveFragment(ent, args.User);
        AfterRemoved(ent, target, args.User, args.BleedChance, args.BleedAmount);
    }

    private void AfterRemoved(EntityUid item, EntityUid target, EntityUid user, float bleedChance, float bleedAmount)
    {
        if (bleedChance > 0f && _random.Prob(Math.Clamp(bleedChance, 0f, 1f)))
        {
            _bloodstream.TryModifyBleedAmount(target, bleedAmount);
            _popup.PopupEntity(Loc.GetString("bio-monitor-removed-bleeding", ("item", item)), user, user, PopupType.SmallCaution);
        }
        else
        {
            _popup.PopupEntity(Loc.GetString("bio-monitor-removed", ("item", item)), user, user);
        }

        // Refresh right away so the list updates without waiting for the next tick.
        if (_viewers.TryGetValue(user, out var view) && TryComp<ActorComponent>(user, out var actor))
            RaiseNetworkEvent(BuildState(user, view.Target, view.Source), actor.PlayerSession);
    }

    /// <summary>#Reclamation Project - rejuvenate: every fragment inside the body is taken out and deleted.</summary>
    private void OnRejuvenate(Entity<MobStateComponent> ent, ref Content.Shared.Rejuvenate.RejuvenateEvent args)
    {
        RemoveAllFragments(ent);
    }

    /// <summary>#Reclamation Project - takes every fragment out of a body and deletes it (rejuvenate, magic revival).</summary>
    public void RemoveAllFragments(EntityUid uid)
    {
        if (!_container.TryGetContainer(uid, FragmentContainer, out var inside))
            return;
        foreach (var frag in inside.ContainedEntities.ToArray())
        {
            if (TryComp<BulletFragmentComponent>(frag, out var fragment))
                RemoveFragment((frag, fragment), null);
            QueueDel(frag);
        }
    }

    /// <summary>
    /// #Reclamation Project - pushes one fragment out of the body onto the floor (Augmented Human nanites).
    /// Returns false if there was none.
    /// </summary>
    public bool PushOutOneFragment(EntityUid uid)
    {
        if (!_container.TryGetContainer(uid, FragmentContainer, out var inside))
            return false;
        foreach (var frag in inside.ContainedEntities.ToArray())
        {
            if (!TryComp<BulletFragmentComponent>(frag, out var fragment))
                continue;
            RemoveFragment((frag, fragment), null); // drops out at their feet
            return true;
        }
        return false;
    }

    /// <summary>Does this body have bullet fragments or shrapnel inside it?</summary>
    public bool HasStuckFragments(EntityUid uid) =>
        _container.TryGetContainer(uid, FragmentContainer, out var inside) && inside.ContainedEntities.Count > 0;

    /// <summary>Take a fragment out of the body: it drops out, then goes into the remover's hand if one is free.</summary>
    public void RemoveFragment(Entity<BulletFragmentComponent> fragment, EntityUid? remover)
    {
        if (fragment.Comp.Target is { } target && _container.TryGetContainer(target, FragmentContainer, out var inside))
            _container.Remove(fragment.Owner, inside);

        fragment.Comp.Target = null;
        fragment.Comp.Part = null;

        // Stops the passive damage tick.
        RemComp<LodgedBulletFragmentComponent>(fragment);

        if (remover is { } user)
            _hands.TryPickupAnyHand(user, fragment);
    }

    #endregion

    private string SatiationLabel(Entity<SatiationComponent> patient, ProtoId<SatiationTypePrototype> type, string label)
    {
        if (patient.Comp.GetOrNull(type) is not {} need || !_proto.TryIndex(need.Prototype, out var prototype)
            || _satiation.GetValueOrNull(patient, type) is not {} value)
            return string.Empty;

        // Native needs use the lowest named upper bound containing the current value.
        string? name = null;
        var upperBound = int.MaxValue;
        foreach (var (threshold, limit) in prototype.Thresholds)
        {
            if (value <= limit && limit < upperBound)
                (name, upperBound) = (threshold, limit);
        }
        return name == null ? string.Empty
            : Loc.TryGetString($"bio-monitor-{label}-{name.ToLowerInvariant()}", out var result) ? result : name;
    }

    private static bool TryMapPart(string? category, out TargetBodyPart part)
    {
        part = category switch
        {
            "Head" => TargetBodyPart.Head, "Torso" => TargetBodyPart.Torso,
            "ArmLeft" => TargetBodyPart.LeftArm, "ArmRight" => TargetBodyPart.RightArm,
            "HandLeft" => TargetBodyPart.LeftHand, "HandRight" => TargetBodyPart.RightHand,
            "LegLeft" => TargetBodyPart.LeftLeg, "LegRight" => TargetBodyPart.RightLeg,
            "FootLeft" => TargetBodyPart.LeftFoot, "FootRight" => TargetBodyPart.RightFoot,
            _ => 0,
        };
        return part != 0;
    }

    private bool HasPart(EntityUid patient, TargetBodyPart part) =>
        _body.EnumerateOrgans<OrganComponent>(patient).Any(organ => TryMapPart(organ.Comp1.Category?.Id, out var mapped) && mapped == part);

    private TargetBodyPart? RandomPresentPart(EntityUid patient)
    {
        TargetBodyPart? result = null;
        var count = 0;
        foreach (var organ in _body.EnumerateOrgans<OrganComponent>(patient))
        {
            if (TryMapPart(organ.Comp1.Category?.Id, out var part) && _random.Next(++count) == 0)
                result = part;
        }
        return result;
    }

    private void UpdateLodgedFragments()
    {
        if (_timing.CurTime < _nextFragmentUpdate)
            return;
        _nextFragmentUpdate = _timing.CurTime + TimeSpan.FromSeconds(1);
        var query = EntityQueryEnumerator<LodgedBulletFragmentComponent, BulletFragmentComponent>();
        while (query.MoveNext(out var uid, out _, out var fragment))
        {
            if (fragment.Target is not {} patient || TerminatingOrDeleted(patient) ||
                !_container.TryGetContainer(patient, FragmentContainer, out var inside) || !inside.Contains(uid))
            {
                fragment.Target = null;
                fragment.Part = null;
                RemCompDeferred<LodgedBulletFragmentComponent>(uid);
                continue;
            }
            var damage = IsSynth(patient) ? fragment.Damage * SynthEmbedDamageMultiplier : fragment.Damage;
            var applied = _damage.ChangeDamage(patient, damage, interruptsDoAfters: false, reportApplied: true);
            if (applied.AnyPositive() && fragment.Part is {} part && _aim.TryFindLimb(patient, part, out var organ))
                _damage.DamageLimb(organ, applied);
        }
    }

    #region Bullet embedding

    private void OnBulletHit(Entity<BulletEmbedChanceComponent> ent, ref ProjectileHitEvent args)
    {
        var target = args.Target;
        if (!HasComp<BodyComponent>(target) || !HasComp<MobStateComponent>(target) || _mobState.IsDead(target))
            return;

        if (!_random.Prob(Math.Clamp(ent.Comp.Chance, 0f, 1f)))
            return;

        // Select from the actual limbs on this body.
        var part = _aim.TryResolveAim(args.Shooter, target, out var aimed, out _) ? aimed : RandomPresentPart(target);
        if (part == null)
            return;

        var fragment = Spawn(ent.Comp.Fragment, Transform(target).Coordinates);
        if (!EmbedFragment(fragment, target, part.Value, args.Shooter))
            QueueDel(fragment);
    }

    /// <summary>
    /// Bombs, grenades, rockets and the like: a blast that hurts a living body can leave shrapnel in random limbs.
    /// </summary>
    private void OnExploded(Entity<BodyComponent> ent, ref BeforeExplodeEvent args)
    {
        if (NoShrapnelExplosions.Contains(args.Id)
            || !HasComp<MobStateComponent>(ent)
            || _mobState.IsDead(ent))
            return;

        var damage = args.Damage.GetTotal().Float();
        if (damage <= 0f)
            return;

        var rolls = Math.Clamp((int) MathF.Ceiling(damage / ShrapnelDamagePerRoll), 1, MaxShrapnelRolls);
        for (var i = 0; i < rolls; i++)
        {
            if (!_random.Prob(ShrapnelChance))
                continue;

            var part = _random.Pick(AllParts);
            var shrapnel = Spawn(ShrapnelProto, Transform(ent).Coordinates);
            if (!EmbedFragment(shrapnel, ent, part))
                QueueDel(shrapnel);
        }
    }

    /// <summary>
    /// Put a fragment inside the target's body, in the given limb. It sits in a hidden container so nobody can see,
    /// click or grab it: the only way out is the bio-monitor's Remove button.
    /// </summary>
    public bool EmbedFragment(EntityUid fragment, EntityUid target, TargetBodyPart part, EntityUid? shooter = null)
    {
        if (!TryComp<BulletFragmentComponent>(fragment, out var comp))
            return false;

        // Don't put things into a limb that isn't there.
        if (!HasPart(target, part))
        {
            var fallback = HasPart(target, TargetBodyPart.Torso) ? TargetBodyPart.Torso : RandomPresentPart(target);
            if (fallback == null)
                return false;
            part = fallback.Value;
        }

        var inside = _container.EnsureContainer<Container>(target, FragmentContainer);
        if (!_container.Insert(fragment, inside))
            return false;

        comp.Target = target;

        comp.Part = part;
        EnsureComp<LodgedBulletFragmentComponent>(fragment);
        return true;
    }

    #endregion
}
