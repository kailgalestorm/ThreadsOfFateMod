using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.Core;
using TaleWorlds.Library;
using ThreadsOfFate.Engine;
using ThreadsOfFate.Fates;

namespace ThreadsOfFate.Threads
{
    /// <summary>The thread runner: keeps the active fate's threads attached to their heroes, and applies their daily pull.
    /// RelationDrift and Matchmaking act here; DecisionBias goes into the bias table that FateDiplomacyModel reads.</summary>
    public sealed class FateThreads
    {
        /// <summary>A planned thread with its heroes and factions found in the world.</summary>
        public sealed class Spun
        {
            public PlannedThread Plan;
            public Hero A, B;
            public IFaction From, To;
            public Clan Clan;
            public string Problem;
            public string Description;
        }

        private readonly Action<string> _log;
        private readonly HashSet<string> _warned = new HashSet<string>();
        private List<Spun> _spun = new List<Spun>();
        private string _lastListing = "";

        public FateThreads(Action<string> log) { _log = log; }

        /// <summary>Read by FateDiplomacyModel.</summary>
        public DecisionBiasTable Bias { get; } = new DecisionBiasTable();

        public IReadOnlyList<Spun> Active => _spun;

        // ---------- attaching ----------

        /// <summary>Re-attaches threads to the active fate's current strands. Cheap; called after every check.
        /// Logs the list when it changes, and which threads stopped (their strand was woven, or the fate finished).</summary>
        public void Refresh(FateCard card, FateState fate)
        {
            var before = _spun;
            _spun = ThreadPlan.Active(card, fate).Select(p => Spin(card, fate, p)).ToList();

            Bias.Clear();
            foreach (var s in _spun.Where(s => s.Problem == null && s.Plan.Def.Type == "DecisionBias"))
            {
                var decision = s.Plan.Def.Arg("decision");
                if (decision == "join_kingdom" || decision == "leave_kingdom")
                    Bias.Add(decision, s.Clan.StringId, s.To?.StringId, s.Plan.Def.Pull);
                else
                    Bias.Add(decision, s.From.StringId, s.To?.StringId, s.Plan.Def.Pull);
            }

            var listing = string.Join("\n", _spun.Select(s => s.Description));
            if (listing == _lastListing) return;
            _lastListing = listing;

            var nowKeys = new HashSet<string>(_spun.Select(s => s.Plan.Key));
            foreach (var strand in before.Where(s => !nowKeys.Contains(s.Plan.Key)).Select(s => s.Plan.StrandId).Distinct())
                _log($"threads of strand {strand} removed ({Why(fate, strand)})");

            if (_spun.Count == 0) { _log("no threads are active"); return; }
            _log($"{card.Id}: {_spun.Count} active thread(s):");
            foreach (var s in _spun) _log("  " + s.Description);
        }

        public void Clear() => Refresh(null, null);

        private static string Why(FateState fate, string strandId)
        {
            if (fate == null || fate.Status != FateStatus.Active) return "the fate is finished";
            return fate.Strand(strandId).Status == StrandStatus.Woven ? "woven" : "no longer active";
        }

        private Spun Spin(FateCard card, FateState fate, PlannedThread p)
        {
            var s = new Spun { Plan = p };
            var d = p.Def;
            switch (d.Type)
            {
                case "RelationDrift":
                case "Matchmaking":
                    s.A = GameRefs.Resolve(d.Arg("a"), fate, null) as Hero;
                    s.B = GameRefs.Resolve(d.Arg("b"), fate, null) as Hero;
                    if (s.A == null || s.B == null)
                        s.Problem = d.Type == "Matchmaking" ? "waiting for a couple to be cast" : $"a=\"{d.Arg("a")}\" or b=\"{d.Arg("b")}\" is not a hero";
                    else if (!s.A.IsAlive || !s.B.IsAlive)
                        s.Problem = "one of the heroes is dead";
                    break;
                case "DecisionBias":
                {
                    s.A = GameRefs.Resolve(d.Arg("on"), fate, null) as Hero;
                    var target = GameRefs.Resolve(d.Arg("target"), fate, null);
                    s.To = target == null ? null : GameRefs.Faction(target);
                    s.From = s.A?.MapFaction;
                    s.Clan = s.A?.Clan;
                    if (s.A == null || s.A.IsDead) s.Problem = $"on=\"{d.Arg("on")}\" is not a living hero";
                    else if (s.From == null) s.Problem = $"{s.A.Name} has no faction";
                    else if (d.Arg("target") != null && s.To == null) s.Problem = $"target=\"{d.Arg("target")}\" does not point at anything";
                    else if (s.To != null && s.To.IsEliminated) s.Problem = $"{s.To.Name} is gone";
                    break;
                }
                default:
                    s.Problem = $"<{d.Type}> threads are not built yet";
                    break;
            }
            s.Description = Describe(s);
            return s;
        }

        private static string Describe(Spun s)
        {
            var d = s.Plan.Def;
            string what;
            switch (d.Type)
            {
                case "RelationDrift":
                    what = $"RelationDrift {Name(s.A)} and {Name(s.B)} toward {ThreadPlan.RelationTarget(d)}";
                    break;
                case "Matchmaking":
                    what = $"Matchmaking {Name(s.A)} and {Name(s.B)}";
                    break;
                case "DecisionBias":
                    what = $"DecisionBias {d.Arg("decision")} on {Name(s.A)} ({s.From?.Name}) toward {s.To?.Name.ToString() ?? "any"}";
                    break;
                default:
                    what = d.Type;
                    break;
            }
            return $"{what}, pull {d.Pull}, strand {s.Plan.StrandId}" + (s.Problem != null ? $" [idle: {s.Problem}]" : "");
        }

        private static string Name(Hero h) => h == null ? "(none)" : $"{h.Name} of {h.Clan?.Name}";

        // ---------- the daily pull ----------

        /// <summary>Applies one day of pull. Returns true if something a strand checks for happened (a wedding),
        /// so the engine can check straight away.</summary>
        public bool DailyPull(FateCard card, FateState fate, double today)
        {
            bool happened = false;
            foreach (var s in _spun.Where(s => s.Problem == null))
            {
                var d = s.Plan.Def;
                try
                {
                    switch (d.Type)
                    {
                        case "RelationDrift":
                            Drift(s, fate, today);
                            break;
                        case "Matchmaking":
                            happened |= Matchmake(card, s);
                            break;
                    }
                }
                catch (Exception ex)
                {
                    if (_warned.Add(s.Plan.Key + ex.Message)) _log($"thread {s.Plan.Key} failed: {ex.Message}");
                    Debug.Print("[ThreadsOfFate] " + ex);
                }
            }
            return happened;
        }

        private void Drift(Spun s, FateState fate, double today)
        {
            if (!ThreadPlan.IsDriftDay(today, fate.Strand(s.Plan.StrandId).ActivatedDay)) return;
            var before = s.A.GetRelation(s.B);
            var step = ThreadPlan.DriftStep(before, ThreadPlan.RelationTarget(s.Plan.Def), s.Plan.Def.Pull);
            if (step == 0) return;
            ChangeRelationAction.ApplyRelationChangeBetweenHeroes(s.A, s.B, step, showQuickNotification: false);
            _log($"thread {s.Plan.Key}: relation {s.A.Name} and {s.B.Name} {before} -> {s.A.GetRelation(s.B)}");
        }

        private bool Matchmake(FateCard card, Spun s)
        {
            if (s.A.Spouse != null || s.B.Spouse != null) return false;
            if (!Campaign.Current.Models.MarriageModel.IsCoupleSuitableForMarriage(s.A, s.B)) return false;
            if (MBRandom.RandomFloat >= ThreadPlan.MatchmakingChance(s.Plan.Def.Pull)) return false;
            MarriageAction.Apply(s.A, s.B, showNotification: true);
            _log($"thread {s.Plan.Key}: {s.A.Name} and {s.B.Name} are married");
            return true;
        }
    }
}
