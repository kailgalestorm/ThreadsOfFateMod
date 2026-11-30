using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.ObjectSystem;
using ThreadsOfFate.Fates;

namespace ThreadsOfFate.Engine
{
    /// <summary>Fills a fate's roles with real kingdoms, clans, heroes, and settlements.
    /// The player is never cast (milestone 1; spec question 6).</summary>
    public static class RoleCaster
    {
        private const int Attempts = 25;

        /// <summary>Casts every role. Random picks are retried until each wedding strand has at least one possible couple.
        /// Returns null on success, or why it failed.</summary>
        public static string Cast(FateCard card, FateState fate)
        {
            string lastError = null;
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                fate.Bindings.Clear();
                lastError = TryCastOnce(card, fate);
                if (lastError == null) return null;
            }
            fate.Bindings.Clear();
            return lastError;
        }

        private static string TryCastOnce(FateCard card, FateState fate)
        {
            foreach (var role in card.Roles)
            {
                var error = CastRole(role, fate, out var obj);
                if (error != null) return $"role '{role.Id}': {error}";
                fate.Bindings[role.Id] = GameRefs.Key(obj);
            }
            foreach (var strand in card.Strands)
                foreach (var c in GameFateWorld.Flatten(strand.Condition).Where(GameFateWorld.IsCoupleCondition))
                {
                    var a = ClanOf(c.Arg("a"), fate);
                    var b = ClanOf(c.Arg("b"), fate);
                    if (!(from x in GameFateWorld.UnmarriedAdults(a) from y in GameFateWorld.UnmarriedAdults(b)
                          where GameFateWorld.LooselySuitable(x, y) select x).Any())
                        return $"strand '{strand.Id}': no possible couple between {GameRefs.Name(a)} and {GameRefs.Name(b)}";
                }
            return null;
        }

        private static Clan ClanOf(string reference, FateState fate) =>
            GameRefs.Resolve(reference.Substring(0, reference.Length - GameFateWorld.UnmarriedAdult.Length - 1), fate, null) as Clan;

        private static string CastRole(RoleDef role, FateState fate, out MBObjectBase result)
        {
            result = null;
            var taken = new HashSet<string>(fate.Bindings.Values);

            if (role.Is != null)
            {
                result = GameRefs.FindAny(role.Is);
                if (result == null) return $"'{role.Is}' is not in this campaign";
                if (Kind(result) != role.Select) return $"'{role.Is}' is not a {role.Select.ToString().ToLowerInvariant()}";
                if (result is Kingdom k && k.IsEliminated) return $"kingdom '{role.Is}' is destroyed";
                if (result is Clan cl && cl.IsEliminated) return $"clan '{role.Is}' is destroyed";
                if (result is Hero h && h.IsDead) return $"hero '{role.Is}' is dead";
            }

            IEnumerable<MBObjectBase> candidates = Candidates(role.Select).Where(o => !taken.Contains(GameRefs.Key(o)));
            if (result != null) candidates = new[] { result };
            foreach (var filter in role.Filters)
            {
                var error = ApplyFilter(filter, candidates, fate, out candidates);
                if (error != null) return error;
            }
            var list = candidates.ToList();
            if (list.Count == 0) return "nothing in the world fits its filters";
            result = list[MBRandom.RandomInt(list.Count)];
            return null;
        }

        private static RoleKind Kind(MBObjectBase o) =>
            o is Kingdom ? RoleKind.Kingdom : o is Clan ? RoleKind.Clan : o is Hero ? RoleKind.Hero : RoleKind.Settlement;

        private static IEnumerable<MBObjectBase> Candidates(RoleKind kind)
        {
            var player = Clan.PlayerClan;
            switch (kind)
            {
                case RoleKind.Kingdom:
                    return Kingdom.All.Where(k => !k.IsEliminated && k.RulingClan != player);
                case RoleKind.Clan:
                    return Clan.All.Where(c => !c.IsEliminated && !c.IsBanditFaction && c != player);
                case RoleKind.Hero:
                    return Hero.AllAliveHeroes.Where(h => h.IsLord && h.Clan != player);
                default:
                    return Settlement.All.Where(s => s.IsTown || s.IsCastle);
            }
        }

        /// <summary>Filters from the spec: noble, in_kingdom:any_of(a,b), other_kingdom:role, has_unmarried_adult.</summary>
        private static string ApplyFilter(string filter, IEnumerable<MBObjectBase> input, FateState fate, out IEnumerable<MBObjectBase> output)
        {
            output = input;
            var colon = filter.IndexOf(':');
            var name = colon < 0 ? filter : filter.Substring(0, colon);
            var arg = colon < 0 ? null : filter.Substring(colon + 1).Trim();
            switch (name)
            {
                case "noble":
                    output = input.Where(o => o is Clan c && c.IsNoble && !c.IsMinorFaction);
                    return null;
                case "has_unmarried_adult":
                    output = input.Where(o => o is Clan c && GameFateWorld.UnmarriedAdults(c).Any());
                    return null;
                case "in_kingdom":
                {
                    var kingdoms = KingdomList(arg, fate, out var error);
                    if (error != null) return error;
                    output = input.Where(o => kingdoms.Contains(KingdomOf(o)));
                    return null;
                }
                case "other_kingdom":
                {
                    var other = KingdomOf(GameRefs.Resolve(arg, fate, null));
                    if (other == null) return $"other_kingdom:{arg} does not point at a cast role with a kingdom";
                    output = input.Where(o => KingdomOf(o) != null && KingdomOf(o) != other);
                    return null;
                }
                default:
                    return $"unknown filter '{filter}'";
            }
        }

        private static Kingdom KingdomOf(MBObjectBase o) =>
            o is Kingdom k ? k : o is Clan c ? c.Kingdom : o is Hero h ? h.Clan?.Kingdom : (o as Settlement)?.OwnerClan?.Kingdom;

        /// <summary>"any_of(north,west,south)" or a single name.</summary>
        private static List<Kingdom> KingdomList(string arg, FateState fate, out string error)
        {
            error = null;
            var inner = arg ?? "";
            if (inner.StartsWith("any_of(") && inner.EndsWith(")")) inner = inner.Substring(7, inner.Length - 8);
            var list = new List<Kingdom>();
            foreach (var r in FateCardLoader.SplitList(inner))
            {
                var k = GameRefs.Resolve(r, fate, null) as Kingdom;
                if (k == null) { error = $"in_kingdom: '{r}' is not a kingdom"; return list; }
                list.Add(k);
            }
            return list;
        }
    }
}
