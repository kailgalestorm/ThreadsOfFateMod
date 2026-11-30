using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using ThreadsOfFate.Fates;

namespace ThreadsOfFate.Engine
{
    /// <summary>The game's side of the fate lifecycle: checks conditions against the campaign, snapshots heroes
    /// when a strand starts, and casts the couple for a wedding strand.</summary>
    public sealed class GameFateWorld : IFateWorld
    {
        public const string UnmarriedAdult = "unmarried_adult";

        private readonly HashSet<string> _warned = new HashSet<string>();
        private readonly Action<string> _log;

        public GameFateWorld(Action<string> log) { _log = log; }

        // ---------- conditions ----------

        public bool Evaluate(ConditionNode node, FateCard card, FateState fate, string strandId)
        {
            bool result;
            if (node is ConditionGroup g)
                result = g.Kind == GroupKind.AnyOf
                    ? g.Children.Any(c => Evaluate(c, card, fate, strandId))
                    : g.Children.All(c => Evaluate(c, card, fate, strandId));
            else
                result = EvaluateOne((Condition)node, card, fate, strandId);
            return node.Negated ? !result : result;
        }

        private bool EvaluateOne(Condition c, FateCard card, FateState fate, string strandId)
        {
            switch (c.Type)
            {
                case "AtWar":
                case "AtPeace":
                {
                    var a = GameRefs.Faction(Ref(c, "a", card, fate, strandId));
                    var b = GameRefs.Faction(Ref(c, "b", card, fate, strandId));
                    if (a == null || b == null) return false;
                    var atWar = a.IsAtWarWith(b);
                    return c.Type == "AtWar" ? atWar : !atWar;
                }
                case "Married":
                {
                    var a = Ref(c, "a", card, fate, strandId) as Hero;
                    var b = Ref(c, "b", card, fate, strandId) as Hero;
                    return a != null && b != null && a.Spouse == b;
                }
                case "HeroDead":
                    return Ref(c, "hero", card, fate, strandId) is Hero h && h.IsDead;
                case "ClanInKingdom":
                    return Ref(c, "clan", card, fate, strandId) is Clan cl && Ref(c, "kingdom", card, fate, strandId) is Kingdom ck && cl.Kingdom == ck;
                case "SettlementOwnedBy":
                {
                    if (!(Ref(c, "settlement", card, fate, strandId) is Settlement s)) return false;
                    var owner = Ref(c, "faction", card, fate, strandId);
                    if (owner is Clan oc) return s.OwnerClan == oc;
                    if (owner is Kingdom ok) return s.MapFaction == ok;
                    return false;
                }
                case "LostTowns":
                    return fate.Counter(LostTownsKey(strandId, c)) >= Int(c, "count", 1);
                case "TownCount":
                {
                    if (!(Ref(c, "kingdom", card, fate, strandId) is Kingdom k)) return false;
                    var n = k.Settlements.Count(s => s.IsTown);
                    if (c.Arg("atleast") != null && n < Int(c, "atleast", 0)) return false;
                    if (c.Arg("atmost") != null && n > Int(c, "atmost", 0)) return false;
                    return true;
                }
                case "RelationAtLeast":
                case "RelationAtMost":
                {
                    var a = Ref(c, "a", card, fate, strandId) as Hero;
                    var b = Ref(c, "b", card, fate, strandId) as Hero;
                    if (a == null || b == null) return false;
                    var rel = a.GetRelation(b);
                    var value = Int(c, "value", 0);
                    return c.Type == "RelationAtLeast" ? rel >= value : rel <= value;
                }
                case "KingdomExists":
                    return Ref(c, "kingdom", card, fate, strandId) is Kingdom ke && !ke.IsEliminated;
                case "KingdomDestroyed":
                {
                    var obj = Ref(c, "kingdom", card, fate, strandId);
                    return obj == null || (obj is Kingdom kd && kd.IsEliminated);
                }
                default:
                    Warn(card, $"condition <{c.Type}> is not built yet");
                    return false;
            }
        }

        private TaleWorlds.ObjectSystem.MBObjectBase Ref(Condition c, string arg, FateCard card, FateState fate, string strandId)
        {
            var reference = c.Arg(arg);
            var obj = GameRefs.Resolve(reference, fate, strandId);
            if (obj == null && c.Type != "KingdomDestroyed" && !(reference ?? "").EndsWith("." + UnmarriedAdult))
                Warn(card, $"<{c.Type}> {arg}=\"{reference}\" does not point at anything");
            return obj;
        }

        private static int Int(Condition c, string name, int fallback) => int.TryParse(c.Arg(name), out var n) ? n : fallback;

        private void Warn(FateCard card, string message)
        {
            if (_warned.Add(card.Id + ": " + message)) _log($"{card.Id}: {message}");
        }

        // ---------- strands starting and finishing ----------

        public void OnStrandActivated(FateCard card, FateState fate, StrandDef strand)
        {
            // Snapshot "x.ruler" / "x.leader" in conditions, so "north.ruler dies" means the ruler of the day the strand began.
            foreach (var c in Flatten(strand.Condition))
                foreach (var arg in c.Args)
                {
                    var r = arg.Value;
                    if (r == null || !(r.EndsWith(".ruler") || r.EndsWith(".leader"))) continue;
                    var obj = GameRefs.Resolve(r, fate, null);
                    if (obj != null) fate.Bindings[GameRefs.SnapshotKey(strand.Id, r)] = GameRefs.Key(obj);
                }
            CastCouples(card, fate, strand);
        }

        /// <summary>When a wedding strand is woven, remember the pair as "strandId.couple" (used by endings: kin_of).</summary>
        public void OnStrandWoven(FateCard card, FateState fate, StrandDef strand)
        {
            foreach (var c in Flatten(strand.Condition).Where(c => c.Type == "Married"))
            {
                var a = GameRefs.Resolve(c.Arg("a"), fate, strand.Id) as Hero;
                var b = GameRefs.Resolve(c.Arg("b"), fate, strand.Id) as Hero;
                if (a != null && b != null) fate.Bindings[strand.Id + ".couple"] = GameRefs.Key(a) + "|" + GameRefs.Key(b);
            }
        }

        /// <summary>Daily: if a cast couple can no longer marry each other (death, another marriage), cast a new one.</summary>
        public void MaintainCouples(FateCard card, FateState fate)
        {
            foreach (var strand in card.Strands.Where(s => fate.Strand(s.Id).Status == StrandStatus.Active))
                foreach (var c in Flatten(strand.Condition).Where(IsCoupleCondition))
                {
                    var a = GameRefs.Resolve(c.Arg("a"), fate, strand.Id) as Hero;
                    var b = GameRefs.Resolve(c.Arg("b"), fate, strand.Id) as Hero;
                    if (a != null && b != null && (a.Spouse == b || LooselySuitable(a, b))) continue;
                    CastCouple(card, fate, c);
                }
        }

        private void CastCouples(FateCard card, FateState fate, StrandDef strand)
        {
            foreach (var c in Flatten(strand.Condition).Where(IsCoupleCondition)) CastCouple(card, fate, c);
        }

        private void CastCouple(FateCard card, FateState fate, Condition c)
        {
            string ra = c.Arg("a"), rb = c.Arg("b");
            var clanA = GameRefs.Resolve(ra.Substring(0, ra.Length - UnmarriedAdult.Length - 1), fate, null) as Clan;
            var clanB = GameRefs.Resolve(rb.Substring(0, rb.Length - UnmarriedAdult.Length - 1), fate, null) as Clan;
            var pair = PickCouple(clanA, clanB);
            if (pair == null)
            {
                fate.Bindings.Remove(ra);
                fate.Bindings.Remove(rb);
                Warn(card, $"no couple can be cast between {GameRefs.Name(clanA)} and {GameRefs.Name(clanB)} yet");
                return;
            }
            fate.Bindings[ra] = GameRefs.Key(pair.Item1);
            fate.Bindings[rb] = GameRefs.Key(pair.Item2);
            _log($"{card.Id}: couple cast: {pair.Item1.Name} ({clanA.Name}) and {pair.Item2.Name} ({clanB.Name})");
        }

        public static bool IsCoupleCondition(Condition c) =>
            (c.Type == "Married") &&
            (c.Arg("a") ?? "").EndsWith("." + UnmarriedAdult) && (c.Arg("b") ?? "").EndsWith("." + UnmarriedAdult);

        public static Tuple<Hero, Hero> PickCouple(Clan a, Clan b)
        {
            if (a == null || b == null) return null;
            var pairs = (from x in UnmarriedAdults(a) from y in UnmarriedAdults(b) where LooselySuitable(x, y) select Tuple.Create(x, y)).ToList();
            if (pairs.Count == 0) return null;
            var model = Campaign.Current.Models.MarriageModel;
            var best = pairs.Where(p => model.IsCoupleSuitableForMarriage(p.Item1, p.Item2)).ToList();
            var from = best.Count > 0 ? best : pairs;
            return from[MBRandom.RandomInt(from.Count)];
        }

        public static IEnumerable<Hero> UnmarriedAdults(Clan clan) =>
            clan.Heroes.Where(h => h.IsAlive && h.IsLord && !h.IsChild && h.Spouse == null && h != Hero.MainHero);

        /// <summary>Could these two marry at some point? Opposite sexes, both unmarried adults, not both clan leaders.
        /// (The game's own check also rules out heroes busy in an army or a battle; that passes, so it is not used here.)</summary>
        public static bool LooselySuitable(Hero a, Hero b) =>
            a != b && a.IsAlive && b.IsAlive && !a.IsChild && !b.IsChild && a.Spouse == null && b.Spouse == null &&
            a.IsFemale != b.IsFemale && a.Clan != b.Clan && !(a.Clan?.Leader == a && b.Clan?.Leader == b) &&
            a != Hero.MainHero && b != Hero.MainHero;

        // ---------- towns lost ----------

        public static string LostTownsKey(string strandId, Condition c) => $"{strandId}#LostTowns:{c.Arg("kingdoms")}>{c.Arg("to")}";

        /// <summary>Counts a town changing hands for every LostTowns condition of the active fate.</summary>
        public void OnSettlementOwnerChanged(FateCard card, FateState fate, Settlement settlement, Hero oldOwner, Hero newOwner)
        {
            if (settlement == null || !settlement.IsTown) return;
            foreach (var strand in card.Strands)
                foreach (var c in Flatten(strand.Condition).Where(x => x.Type == "LostTowns"))
                {
                    var kingdoms = FateCardLoader.SplitList(c.Arg("kingdoms"))
                        .Select(r => GameRefs.Resolve(r, fate, null) as Kingdom).Where(k => k != null).ToList();
                    var from = oldOwner?.MapFaction;
                    var to = newOwner?.MapFaction;
                    if (from == null || !kingdoms.Contains(from as Kingdom) || kingdoms.Contains(to as Kingdom)) continue;
                    if (c.Arg("to") == "not_imperial" && to is Kingdom tk && tk.Culture?.StringId == "empire") continue;
                    var key = LostTownsKey(strand.Id, c);
                    fate.Counters[key] = fate.Counter(key) + 1;
                    _log($"{card.Id}: {settlement.Name} lost by {from.Name} ({fate.Counters[key]} for {strand.Id})");
                }
        }

        public static IEnumerable<Condition> Flatten(ConditionNode node)
        {
            if (node is Condition c) { yield return c; yield break; }
            if (node is ConditionGroup g)
                foreach (var child in g.Children)
                    foreach (var x in Flatten(child)) yield return x;
        }
    }
}
