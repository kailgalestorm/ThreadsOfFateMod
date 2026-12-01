using System;
using System.Collections.Generic;
using System.Linq;
using Helpers;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.ObjectSystem;
using ThreadsOfFate.Fates;

namespace ThreadsOfFate.Engine
{
    /// <summary>Runs a fate's ending, one action at a time, in the card's order. Created objects (a hero, a kingdom) are
    /// bound by their id in the fate's bindings, so later actions can name them ("emperor", "emperor.clan").
    /// The order inside each action follows the game's own code (docs/game-api-notes.md).</summary>
    public sealed class EndingRunner
    {
        private readonly Action<string> _log;

        public EndingRunner(Action<string> log) { _log = log; }

        /// <summary>Runs every action. Stops at the first one that fails, since later steps depend on earlier ones.
        /// Returns null, or what went wrong.</summary>
        public string Run(FateCard card, FateState fate)
        {
            // Snapshot every role the ending names ("north.ruling_clan") while the old world still stands.
            foreach (var key in fate.Bindings.Keys.Where(k => k.StartsWith("ending|")).ToList()) fate.Bindings.Remove(key);
            foreach (var action in card.Ending)
                foreach (var arg in action.Args.Where(x => x.Key != "name" && x.Key != "title" && !(x.Value ?? "").StartsWith("new:")))
                    foreach (var r in FateCardLoader.SplitList(arg.Value) ?? new List<string>())
                        if (r.Contains(".")) Ref(fate, r);

            foreach (var action in card.Ending)
            {
                try
                {
                    var problem = RunOne(card, fate, action);
                    if (problem != null) return $"<{action.Type}>: {problem}";
                }
                catch (Exception ex)
                {
                    Debug.Print("[ThreadsOfFate] ending " + action.Type + ": " + ex);
                    return $"<{action.Type}> failed: {ex.Message}";
                }
            }
            return null;
        }

        private string RunOne(FateCard card, FateState fate, EndingAction a)
        {
            switch (a.Type)
            {
                case "CreateHero": return CreateHero(fate, a);
                case "CreateKingdom": return CreateKingdom(fate, a);
                case "MoveClans": return MoveClans(fate, a);
                case "MoveSettlements": return MoveSettlements(fate, a);
                case "DestroyKingdoms": return DestroyKingdoms(fate, a);
                case "ChangeRuler":
                {
                    if (!(Ref(fate, a.Arg("kingdom")) is Kingdom k)) return $"kingdom=\"{a.Arg("kingdom")}\" is not a kingdom";
                    if (!(Ref(fate, a.Arg("clan")) is Clan c)) return $"clan=\"{a.Arg("clan")}\" is not a clan";
                    if (c.Kingdom != k) ChangeKingdomAction.ApplyByJoinToKingdom(c, k, showNotification: false);
                    ChangeRulingClanAction.Apply(k, c);
                    _log($"ending: {c.Name} now rule {k.Name}");
                    return null;
                }
                case "DeclareWar":
                case "MakePeace":
                {
                    var f1 = GameRefs.Faction(Ref(fate, a.Arg("a")));
                    var f2 = GameRefs.Faction(Ref(fate, a.Arg("b")));
                    if (f1 == null || f2 == null) return "a or b does not point at a faction";
                    if (a.Type == "DeclareWar" && !f1.IsAtWarWith(f2)) DeclareWarAction.ApplyByDefault(f1, f2);
                    if (a.Type == "MakePeace" && f1.IsAtWarWith(f2)) MakePeaceAction.Apply(f1, f2);
                    return null;
                }
                case "Relation":
                {
                    if (!(Ref(fate, a.Arg("a")) is Hero h1) || !(Ref(fate, a.Arg("b")) is Hero h2)) return "a and b must be heroes";
                    int.TryParse(a.Arg("value"), out var value);
                    ChangeRelationAction.ApplyRelationChangeBetweenHeroes(h1, h2, value, showQuickNotification: false);
                    return null;
                }
                case "Message":
                    ShowMessage(a);
                    return null;
                default:
                    return "not built";
            }
        }

        // ---------- CreateHero ----------

        private string CreateHero(FateState fate, EndingAction a)
        {
            var culture = MBObjectManager.Instance.GetObject<CultureObject>(a.Arg("culture") ?? "empire");
            if (culture == null) return $"no culture '{a.Arg("culture")}'";
            var template = a.Arg("template") == null || a.Arg("template") == "lord"
                ? culture.LordTemplates?.GetRandomElement()
                : MBObjectManager.Instance.GetObject<CharacterObject>(a.Arg("template"));
            if (template == null) return $"no hero template '{a.Arg("template")}' for {culture.Name}";

            // Kin of a woven couple: born where they live, and seen by the world as they are.
            var kin = EndingRules.SplitCouple(fate.Bindings.TryGetValue(a.Arg("kin_of") ?? "", out var cb) ? cb : null)
                .Select(k => GameRefs.FromKey(k) as Hero).Where(h => h != null).ToList();
            if (a.Arg("kin_of") != null && kin.Count < 2) _log($"ending: no couple for kin_of=\"{a.Arg("kin_of")}\"; the new hero has no kin");
            var home = kin.Select(h => h.HomeSettlement).FirstOrDefault(s => s != null && s.IsTown)
                       ?? Settlement.All.Where(s => s.IsTown && s.Culture == culture).OrderByDescending(s => s.Town.Prosperity).FirstOrDefault();
            if (home == null) return "no town to be born in";

            int.TryParse(a.Arg("age"), out var age);
            var hero = HeroCreator.CreateSpecialHero(template, home, null, null, age > 0 ? age : 35);
            if (a.Arg("name") != null)
            {
                var name = new TextObject(a.Arg("name"));
                hero.SetName(name, name);
            }

            Clan clan;
            if (EndingRules.IsNewClan(a.Arg("clan"), out var clanName))
            {
                clan = Clan.CreateClan("tof_" + (a.Arg("id") ?? "hero") + "_clan");
                var text = new TextObject(clanName);
                clan.ChangeClanName(text, text);
                clan.Culture = culture;
                var colors = kin.FirstOrDefault()?.MapFaction;
                clan.Color = colors?.Color ?? culture.Color;
                clan.Color2 = colors?.Color2 ?? culture.Color2;
                var icons = culture.PossibleClanBannerIconsIDs;
                clan.Banner = Banner.CreateOneColoredBannerWithOneIcon(clan.Color, clan.Color2,
                    icons != null && icons.Count > 0 ? icons.GetRandomElement() : -1);
                clan.SetInitialHomeSettlement(home);
                clan.SetLeader(hero);
                clan.IsNoble = true;
                // Tier follows renown: enough for tier 4, a great house.
                clan.AddRenown(Campaign.Current.Models.ClanTierModel.GetRequiredRenownForTier(4), shouldNotify: false);
            }
            else
            {
                clan = Ref(fate, a.Arg("clan")) as Clan;
                if (clan == null) return $"clan=\"{a.Arg("clan")}\" is not a clan";
                hero.Clan = clan;
            }

            hero.ChangeState(Hero.CharacterStates.Active);
            hero.ChangeHeroGold(50000);
            if (kin.Count == 2) InheritRelations(hero, kin[0], kin[1]);
            MobilePartyHelper.SpawnLordParty(hero, home);
            if (EndingRules.IsNewClan(a.Arg("clan"), out _)) CampaignEventDispatcher.Instance.OnClanCreated(clan, false);

            Bind(fate, a.Arg("id"), hero);
            _log($"ending: {hero.Name} of {clan.Name} appears at {home.Name}" + (kin.Count == 2 ? $", kin of {kin[0].Name} and {kin[1].Name}" : ""));
            return null;
        }

        /// <summary>The new hero likes the couple, and every lord sees them as the average of how they see the couple.</summary>
        private static void InheritRelations(Hero hero, Hero a, Hero b)
        {
            foreach (var other in Hero.AllAliveHeroes.Where(h => h.IsLord && h != hero).ToList())
            {
                var value = other == a || other == b ? EndingRules.KinRelation
                    : EndingRules.InheritedRelation(other.GetRelation(a), other.GetRelation(b));
                if (value != 0) hero.SetPersonalRelation(other, value);
            }
        }

        // ---------- CreateKingdom ----------

        private string CreateKingdom(FateState fate, EndingAction a)
        {
            if (!(Ref(fate, a.Arg("ruler")) is Hero ruler) || ruler.Clan == null) return $"ruler=\"{a.Arg("ruler")}\" is not a hero with a clan";
            if (ruler.Clan.Kingdom != null) return $"{ruler.Clan.Name} already belongs to {ruler.Clan.Kingdom.Name}";
            var culture = MBObjectManager.Instance.GetObject<CultureObject>(a.Arg("culture") ?? "empire") ?? ruler.Culture;
            var name = new TextObject(a.Arg("name") ?? "{=tof_new_kingdom}New Kingdom");
            var colorsFrom = Ref(fate, a.Arg("color_from")) as Kingdom;

            // Wars of the old kingdoms with everyone outside them carry over to the new one (wars_from).
            var old = (FateCardLoader.SplitList(a.Arg("wars_from")) ?? new List<string>())
                .Select(r => Ref(fate, r) as Kingdom).Where(k => k != null && !k.IsEliminated).ToList();
            var enemies = old.SelectMany(k => k.FactionsAtWarWith).Where(f => f != null && !old.Contains(f as Kingdom) && !f.IsEliminated)
                .Distinct().ToList();

            var kingdom = Campaign.Current.KingdomManager.CreateKingdom(name, name, culture, ruler.Clan,
                stringId: "tof_" + (a.Arg("id") ?? "kingdom"),
                banner: colorsFrom != null ? new Banner(colorsFrom.Banner) : null,
                color1: colorsFrom?.Color, color2: colorsFrom?.Color2,
                primaryBannerColor: colorsFrom?.PrimaryBannerColor, secondaryBannerColor: colorsFrom?.SecondaryBannerColor);

            foreach (var enemy in enemies)
                if (!kingdom.IsAtWarWith(enemy)) DeclareWarAction.ApplyByKingdomCreation(kingdom, enemy);

            Bind(fate, a.Arg("id"), kingdom);
            _log($"ending: {kingdom.Name} is founded under {ruler.Name}" + (enemies.Count > 0 ? $", at war with {string.Join(", ", enemies.Select(e => e.Name))}" : ""));
            return null;
        }

        // ---------- MoveClans ----------

        private string MoveClans(FateState fate, EndingAction a)
        {
            if (!(Ref(fate, a.Arg("to")) is Kingdom to)) return $"to=\"{a.Arg("to")}\" is not a kingdom";
            var refusalAllowed = (a.Arg("except") ?? "") == "clans_that_refuse";
            int joined = 0, refused = 0, mercs = 0;
            foreach (var from in Kingdoms(fate, a.Arg("from")))
            {
                if (from == to || from.IsEliminated) continue;
                if (PlayerRules(from)) { _log($"ending: {from.Name} is the player's kingdom and is left as it is"); continue; }

                foreach (var clan in EndingRules.InMoveOrder(from.Clans.Where(c => !c.IsEliminated).ToList(), c => c == from.RulingClan))
                {
                    var relation = clan.Leader != null && to.Leader != null ? clan.Leader.GetRelation(to.Leader) : 0;
                    switch (EndingRules.Decide(clan == from.RulingClan, clan.IsUnderMercenaryService, clan == Clan.PlayerClan, relation, refusalAllowed))
                    {
                        case ClanMove.MercenaryLeaves:
                            ChangeKingdomAction.ApplyByLeaveKingdomAsMercenary(clan, showNotification: false);
                            mercs++;
                            break;
                        case ClanMove.Refuse:
                            ChangeKingdomAction.ApplyByLeaveByKingdomDestruction(clan, showNotification: false);
                            _log($"ending: {clan.Name} refuse the new crown (relation {relation}) and go their own way");
                            refused++;
                            break;
                        default:
                            ChangeKingdomAction.ApplyByJoinToKingdom(clan, to, showNotification: clan == Clan.PlayerClan);
                            joined++;
                            break;
                    }
                }
            }
            _log($"ending: {joined} clan(s) join {to.Name}, {refused} refuse, {mercs} mercenary clan(s) leave");
            return null;
        }

        // ---------- MoveSettlements ----------

        private string MoveSettlements(FateState fate, EndingAction a)
        {
            if (!(Ref(fate, a.Arg("to")) is Clan to) || to.Leader == null) return $"to=\"{a.Arg("to")}\" is not a clan with a leader";
            int moved = 0;
            foreach (var r in FateCardLoader.SplitList(a.Arg("from")) ?? new List<string>())
            {
                // "north.ruling_clan" after the move: the clan is found through the binding snapshot taken below, if any.
                var from = Ref(fate, r) as Clan;
                if (from == null || from == to) continue;
                if (from == Clan.PlayerClan) { _log($"ending: the player's towns stay with the player"); continue; }
                foreach (var town in from.Fiefs.ToList())
                {
                    ChangeOwnerOfSettlementAction.ApplyByDefault(to.Leader, town.Settlement);
                    moved++;
                }
            }
            _log($"ending: {moved} fief(s) pass to {to.Name}");
            return null;
        }

        // ---------- DestroyKingdoms ----------

        private string DestroyKingdoms(FateState fate, EndingAction a)
        {
            foreach (var k in Kingdoms(fate, a.Arg("kingdoms")))
            {
                if (k.IsEliminated) continue;
                if (PlayerRules(k)) { _log($"ending: {k.Name} is the player's kingdom and is not destroyed"); continue; }
                // DestroyKingdomAction destroys every clan still inside, so none may be left (the player's clan least of all).
                foreach (var clan in EndingRules.InMoveOrder(k.Clans.Where(c => !c.IsEliminated).ToList(), c => c == k.RulingClan))
                {
                    _log($"ending: {clan.Name} was still in {k.Name}; it leaves before the kingdom ends");
                    ChangeKingdomAction.ApplyByLeaveByKingdomDestruction(clan, showNotification: false);
                }
                k.RulingClan = null;
                DestroyKingdomAction.Apply(k);
                _log($"ending: {k.Name} is no more");
            }
            return null;
        }

        // ---------- Message ----------

        private static void ShowMessage(EndingAction a)
        {
            var title = new TextObject(a.Arg("title") ?? "").ToString();
            var text = new TextObject((a.Text ?? "").Trim()).ToString();
            InformationManager.ShowInquiry(new InquiryData(title, text, true, false,
                new TextObject("{=tof_continue}Continue").ToString(), null, null, null), true);
            FateCampaignBehavior.Log(title, Color.FromUint(0xFFD4AF37));
        }

        // ---------- helpers ----------

        /// <summary>Old roles ("north", "north.ruling_clan") are resolved before any action runs, so they still point at the
        /// right objects after clans have moved: a kingdom's ruling clan is snapshotted on first use.</summary>
        private static MBObjectBase Ref(FateState fate, string reference)
        {
            if (string.IsNullOrWhiteSpace(reference)) return null;
            var key = "ending|" + reference.Trim();
            if (fate.Bindings.TryGetValue(key, out var snap)) return GameRefs.FromKey(snap);
            var obj = GameRefs.Resolve(reference, fate, null);
            if (obj != null && reference.Contains(".")) fate.Bindings[key] = GameRefs.Key(obj);
            return obj;
        }

        private static IEnumerable<Kingdom> Kingdoms(FateState fate, string list) =>
            (FateCardLoader.SplitList(list) ?? new List<string>()).Select(r => Ref(fate, r) as Kingdom).Where(k => k != null).ToList();

        private static bool PlayerRules(Kingdom k) => k.RulingClan == Clan.PlayerClan;

        private static void Bind(FateState fate, string id, MBObjectBase obj)
        {
            if (!string.IsNullOrEmpty(id)) fate.Bindings[id] = GameRefs.Key(obj);
        }
    }
}
