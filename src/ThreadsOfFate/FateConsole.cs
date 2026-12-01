using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Library;

namespace ThreadsOfFate
{
    /// <summary>Debug commands for the game's developer console: fate.list, fate.threads, fate.weave, fate.end,
    /// fate.draw, fate.redraw. The game finds them by their attribute (CommandLineFunctionality scans every module).
    /// See docs/threads-of-fate.md, "Debug commands".</summary>
    public static class FateConsole
    {
        [CommandLineFunctionality.CommandLineArgumentFunction("list", "fate")]
        public static string List(List<string> args) => Run(args, 0, 0, "fate.list", (b, a) =>
            string.Join("\n", b.StateLines("now")) + "\nCards: " + string.Join(", ", b.Cards.Select(c => c.Id)));

        [CommandLineFunctionality.CommandLineArgumentFunction("threads", "fate")]
        public static string Threads(List<string> args) => Run(args, 0, 0, "fate.threads", (b, a) =>
        {
            var spun = b.Threads.Active;
            if (spun.Count == 0) return "No threads are active.";
            var lines = new List<string> { $"{spun.Count} active thread(s):" };
            lines.AddRange(spun.Select(s => "  " + s.Description));
            if (b.Threads.Bias.Count > 0)
            {
                lines.Add("Decision bias in force:");
                lines.AddRange(b.Threads.Bias.Describe().Select(d => "  " + d));
            }
            return string.Join("\n", lines);
        });

        [CommandLineFunctionality.CommandLineArgumentFunction("weave", "fate")]
        public static string Weave(List<string> args) => Run(args, 2, 2, "fate.weave <fate> <strand>", (b, a) => b.ConsoleWeave(a[0], a[1]));

        [CommandLineFunctionality.CommandLineArgumentFunction("end", "fate")]
        public static string End(List<string> args) => Run(args, 1, 1, "fate.end <fate>", (b, a) => b.ConsoleEnd(a[0]));

        [CommandLineFunctionality.CommandLineArgumentFunction("draw", "fate")]
        public static string Draw(List<string> args) => Run(args, 1, 1, "fate.draw <card>", (b, a) => b.ConsoleDraw(a[0]));

        [CommandLineFunctionality.CommandLineArgumentFunction("redraw", "fate")]
        public static string Redraw(List<string> args) => Run(args, 0, 0, "fate.redraw", (b, a) => b.ConsoleRedraw());

        /// <summary>Checks the campaign and the argument count, then runs the command. Never throws into the console.</summary>
        private static string Run(List<string> args, int min, int max, string usage, Func<FateCampaignBehavior, List<string>, string> command)
        {
            var a = (args ?? new List<string>()).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).ToList();
            if (a.Count == 1 && (a[0] == "help" || a[0] == "?")) return "Usage: " + usage;
            if (a.Count < min || a.Count > max) return "Usage: " + usage;
            var behavior = Campaign.Current?.GetCampaignBehavior<FateCampaignBehavior>();
            if (behavior == null) return "Start or load a campaign first.";
            try
            {
                return command(behavior, a);
            }
            catch (Exception ex)
            {
                Debug.Print("[ThreadsOfFate] " + usage + ": " + ex);
                return $"{usage} failed: {ex.Message}";
            }
        }
    }
}
