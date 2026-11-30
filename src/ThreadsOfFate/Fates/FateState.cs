using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace ThreadsOfFate.Fates
{
    public enum FateStatus { Queued, Active, Ended, Unraveled }

    public enum StrandStatus { Waiting, Active, Woven }

    /// <summary>One drawn card in a campaign: its place in the queue, its cast roles, and each strand's progress.
    /// Pure data; saved as XML text inside the campaign save.</summary>
    public sealed class FateState
    {
        public string CardId;
        public FateStatus Status = FateStatus.Queued;

        /// <summary>Campaign day the fate became active (-1 while queued).</summary>
        public double StartDay = -1;

        /// <summary>Campaign day it ended or unraveled (-1 until then).</summary>
        public double FinishedDay = -1;

        /// <summary>Why it unraveled, in words, for the log.</summary>
        public string Reason;

        /// <summary>Role and sub-role bindings: "north" -> "Kingdom:empire", "houseA.unmarried_adult" -> "Hero:lord_1_3",
        /// "an_emperor_falls|north.ruler" -> "Hero:lord_1_1" (a snapshot taken when a strand became active).</summary>
        public readonly Dictionary<string, string> Bindings = new Dictionary<string, string>();

        public readonly Dictionary<string, StrandState> Strands = new Dictionary<string, StrandState>();

        /// <summary>Running counts kept by events, such as towns lost (key: "strandId#conditionIndex").</summary>
        public readonly Dictionary<string, int> Counters = new Dictionary<string, int>();

        public StrandState Strand(string id)
        {
            if (!Strands.TryGetValue(id, out var s)) Strands[id] = s = new StrandState();
            return s;
        }

        public int Counter(string key) => Counters.TryGetValue(key, out var n) ? n : 0;
    }

    public sealed class StrandState
    {
        public StrandStatus Status = StrandStatus.Waiting;
        public double ActivatedDay = -1;
        public double WovenDay = -1;

        /// <summary>First day of the current run of days the condition has held (for for_days). -1 when not holding.</summary>
        public double HoldingSinceDay = -1;
    }

    /// <summary>Everything the mod saves with a campaign.</summary>
    public sealed class FateWorldState
    {
        /// <summary>How many times 7 fates have been drawn in this campaign.</summary>
        public int Round;

        /// <summary>Every fate drawn this round, in queue order. Finished fates stay, with their status.</summary>
        public readonly List<FateState> Fates = new List<FateState>();

        /// <summary>Card ids of fates finished in earlier rounds, oldest first.</summary>
        public readonly List<string> History = new List<string>();

        public FateState Active => Fates.FirstOrDefault(f => f.Status == FateStatus.Active);

        public bool HasDrawn => Round > 0;

        // ---------- save format: XML text ----------

        public const int FormatVersion = 1;

        public string ToXml()
        {
            var root = new XElement("ThreadsOfFate",
                new XAttribute("version", FormatVersion),
                new XAttribute("round", Round),
                new XElement("History", History.Select(h => new XElement("Card", new XAttribute("id", h)))),
                Fates.Select(f => new XElement("Fate",
                    new XAttribute("card", f.CardId),
                    new XAttribute("status", f.Status),
                    new XAttribute("start", D(f.StartDay)),
                    new XAttribute("finished", D(f.FinishedDay)),
                    f.Reason != null ? new XAttribute("reason", f.Reason) : null,
                    f.Bindings.Select(b => new XElement("Bind", new XAttribute("key", b.Key), new XAttribute("to", b.Value))),
                    f.Strands.Select(s => new XElement("Strand",
                        new XAttribute("id", s.Key),
                        new XAttribute("status", s.Value.Status),
                        new XAttribute("activated", D(s.Value.ActivatedDay)),
                        new XAttribute("woven", D(s.Value.WovenDay)),
                        new XAttribute("holding", D(s.Value.HoldingSinceDay)))),
                    f.Counters.Select(c => new XElement("Count", new XAttribute("key", c.Key), new XAttribute("n", c.Value))))));
            return root.ToString(SaveOptions.DisableFormatting);
        }

        public static FateWorldState FromXml(string xml)
        {
            var world = new FateWorldState();
            if (string.IsNullOrEmpty(xml)) return world;
            var root = XElement.Parse(xml);
            world.Round = (int?)root.Attribute("round") ?? 0;
            foreach (var h in root.Element("History")?.Elements("Card") ?? Enumerable.Empty<XElement>())
                world.History.Add((string)h.Attribute("id"));
            foreach (var fe in root.Elements("Fate"))
            {
                var f = new FateState
                {
                    CardId = (string)fe.Attribute("card"),
                    Status = Enum((string)fe.Attribute("status"), FateStatus.Queued),
                    StartDay = Num(fe, "start"),
                    FinishedDay = Num(fe, "finished"),
                    Reason = (string)fe.Attribute("reason"),
                };
                foreach (var b in fe.Elements("Bind")) f.Bindings[(string)b.Attribute("key")] = (string)b.Attribute("to");
                foreach (var se in fe.Elements("Strand"))
                    f.Strands[(string)se.Attribute("id")] = new StrandState
                    {
                        Status = Enum((string)se.Attribute("status"), StrandStatus.Waiting),
                        ActivatedDay = Num(se, "activated"),
                        WovenDay = Num(se, "woven"),
                        HoldingSinceDay = Num(se, "holding"),
                    };
                foreach (var c in fe.Elements("Count")) f.Counters[(string)c.Attribute("key")] = (int?)c.Attribute("n") ?? 0;
                world.Fates.Add(f);
            }
            return world;
        }

        private static string D(double d) => d.ToString("R", CultureInfo.InvariantCulture);

        private static double Num(XElement e, string name) =>
            double.TryParse((string)e.Attribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : -1;

        private static T Enum<T>(string s, T fallback) where T : struct =>
            System.Enum.TryParse(s, out T v) ? v : fallback;
    }
}
