namespace Content.Server.NPC.Pathfinding;

/// <summary>Limits the number of A* nodes this NPC can expand in one update.</summary>
[RegisterComponent]
public sealed partial class NPCPathfindingBudgetComponent : Component
{
    [DataField(required: true)]
    public int NodesPerUpdate;
}
