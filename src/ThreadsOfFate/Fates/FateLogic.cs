using System.Collections.Generic;
using System.Linq;

namespace ThreadsOfFate.Fates
{
    /// <summary>What the lifecycle needs from the world. The game implements it (GameFateWorld);
    /// tests can use a fake.</summary>
    public interface IFateWorld
    {
        /// <summary>Is this condition true now? strandId is null for prerequisites and fails_if.</summary>
        bool Evaluate(ConditionNode node, FateCard card, FateState fate, string strandId);

        /// <summary>Called once when a strand becomes active, before its condition is first checked
        /// (to snapshot heroes such as "north.ruler" and cast couples).</summary>
        void OnStrandActivated(FateCard card, FateState fate, StrandDef strand);
    }

    public enum FateEventKind { StrandActivated, StrandWoven, Ended, Unraveled }

    public struct FateEvent
    {
        public FateEventKind Kind;
        public string StrandId;
        public string Reason;

        public override string ToString() => StrandId != null ? $"{Kind} {StrandId}" : $"{Kind} {Reason}";
    }

    /// <summary>The rules of a fate's lifecycle (docs/threads-of-fate.md, "Lifecycle of a fate"). No game calls.</summary>
    public static class FateLogic
    {
        /// <summary>Starts a queued fate: sets its start day and gives every strand a state.</summary>
        public static void Begin(FateCard card, FateState fate, double today)
        {
            fate.Status = FateStatus.Active;
            fate.StartDay = today;
            foreach (var s in card.Strands) fate.Strand(s.Id);
        }

        /// <summary>One check of an active fate. Safe to call more than once a day: for_days counts calendar days.</summary>
        public static List<FateEvent> Step(FateCard card, FateState fate, IFateWorld world, double today, double expiresAfterDays)
        {
            var events = new List<FateEvent>();
            if (fate.Status != FateStatus.Active) return events;

            if (card.FailsIf != null && card.FailsIf.Children.Count > 0 && world.Evaluate(card.FailsIf, card, fate, null))
            {
                Finish(fate, FateStatus.Unraveled, today, "its fails_if came true", events);
                return events;
            }
            if (today - fate.StartDay > expiresAfterDays)
            {
                Finish(fate, FateStatus.Unraveled, today, $"it expired after {expiresAfterDays:0} days", events);
                return events;
            }

            // Weaving one strand can free others that waited on it, so repeat until nothing changes.
            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (var strand in card.Strands)
                {
                    var st = fate.Strand(strand.Id);
                    if (st.Status == StrandStatus.Waiting && strand.After.All(a => fate.Strand(a).Status == StrandStatus.Woven))
                    {
                        st.Status = StrandStatus.Active;
                        st.ActivatedDay = today;
                        world.OnStrandActivated(card, fate, strand);
                        events.Add(new FateEvent { Kind = FateEventKind.StrandActivated, StrandId = strand.Id });
                    }
                    if (st.Status != StrandStatus.Active) continue;

                    if (!world.Evaluate(strand.Condition, card, fate, strand.Id))
                    {
                        st.HoldingSinceDay = -1;
                        continue;
                    }
                    if (strand.ForDays > 0)
                    {
                        if (st.HoldingSinceDay < 0) st.HoldingSinceDay = today;
                        if (today - st.HoldingSinceDay < strand.ForDays) continue;
                    }
                    st.Status = StrandStatus.Woven;
                    st.WovenDay = today;
                    events.Add(new FateEvent { Kind = FateEventKind.StrandWoven, StrandId = strand.Id });
                    changed = true;
                }
            }

            if (card.Strands.Where(s => s.Required).All(s => fate.Strand(s.Id).Status == StrandStatus.Woven))
                Finish(fate, FateStatus.Ended, today, null, events);
            return events;
        }

        private static void Finish(FateState fate, FateStatus status, double today, string reason, List<FateEvent> events)
        {
            fate.Status = status;
            fate.FinishedDay = today;
            fate.Reason = reason;
            events.Add(new FateEvent { Kind = status == FateStatus.Ended ? FateEventKind.Ended : FateEventKind.Unraveled, Reason = reason });
        }
    }
}
