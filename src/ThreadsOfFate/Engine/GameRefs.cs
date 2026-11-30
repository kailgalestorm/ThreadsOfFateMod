using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.ObjectSystem;
using ThreadsOfFate.Fates;

namespace ThreadsOfFate.Engine
{
    /// <summary>Turns names in a card ("north", "north.ruler", "houseA.unmarried_adult", "empire_w") into game objects.</summary>
    public static class GameRefs
    {
        /// <summary>"Kingdom:empire" style keys, as stored in FateState.Bindings.</summary>
        public static string Key(MBObjectBase obj)
        {
            switch (obj)
            {
                case Kingdom k: return "Kingdom:" + k.StringId;
                case Clan c: return "Clan:" + c.StringId;
                case Hero h: return "Hero:" + h.StringId;
                case Settlement s: return "Settlement:" + s.StringId;
                default: return null;
            }
        }

        public static MBObjectBase FromKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            var i = key.IndexOf(':');
            if (i < 0) return null;
            var id = key.Substring(i + 1);
            switch (key.Substring(0, i))
            {
                case "Kingdom": return FindKingdom(id);
                case "Clan": return FindClan(id);
                case "Hero": return FindHero(id);
                case "Settlement": return FindSettlement(id);
                default: return null;
            }
        }

        public static Kingdom FindKingdom(string id) => Kingdom.All.FirstOrDefault(k => k.StringId == id);
        public static Clan FindClan(string id) => Clan.All.FirstOrDefault(c => c.StringId == id);
        public static Hero FindHero(string id) => Campaign.Current.CampaignObjectManager.Find<Hero>(id);
        public static Settlement FindSettlement(string id) => Settlement.All.FirstOrDefault(s => s.StringId == id);

        /// <summary>A plain game id, tried as a kingdom, clan, hero, then settlement.</summary>
        public static MBObjectBase FindAny(string id) =>
            (MBObjectBase)FindKingdom(id) ?? (MBObjectBase)FindClan(id) ?? (MBObjectBase)FindHero(id) ?? FindSettlement(id);

        /// <summary>Resolves a reference for a fate. Order: a strand snapshot, a binding, a dotted path, then a game id.</summary>
        public static MBObjectBase Resolve(string reference, FateState fate, string strandId)
        {
            if (string.IsNullOrWhiteSpace(reference)) return null;
            reference = reference.Trim();
            if (fate != null)
            {
                if (strandId != null && fate.Bindings.TryGetValue(SnapshotKey(strandId, reference), out var snap)) return FromKey(snap);
                if (fate.Bindings.TryGetValue(reference, out var bound)) return FromKey(bound);
            }
            var dot = reference.IndexOf('.');
            if (dot < 0) return FindAny(reference);

            var baseObj = Resolve(reference.Substring(0, dot), fate, null);
            return Member(baseObj, reference.Substring(dot + 1));
        }

        /// <summary>"north.ruler" style members. Cast sub-roles (unmarried_adult) live in Bindings, not here.</summary>
        public static MBObjectBase Member(MBObjectBase obj, string member)
        {
            switch (member)
            {
                case "ruler":
                case "leader":
                    if (obj is Kingdom k) return k.Leader;
                    if (obj is Clan c) return c.Leader;
                    return null;
                case "ruling_clan":
                    return (obj as Kingdom)?.RulingClan;
                case "clan":
                    return (obj as Hero)?.Clan;
                case "kingdom":
                    return obj is Clan cl ? cl.Kingdom : (obj as Hero)?.Clan?.Kingdom;
                default:
                    return null;
            }
        }

        public static string SnapshotKey(string strandId, string reference) => strandId + "|" + reference;

        /// <summary>The faction a kingdom, clan, hero, or settlement stands for in war and peace.</summary>
        public static IFaction Faction(MBObjectBase obj)
        {
            switch (obj)
            {
                case Kingdom k: return k;
                case Clan c: return c.MapFaction;
                case Hero h: return h.MapFaction;
                case Settlement s: return s.MapFaction;
                default: return null;
            }
        }

        public static string Name(MBObjectBase obj)
        {
            switch (obj)
            {
                case Kingdom k: return k.Name?.ToString();
                case Clan c: return c.Name?.ToString();
                case Hero h: return h.Name?.ToString();
                case Settlement s: return s.Name?.ToString();
                default: return "(none)";
            }
        }
    }
}
