using System.Numerics;
using Content.Shared._NC.Mountable;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared.Ghost.Roles.Components;
using Content.Shared._Misfits.Special;
using Content.Shared.NPC.Systems;
using Content.Shared.Roles;
using Content.Shared.Verbs;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Misfits.Pets;

[RegisterComponent]
public sealed partial class ReclamationCompanionComponent : Component
{
    [DataField] public EntityUid? Commander;
    [DataField] public bool Holding;
}

public sealed partial class SpawnCompanionSpecial : JobSpecial
{
    [DataField(required: true)] public List<EntProtoId> Prototypes = [];

    public override void AfterEquip(EntityUid mob)
    {
        var pets = IoCManager.Resolve<IEntityManager>().System<ReclamationCompanionSystem>();
        foreach (var spawner in Prototypes)
            pets.SpawnCompanion(mob, spawner);
    }
}

public sealed partial class ReclamationCompanionSystem : EntitySystem
{
    [Dependency] private SharedSpecialSystem _special = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private NPCPointCommandSystem _commands = default!;
    [Dependency] private PetCollarSystem _collars = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<ReclamationCompanionComponent, GetVerbsEvent<Verb>>(OnOrders);
        SubscribeLocalEvent<ReclamationCompanionComponent, MountMovementControlAttemptEvent>(OnMount);
    }

    private void OnMount(Entity<ReclamationCompanionComponent> pet, ref MountMovementControlAttemptEvent args)
    {
        if (pet.Comp.Commander is {} owner && owner != args.Rider)
            args.Cancelled = true;
    }

    public EntityUid SpawnCompanion(EntityUid owner, EntProtoId spawnerId)
    {
        var coords = Transform(owner).Coordinates;
        var spawner = Spawn(spawnerId, coords);
        if (_special.GetEffective(owner, SpecialStat.Charisma) < _special.GetTuning().CharismaNeutralFollowerMinimum ||
            !TryComp<GhostRoleMobSpawnerComponent>(spawner, out var role) || role.Prototype is not {} proto)
        {
            EnsureComp<MisfitsPetSpawnerOwnerComponent>(spawner).Owner = owner;
            return spawner;
        }

        var pet = Spawn(proto, coords);
        QueueDel(spawner);
        var companion = Comp<ReclamationCompanionComponent>(pet);
        companion.Commander = owner;
        _factions.IgnoreEntity(pet, owner);
        if (TryComp<HTNComponent>(pet, out var htn))
            SetOrder(pet, owner, companion, htn, false);
        _collars.EquipDefaultCollar(pet);
        return pet;
    }

    private void OnOrders(Entity<ReclamationCompanionComponent> pet, ref GetVerbsEvent<Verb> args)
    {
        if (pet.Comp.Commander != args.User || !args.CanInteract || HasComp<ActorComponent>(pet) ||
            !TryComp<HTNComponent>(pet, out var htn))
            return;

        var owner = args.User;
        var hold = !pet.Comp.Holding;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString(hold ? "reclamation-companion-hold" : "reclamation-companion-follow"),
            Act = () =>
            {
                if (!TerminatingOrDeleted(pet) && pet.Comp.Commander == owner && !HasComp<ActorComponent>(pet))
                    SetOrder(pet, owner, pet.Comp, htn, hold);
            }
        });
    }

    private void SetOrder(EntityUid pet, EntityUid owner, ReclamationCompanionComponent companion, HTNComponent htn, bool hold)
    {
        companion.Holding = hold;
        htn.RootTask = new HTNCompoundTask { Task = hold ? "HoldPositionCompound" : "FollowCompound" };
        if (hold)
            htn.Blackboard.Remove<EntityCoordinates>(NPCBlackboard.FollowTarget);
        else
            htn.Blackboard.SetValue(NPCBlackboard.FollowTarget, new EntityCoordinates(owner, Vector2.Zero));

        _commands.ResetPlan(htn);
    }
}
