namespace Arcemi.Models.Kingmaker
{
    internal sealed class KingmakerGameManagementTaskModelEntry(PlayerKingdomTaskModel task) : IGameManagementTaskModelEntry
    {
        private BlueprintProvider Blueprints => GameDefinition.Pathfinder_Kingmaker.Resources.Blueprints;
        public string Name => Blueprints.GetNameOrBlueprint(task.Event?.EventBlueprint) ?? task.Name ?? "Unknown task";
        public string Description => ((KingmakerBlueprintProvider)Blueprints).Description(task.Event?.EventBlueprint)
            ?? task.Description ?? "";
        public string Type => task.AssignedLeader?.Type;
        public int StartedOn { get => task.StartedOn; set => task.StartedOn = value; }
    }
}
