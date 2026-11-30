using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace ThreadsOfFate.Fates
{
    /// <summary>Reads fate cards from XML files. Pure C#: no game calls, so it can be tested outside the game.</summary>
    public static class FateCardLoader
    {
        public static readonly HashSet<string> ConditionTypes = new HashSet<string>
        {
            "AtWar", "AtPeace", "Married", "HeroDead", "ClanInKingdom", "SettlementOwnedBy",
            "LostTowns", "TownCount", "RelationAtLeast", "RelationAtMost", "KingdomExists", "KingdomDestroyed",
        };

        public static readonly HashSet<string> ThreadTypes = new HashSet<string>
        {
            "RelationDrift", "DecisionBias", "Matchmaking", "Whisper",
        };

        public static readonly HashSet<string> Decisions = new HashSet<string>
        {
            "make_peace", "declare_war", "join_kingdom", "leave_kingdom",
        };

        public static readonly HashSet<string> EndingTypes = new HashSet<string>
        {
            "CreateHero", "CreateKingdom", "MoveClans", "MoveSettlements", "DestroyKingdoms",
            "ChangeRuler", "DeclareWar", "MakePeace", "Relation", "Message",
        };

        public sealed class Result
        {
            public readonly List<FateCard> Cards = new List<FateCard>();

            /// <summary>One line per problem. A card with an error is left out of Cards.</summary>
            public readonly List<string> Errors = new List<string>();
        }

        /// <summary>Loads every *.xml in a folder (not its subfolders), sorted by file name.</summary>
        public static Result LoadFolder(string folder)
        {
            var result = new Result();
            if (!Directory.Exists(folder))
            {
                result.Errors.Add($"Fate folder not found: {folder}");
                return result;
            }
            foreach (var file in Directory.GetFiles(folder, "*.xml").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                XDocument doc;
                try { doc = XDocument.Load(file, LoadOptions.SetLineInfo); }
                catch (Exception e) when (e is XmlException || e is IOException)
                {
                    result.Errors.Add($"{Path.GetFileName(file)}: {e.Message}");
                    continue;
                }
                var roots = doc.Root == null ? Enumerable.Empty<XElement>()
                    : doc.Root.Name.LocalName == "Fate" ? new[] { doc.Root } : doc.Root.Elements("Fate");
                foreach (var fate in roots)
                {
                    var errors = new List<string>();
                    var card = ParseCard(fate, Path.GetFileName(file), errors);
                    if (card != null && result.Cards.Any(c => c.Id == card.Id))
                        errors.Add($"duplicate fate id '{card.Id}'");
                    if (errors.Count == 0) result.Cards.Add(card);
                    else result.Errors.AddRange(errors.Select(e => $"{Path.GetFileName(file)}: {e}"));
                }
            }
            return result;
        }

        public static FateCard ParseCard(XElement el, string sourceFile, List<string> errors)
        {
            var card = new FateCard
            {
                SourceFile = sourceFile,
                Id = Attr(el, "id"),
                Title = el.Element("Title")?.Value.Trim(),
            };
            if (string.IsNullOrEmpty(card.Id)) { errors.Add(At(el, "<Fate> needs an id")); return null; }
            if (string.IsNullOrEmpty(card.Title)) errors.Add(At(el, $"fate '{card.Id}' needs a <Title>"));
            card.Weight = Int(el, "weight", 10, errors);
            if (el.Attribute("expires_after") != null) card.ExpiresAfterDays = Int(el, "expires_after", 0, errors);

            var pre = el.Element("Prerequisite");
            if (pre != null) card.Prerequisite = ParseGroup(pre, GroupKind.AllOf, errors);

            foreach (var r in el.Element("Roles")?.Elements("Role") ?? Enumerable.Empty<XElement>())
                card.Roles.Add(ParseRole(r, errors));

            foreach (var s in el.Element("Strands")?.Elements("Strand") ?? Enumerable.Empty<XElement>())
                card.Strands.Add(ParseStrand(s, errors));

            var fails = el.Element("FailsIf");
            if (fails != null) card.FailsIf = ParseGroup(fails, GroupKind.AllOf, errors);

            foreach (var a in el.Element("Ending")?.Elements() ?? Enumerable.Empty<XElement>())
            {
                var action = new EndingAction { Type = a.Name.LocalName, Text = a.Value.Trim() };
                foreach (var at in a.Attributes()) action.Args[at.Name.LocalName] = at.Value;
                if (!EndingTypes.Contains(action.Type)) errors.Add(At(a, $"unknown ending action <{action.Type}>"));
                card.Ending.Add(action);
            }

            Validate(card, el, errors);
            return card;
        }

        private static RoleDef ParseRole(XElement el, List<string> errors)
        {
            var role = new RoleDef { Id = Attr(el, "id"), Is = Attr(el, "is") };
            if (string.IsNullOrEmpty(role.Id)) errors.Add(At(el, "<Role> needs an id"));
            var select = Attr(el, "select");
            if (!Enum.TryParse(select, true, out role.Select) || !Enum.IsDefined(typeof(RoleKind), role.Select) || int.TryParse(select, out _))
                errors.Add(At(el, $"role '{role.Id}': select must be kingdom, clan, hero, or settlement, not '{select}'"));
            role.Filters.AddRange(SplitFilters(Attr(el, "filter")));
            if (role.Is == null && role.Filters.Count == 0)
                errors.Add(At(el, $"role '{role.Id}' needs 'is' or 'filter'"));
            return role;
        }

        private static StrandDef ParseStrand(XElement el, List<string> errors)
        {
            var strand = new StrandDef
            {
                Id = Attr(el, "id"),
                Portent = Attr(el, "portent"),
                Required = Attr(el, "required") != "false",
                ForDays = Int(el, "for_days", 0, errors),
            };
            if (string.IsNullOrEmpty(strand.Id)) errors.Add(At(el, "<Strand> needs an id"));
            strand.After.AddRange(SplitList(Attr(el, "after")));

            foreach (var child in el.Elements())
            {
                if (child.Name.LocalName == "Threads")
                {
                    foreach (var t in child.Elements()) strand.Threads.Add(ParseThread(t, errors));
                }
                else
                {
                    var node = ParseCondition(child, errors);
                    if (node != null) strand.Condition.Children.Add(node);
                }
            }
            if (strand.Condition.Children.Count == 0)
                errors.Add(At(el, $"strand '{strand.Id}' has no condition"));
            return strand;
        }

        private static ThreadDef ParseThread(XElement el, List<string> errors)
        {
            var thread = new ThreadDef { Type = el.Name.LocalName };
            foreach (var at in el.Attributes())
                if (at.Name.LocalName != "pull") thread.Args[at.Name.LocalName] = at.Value;
            thread.Pull = Int(el, "pull", 1, errors);
            if (!ThreadTypes.Contains(thread.Type)) errors.Add(At(el, $"unknown thread <{thread.Type}>"));
            if (thread.Pull < 1 || thread.Pull > 3) errors.Add(At(el, $"pull must be 1, 2, or 3, not {thread.Pull}"));
            if (thread.Type == "DecisionBias" && !Decisions.Contains(thread.Arg("decision") ?? ""))
                errors.Add(At(el, $"DecisionBias decision must be one of {string.Join(", ", Decisions)}"));
            return thread;
        }

        private static ConditionGroup ParseGroup(XElement el, GroupKind kind, List<string> errors)
        {
            var group = new ConditionGroup(kind) { Negated = Attr(el, "not") == "true" };
            foreach (var child in el.Elements())
            {
                var node = ParseCondition(child, errors);
                if (node != null) group.Children.Add(node);
            }
            return group;
        }

        private static ConditionNode ParseCondition(XElement el, List<string> errors)
        {
            var name = el.Name.LocalName;
            if (name == "AnyOf") return ParseGroup(el, GroupKind.AnyOf, errors);
            if (name == "AllOf") return ParseGroup(el, GroupKind.AllOf, errors);
            if (!ConditionTypes.Contains(name))
            {
                errors.Add(At(el, $"unknown condition <{name}>"));
                return null;
            }
            var c = new Condition { Type = name, Negated = Attr(el, "not") == "true" };
            foreach (var at in el.Attributes())
                if (at.Name.LocalName != "not") c.Args[at.Name.LocalName] = at.Value;
            return c;
        }

        /// <summary>Checks that ids are unique and that references point at something.</summary>
        private static void Validate(FateCard card, XElement el, List<string> errors)
        {
            Unique(card.Roles.Select(r => r.Id), "role", card, el, errors);
            Unique(card.Strands.Select(s => s.Id), "strand", card, el, errors);

            var strandIds = new HashSet<string>(card.Strands.Select(s => s.Id));
            foreach (var s in card.Strands)
                foreach (var a in s.After)
                    if (!strandIds.Contains(a))
                        errors.Add(At(el, $"strand '{s.Id}' waits on unknown strand '{a}'"));

            if (card.Strands.Count > 0 && card.Strands.All(s => !s.Required))
                errors.Add(At(el, $"fate '{card.Id}' has no required strand, so it would end at once"));
            if (HasAfterCycle(card))
                errors.Add(At(el, $"fate '{card.Id}': strands wait on each other in a loop"));
            if (card.Ending.Count == 0)
                errors.Add(At(el, $"fate '{card.Id}' has no <Ending>"));
        }

        private static void Unique(IEnumerable<string> ids, string what, FateCard card, XElement el, List<string> errors)
        {
            foreach (var g in ids.Where(i => i != null).GroupBy(i => i).Where(g => g.Count() > 1))
                errors.Add(At(el, $"fate '{card.Id}': {what} id '{g.Key}' is used twice"));
        }

        private static bool HasAfterCycle(FateCard card)
        {
            var byId = card.Strands.Where(s => s.Id != null).GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.First());
            var state = new Dictionary<string, int>(); // 1 = visiting, 2 = done
            bool Visit(string id)
            {
                if (!byId.ContainsKey(id)) return false;
                if (state.TryGetValue(id, out var st)) return st == 1;
                state[id] = 1;
                foreach (var a in byId[id].After) if (Visit(a)) return true;
                state[id] = 2;
                return false;
            }
            return byId.Keys.Any(Visit);
        }

        /// <summary>Splits "noble, in_kingdom:any_of(north,west,south), x" on commas outside brackets.</summary>
        public static IEnumerable<string> SplitFilters(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) yield break;
            int depth = 0, start = 0;
            for (int i = 0; i <= text.Length; i++)
            {
                if (i < text.Length)
                {
                    if (text[i] == '(') depth++;
                    else if (text[i] == ')') depth--;
                    if (text[i] != ',' || depth > 0) continue;
                }
                var part = text.Substring(start, i - start).Trim();
                if (part.Length > 0) yield return part;
                start = i + 1;
            }
        }

        public static IEnumerable<string> SplitList(string text) =>
            string.IsNullOrWhiteSpace(text)
                ? Enumerable.Empty<string>()
                : text.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0);

        private static string Attr(XElement el, string name) => el.Attribute(name)?.Value.Trim();

        private static int Int(XElement el, string name, int fallback, List<string> errors)
        {
            var v = Attr(el, name);
            if (v == null) return fallback;
            if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) return n;
            errors.Add(At(el, $"{name} must be a whole number, not '{v}'"));
            return fallback;
        }

        private static string At(XElement el, string message) =>
            el is IXmlLineInfo li && li.HasLineInfo() ? $"line {li.LineNumber}: {message}" : message;
    }
}
