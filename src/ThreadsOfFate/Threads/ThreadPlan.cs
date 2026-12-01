using System;
using System.Collections.Generic;
using System.Linq;
using ThreadsOfFate.Fates;

namespace ThreadsOfFate.Threads
{
    /// <summary>One thread of an active strand, as written on the card. Key is stable across saves: "strand#index".</summary>
    public sealed class PlannedThread
    {
        public string Key;
        public string StrandId;
        public ThreadDef Def;

        public override string ToString() => $"{Key} {Def.Type} pull {Def.Pull}";
    }

    /// <summary>The rules for threads, with no game calls (docs/threads-of-fate.md, "Thread types").
    /// Threads push; they never force.</summary>
    public static class ThreadPlan
    {
        /// <summary>The threads that should be spinning now: those of every active strand of an active fate.
        /// A woven or waiting strand has none, so weaving a strand removes its threads.</summary>
        public static List<PlannedThread> Active(FateCard card, FateState fate)
        {
            var list = new List<PlannedThread>();
            if (card == null || fate == null || fate.Status != FateStatus.Active) return list;
            foreach (var strand in card.Strands)
            {
                if (fate.Strand(strand.Id).Status != StrandStatus.Active) continue;
                for (int i = 0; i < strand.Threads.Count; i++)
                    list.Add(new PlannedThread { Key = strand.Id + "#" + i, StrandId = strand.Id, Def = strand.Threads[i] });
            }
            return list;
        }

        // ---------- RelationDrift ----------

        public const int DefaultRelationTarget = 50;
        public const int DaysPerDriftStep = 7;

        /// <summary>Does a weekly drift step fall on this day? Counted from the day the strand became active, so threads
        /// started on different days don't all pull at once. Day 0 (the day it starts) is not a step.</summary>
        public static bool IsDriftDay(double today, double strandActivatedDay)
        {
            if (strandActivatedDay < 0) return false;
            var days = (int)Math.Floor(today) - (int)Math.Floor(strandActivatedDay);
            return days > 0 && days % DaysPerDriftStep == 0;
        }

        /// <summary>The relation change for one weekly step: up to `pull` points toward the target, never past it.</summary>
        public static int DriftStep(int current, int target, int pull)
        {
            if (current == target) return 0;
            var step = Math.Max(1, pull);
            return current < target ? Math.Min(step, target - current) : -Math.Min(step, current - target);
        }

        /// <summary>The target relation: the thread's `toward` value, or +50.</summary>
        public static int RelationTarget(ThreadDef def) =>
            int.TryParse(def.Arg("toward"), out var t) ? Math.Max(-100, Math.Min(100, t)) : DefaultRelationTarget;

        // ---------- Matchmaking ----------

        /// <summary>The daily chance that the cast couple marry, while the game finds them suitable.
        /// Pull 2 is 1% a day: about 100 days on average, inside a fate's 5-year life.</summary>
        public static float MatchmakingChance(int pull) => 0.005f * Math.Max(1, Math.Min(3, pull));

        // ---------- DecisionBias ----------

        /// <summary>How much a decision bias adds, as a share of the game's own decision threshold for that kingdom
        /// (DiplomacyModel.GetDecisionMakingThreshold, a kingdom's settlement value / 6). A score must pass that
        /// threshold before an AI clan proposes peace, so pull 3 (1.0) lets a merely neutral peace pass.</summary>
        public static float BiasShare(int pull)
        {
            switch (pull)
            {
                case 1: return 0.25f;
                case 2: return 0.5f;
                default: return pull >= 3 ? 1f : 0f;
            }
        }

        /// <summary>Pull 3 toward peace also makes peace "suitable" even early in a war (the game otherwise refuses
        /// peace in the first 150 days of a war it is badly losing or winning).</summary>
        public static bool OverridesPeaceSuitability(int pull) => pull >= 3;
    }

    /// <summary>The decision biases in force, by decision and the two factions' StringIds. Filled by the thread runner,
    /// read by FateDiplomacyModel. Pure data so it can be tested; one instance per campaign.</summary>
    public sealed class DecisionBiasTable
    {
        private readonly Dictionary<string, int> _pulls = new Dictionary<string, int>();

        public int Count => _pulls.Count;

        public void Clear() => _pulls.Clear();

        /// <summary>Adds a bias. Two threads on the same decision keep the stronger pull.</summary>
        public void Add(string decision, string fromId, string toId, int pull)
        {
            var key = Key(decision, fromId, toId);
            _pulls[key] = Math.Max(pull, _pulls.TryGetValue(key, out var p) ? p : 0);
        }

        /// <summary>The pull for this decision between these two factions, or 0. toId null matches any target.</summary>
        public int Pull(string decision, string fromId, string toId)
        {
            if (fromId == null) return 0;
            if (_pulls.TryGetValue(Key(decision, fromId, toId), out var p)) return p;
            return toId != null && _pulls.TryGetValue(Key(decision, fromId, null), out var any) ? any : 0;
        }

        public IEnumerable<string> Describe() => _pulls.OrderBy(p => p.Key).Select(p => $"{p.Key} pull {p.Value}");

        private static string Key(string decision, string fromId, string toId) => decision + ":" + fromId + ">" + (toId ?? "*");
    }
}
