using System.Collections.Generic;

namespace ThreadsOfFate.Fates
{
    /// <summary>A fate card as defined in data: its roles, strands, failure conditions, and ending.
    /// Cards are read-only definitions; a drawn and cast card becomes a fate (task 7).</summary>
    public sealed class FateCard
    {
        public string Id;
        public string Title;
        public int Weight = 10;

        /// <summary>Days after the fate becomes active before it unravels (expires_after).
        /// Null means 5 in-game years, worked out when the fate starts: a year is 84 days,
        /// but only 24 in the game's fast mode (CampaignTime.DaysInYear).</summary>
        public int? ExpiresAfterDays;

        public const int DefaultExpiresAfterYears = 5;

        /// <summary>Must hold for the card to be drawn. Null means always.</summary>
        public ConditionGroup Prerequisite;

        public readonly List<RoleDef> Roles = new List<RoleDef>();
        public readonly List<StrandDef> Strands = new List<StrandDef>();

        /// <summary>If this becomes true, the fate unravels. Null means never.</summary>
        public ConditionGroup FailsIf;

        public readonly List<EndingAction> Ending = new List<EndingAction>();

        /// <summary>The file the card came from, for error messages.</summary>
        public string SourceFile;

        public override string ToString() => $"{Title} ({Id})";
    }

    /// <summary>A named slot cast to a real kingdom, clan, hero, or settlement.</summary>
    public sealed class RoleDef
    {
        public string Id;

        /// <summary>kingdom, clan, hero, or settlement.</summary>
        public RoleKind Select;

        /// <summary>A fixed game id (StringId), when the role is not chosen by filters.</summary>
        public string Is;

        /// <summary>Filter terms, in order, as written: "noble", "in_kingdom:any_of(north,west,south)".</summary>
        public readonly List<string> Filters = new List<string>();
    }

    public enum RoleKind { Kingdom, Clan, Hero, Settlement }

    /// <summary>One thing that must become true before the fate can end.</summary>
    public sealed class StrandDef
    {
        public string Id;
        public bool Required = true;
        public string Portent;

        /// <summary>Strand ids that must be woven before this one becomes active.</summary>
        public readonly List<string> After = new List<string>();

        /// <summary>How many days in a row the condition must hold. 0 means it only has to hold once.</summary>
        public int ForDays;

        /// <summary>All of these must hold (an implicit AllOf).</summary>
        public ConditionGroup Condition = new ConditionGroup(GroupKind.AllOf);

        public readonly List<ThreadDef> Threads = new List<ThreadDef>();
    }

    public abstract class ConditionNode
    {
        /// <summary>not="true" on the element.</summary>
        public bool Negated;
    }

    public enum GroupKind { AllOf, AnyOf }

    public sealed class ConditionGroup : ConditionNode
    {
        public readonly GroupKind Kind;
        public readonly List<ConditionNode> Children = new List<ConditionNode>();

        public ConditionGroup(GroupKind kind) { Kind = kind; }
    }

    /// <summary>A single condition such as &lt;AtPeace a="north" b="west" /&gt;. The engine interprets it (task 7).</summary>
    public sealed class Condition : ConditionNode
    {
        public string Type;
        public readonly Dictionary<string, string> Args = new Dictionary<string, string>();

        public string Arg(string name) => Args.TryGetValue(name, out var v) ? v : null;
    }

    /// <summary>A push attached to a role, working toward its strand.</summary>
    public sealed class ThreadDef
    {
        public string Type;

        /// <summary>1 (faint), 2, or 3 (strong).</summary>
        public int Pull = 1;

        public readonly Dictionary<string, string> Args = new Dictionary<string, string>();

        public string Arg(string name) => Args.TryGetValue(name, out var v) ? v : null;
    }

    /// <summary>One step of a fate's ending, run in order.</summary>
    public sealed class EndingAction
    {
        public string Type;
        public readonly Dictionary<string, string> Args = new Dictionary<string, string>();

        /// <summary>Element text, used by Message.</summary>
        public string Text;

        public string Arg(string name) => Args.TryGetValue(name, out var v) ? v : null;
    }
}
