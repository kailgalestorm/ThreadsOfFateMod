using System;
using System.Collections.Generic;
using System.Linq;

namespace ThreadsOfFate.Fates
{
    /// <summary>What happens to one clan when MoveClans runs.</summary>
    public enum ClanMove
    {
        /// <summary>Joins the new kingdom with its towns (ChangeKingdomAction.ApplyByJoinToKingdom).</summary>
        Join,
        /// <summary>Will not bend the knee: leaves as an independent clan and keeps its towns (ApplyByLeaveByKingdomDestruction).</summary>
        Refuse,
        /// <summary>A mercenary clan: its contract ends (ApplyByLeaveKingdomAsMercenary).</summary>
        MercenaryLeaves,
    }

    /// <summary>The rules of fate endings, with no game calls (docs/threads-of-fate.md, "Ending actions").</summary>
    public static class EndingRules
    {
        /// <summary>A clan leader whose relation with the new ruler is at or below this refuses to join (except="clans_that_refuse").</summary>
        public const int RefuseAtOrBelow = -20;

        /// <summary>How much a hero created as kin of a couple likes each of the two.</summary>
        public const int KinRelation = 50;

        public static ClanMove Decide(bool isRulingClan, bool isMercenary, bool isPlayerClan, int leaderRelationWithNewRuler, bool refusalAllowed)
        {
            if (isMercenary && !isPlayerClan) return ClanMove.MercenaryLeaves;
            // The player decides for themselves later; the old ruling clans join so their towns can pass to the new ruler.
            if (isPlayerClan || isRulingClan || !refusalAllowed) return ClanMove.Join;
            return leaderRelationWithNewRuler <= RefuseAtOrBelow ? ClanMove.Refuse : ClanMove.Join;
        }

        /// <summary>Moves a kingdom's clans in a safe order: every other clan first, its ruling clan last
        /// (docs/game-api-notes.md, "Moving clans and destroying kingdoms").</summary>
        public static List<T> InMoveOrder<T>(IEnumerable<T> clans, Func<T, bool> isRulingClan) =>
            clans.Where(c => !isRulingClan(c)).Concat(clans.Where(isRulingClan)).ToList();

        /// <summary>A hero created as kin of a couple inherits how the world sees them: the average of the couple's relations.</summary>
        public static int InheritedRelation(int withA, int withB) => (int)Math.Round((withA + withB) / 2.0, MidpointRounding.AwayFromZero);

        /// <summary>clan="new:{=id}Name" means a new clan with that name; anything else is a reference to an existing clan.</summary>
        public static bool IsNewClan(string clanArg, out string name)
        {
            name = null;
            if (clanArg == null || !clanArg.StartsWith("new:")) return false;
            name = clanArg.Substring(4).Trim();
            return true;
        }

        /// <summary>"Hero:a|Hero:b" as saved for "strand.couple".</summary>
        public static string[] SplitCouple(string binding) =>
            string.IsNullOrEmpty(binding) ? new string[0] : binding.Split('|').Where(s => s.Length > 0).ToArray();
    }
}
