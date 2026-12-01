using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using ThreadsOfFate.Engine;
using ThreadsOfFate.Fates;
using ThreadsOfFate.Threads;

namespace ThreadsOfFate
{
    /// <summary>The fate engine. Draws 7 fates into a queue, runs one at a time (cast its roles, activate strands in order,
    /// check them daily and on campaign events, weave them with a portent, end or unravel the fate), then moves to the next.
    /// Everything is saved with the campaign. Threads run in FateThreads (task 8); endings (task 10) plug in at RunEnding.</summary>
    public class FateCampaignBehavior : CampaignBehaviorBase
    {
        public const int FatesPerRound = 7;

        private static readonly Color Gold = Color.FromUint(0xFFD4AF37);
        private static readonly Color Portent = Color.FromUint(0xFFB89AE8);
        private static readonly Color Grey = Color.FromUint(0xFF9A9A9A);
        private static readonly Color Red = Color.FromUint(0xFFE05050);

        private readonly FateCardLoader.Result _cards;
        private readonly GameFateWorld _game;
        private readonly EndingRunner _ending;
        private readonly FateThreads _threads;
        private FateWorldState _world = new FateWorldState();
        private bool _isNewGame;
        private bool _busy;

        public FateCampaignBehavior(FateCardLoader.Result cards, FateThreads threads)
        {
            _cards = cards;
            _threads = threads;
            _game = new GameFateWorld(DebugLog);
            _ending = new EndingRunner(DebugLog);
            FateSettings.ResetToDefaults();
        }

        public IReadOnlyList<FateCard> Cards => _cards.Cards;
        public FateWorldState World => _world;
        public FateThreads Threads => _threads;

        public FateCard Card(string id) => _cards.Cards.FirstOrDefault(c => c.Id == id);

        // ---------- events ----------

        public override void RegisterEvents()
        {
            CampaignEvents.OnNewGameCreatedEvent.AddNonSerializedListener(this, _ => _isNewGame = true);
            CampaignEvents.OnCharacterCreationIsOverEvent.AddNonSerializedListener(this, OnCharacterCreationIsOver);
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, OnSessionLaunched);
            CampaignEvents.DailyTickEvent.AddNonSerializedListener(this, OnDailyTick);

            // Things that can weave or break a strand: check straight away instead of waiting for the next day.
            CampaignEvents.WarDeclared.AddNonSerializedListener(this, (a, b, d) => Check("war"));
            CampaignEvents.MakePeace.AddNonSerializedListener(this, (a, b, d) => Check("peace"));
            CampaignEvents.HeroKilledEvent.AddNonSerializedListener(this, (victim, killer, d, n) => Check("death"));
            CampaignEvents.KingdomDestroyedEvent.AddNonSerializedListener(this, k => Check("kingdom destroyed"));
            CampaignEvents.OnClanChangedKingdomEvent.AddNonSerializedListener(this, (c, o, n, d, s) => Check("clan changed kingdom"));
            CampaignEvents.OnSettlementOwnerChangedEvent.AddNonSerializedListener(this, OnSettlementOwnerChanged);
        }

        public override void SyncData(IDataStore dataStore)
        {
            string xml = dataStore.IsSaving ? _world.ToXml() : null;
            dataStore.SyncData("tof_world", ref xml);
            bool newFates = FateSettings.NewFatesAfterSeventh;
            dataStore.SyncData("tof_new_fates_after_seventh", ref newFates);
            if (dataStore.IsLoading)
            {
                _world = string.IsNullOrEmpty(xml) ? new FateWorldState() : FateWorldState.FromXml(xml);
                FateSettings.NewFatesAfterSeventh = newFates;
            }
        }

        private void OnSessionLaunched(CampaignGameStarter starter)
        {
            Log($"Threads of Fate: {_cards.Cards.Count} fate card(s) loaded", Gold);
            foreach (var card in _cards.Cards)
                DebugLog($"  {new TextObject(card.Title)}: {card.Roles.Count} roles, {card.Strands.Count} strands, {card.Ending.Count} ending steps");
            foreach (var error in _cards.Errors)
                Log($"Threads of Fate card error: {error}", Red);

            if (_isNewGame) return; // a new campaign draws when character creation is over
            if (!_world.HasDrawn) Start(); // the mod was added to an existing campaign
            else
            {
                ReportState("loaded");
                RefreshThreads();
            }
        }

        /// <summary>Check the strands first (so a woven strand stops pulling), then give the remaining threads a day of pull.</summary>
        private void OnDailyTick()
        {
            Check("daily");
            var fate = _world.Active;
            var card = fate == null ? null : Card(fate.CardId);
            if (card == null) return;
            if (_threads.DailyPull(card, fate, Today)) Check("matchmaking");
        }

        private void RefreshThreads()
        {
            var fate = _world.Active;
            _threads.Refresh(fate == null ? null : Card(fate.CardId), fate);
        }

        /// <summary>The game fires this in 10 stages (0 to 9); stage 8 sets up special starts (such as starting as a ruler).
        /// Draw at the last stage, when the player's place in the world is settled.</summary>
        private void OnCharacterCreationIsOver(int stage)
        {
            if (stage == 9) Start();
        }

        private void OnSettlementOwnerChanged(Settlement settlement, bool openToClaim, Hero newOwner, Hero oldOwner, Hero capturer,
            ChangeOwnerOfSettlementAction.ChangeOwnerOfSettlementDetail detail)
        {
            var fate = _world.Active;
            var card = fate == null ? null : Card(fate.CardId);
            if (card != null) _game.OnSettlementOwnerChanged(card, fate, settlement, oldOwner, newOwner);
            Check("settlement changed owner");
        }

        // ---------- the queue ----------

        private static double Today => CampaignTime.Now.ToDays;

        private void Start()
        {
            if (_world.HasDrawn) return;
            DrawRound();
            ActivateNext();
            ReportState("started");
        }

        /// <summary>Draws up to 7 different cards whose prerequisite holds, weighted by weight.</summary>
        private int DrawRound()
        {
            foreach (var f in _world.Fates) _world.History.Add(f.CardId);
            _world.Fates.Clear();
            _world.Round++;

            var pool = _cards.Cards.Where(PrerequisiteHolds).ToList();
            while (_world.Fates.Count < FatesPerRound && pool.Count > 0)
            {
                var card = WeightedPick(pool);
                pool.Remove(card);
                _world.Fates.Add(new FateState { CardId = card.Id });
            }
            DebugLog($"Round {_world.Round}: drew {_world.Fates.Count} fate(s): " +
                     string.Join(", ", _world.Fates.Select(f => new TextObject(Card(f.CardId).Title).ToString())));
            return _world.Fates.Count;
        }

        private static FateCard WeightedPick(List<FateCard> pool)
        {
            var total = pool.Sum(c => Math.Max(1, c.Weight));
            var roll = MBRandom.RandomInt(total);
            foreach (var c in pool)
            {
                roll -= Math.Max(1, c.Weight);
                if (roll < 0) return c;
            }
            return pool[pool.Count - 1];
        }

        private bool PrerequisiteHolds(FateCard card) =>
            card.Prerequisite == null || _game.Evaluate(card.Prerequisite, card, null, null);

        /// <summary>Makes the next queued fate active. A fate that no longer fits the world is skipped;
        /// one that cannot be cast is replaced by another card, if one fits. After the 7th, draws again if the setting allows.</summary>
        private void ActivateNext()
        {
            if (_world.Active != null) return;
            bool drewThisCall = false;
            while (true)
            {
                var next = _world.Fates.FirstOrDefault(f => f.Status == FateStatus.Queued);
                if (next == null)
                {
                    if (_world.Fates.Count == 0 || drewThisCall || !FateSettings.NewFatesAfterSeventh) return;
                    drewThisCall = true;
                    if (DrawRound() == 0) return;
                    continue;
                }

                var card = Card(next.CardId);
                string problem = card == null ? "its card is missing"
                    : !PrerequisiteHolds(card) ? "its prerequisite no longer holds"
                    : RoleCaster.Cast(card, next);
                if (problem != null)
                {
                    next.Status = FateStatus.Unraveled;
                    next.FinishedDay = Today;
                    next.Reason = "skipped: " + problem;
                    DebugLog($"{next.CardId} skipped: {problem}");
                    if (card != null) Replace(next);
                    continue;
                }

                FateLogic.Begin(card, next, Today);
                DebugLog($"Active fate: {new TextObject(card.Title)}");
                foreach (var role in card.Roles)
                    DebugLog($"  {role.Id} = {GameRefs.Name(GameRefs.FromKey(next.Bindings[role.Id]))}");
                Check("fate began");
                return;
            }
        }

        /// <summary>"If a role can't be cast, the card goes back and another is drawn."</summary>
        private void Replace(FateState skipped)
        {
            var inRound = new HashSet<string>(_world.Fates.Select(f => f.CardId));
            var pool = _cards.Cards.Where(c => !inRound.Contains(c.Id) && PrerequisiteHolds(c)).ToList();
            if (pool.Count == 0) return;
            var card = WeightedPick(pool);
            _world.Fates.Add(new FateState { CardId = card.Id });
            DebugLog($"  drew {card.Id} in its place");
        }

        // ---------- checking the active fate ----------

        private void Check(string why)
        {
            if (_busy || Campaign.Current == null) return;
            var fate = _world.Active;
            if (fate == null) return;
            var card = Card(fate.CardId);
            if (card == null) return;

            _busy = true;
            try
            {
                _game.MaintainCouples(card, fate);
                var expires = card.ExpiresAfterDays ?? FateCard.DefaultExpiresAfterYears * CampaignTime.DaysInYear;
                foreach (var e in FateLogic.Step(card, fate, _game, Today, expires))
                    Handle(card, fate, e, why);
            }
            catch (Exception ex)
            {
                Log($"Threads of Fate error ({why}): {ex.Message}", Red);
                Debug.Print("[ThreadsOfFate] " + ex);
            }
            finally
            {
                _busy = false;
            }
            if (_world.Active == null) ActivateNext();
            RefreshThreads();
        }

        private void Handle(FateCard card, FateState fate, FateEvent e, string why)
        {
            var strand = e.StrandId == null ? null : card.Strands.First(s => s.Id == e.StrandId);
            switch (e.Kind)
            {
                case FateEventKind.StrandActivated:
                    DebugLog($"{card.Id}: strand {e.StrandId} is active");
                    break;
                case FateEventKind.StrandWoven:
                    _game.OnStrandWoven(card, fate, strand);
                    DebugLog($"{card.Id}: strand {e.StrandId} woven ({why})");
                    if (!string.IsNullOrEmpty(strand.Portent)) Log(new TextObject(strand.Portent).ToString(), Portent);
                    break;
                case FateEventKind.Ended:
                    DebugLog($"{card.Id}: every required strand is woven; the fate ends");
                    RunEnding(card, fate);
                    break;
                case FateEventKind.Unraveled:
                    DebugLog($"{card.Id}: unraveled, {e.Reason}");
                    Log(new TextObject("{=tof_p_frays}A thread of the Pattern frays.").ToString(), Portent);
                    break;
            }
        }

        /// <summary>Runs the card's ending actions. The game events they fire (clans moving, kingdoms ending) must not
        /// re-enter the engine part-way, so checks are held off until the ending is over.</summary>
        private void RunEnding(FateCard card, FateState fate)
        {
            var wasBusy = _busy;
            _busy = true;
            try
            {
                var problem = _ending.Run(card, fate);
                if (problem != null) Log($"Threads of Fate: the ending of {card.Id} stopped at {problem}", Red);
                else DebugLog($"{card.Id}: ending complete");
            }
            finally
            {
                _busy = wasBusy;
            }
        }

        // ---------- reporting ----------

        /// <summary>The state of the queue and the active fate, for the log (used to check save and load).</summary>
        public void ReportState(string when)
        {
            foreach (var line in StateLines(when)) DebugLog(line);
        }

        /// <summary>The queue, then the active fate: its cast roles, each strand's state, and its counts (fate.list).</summary>
        public List<string> StateLines(string when)
        {
            var lines = new List<string>
            {
                $"Fates {when} (round {_world.Round}): " + (_world.Fates.Count == 0 ? "none drawn"
                    : string.Join(", ", _world.Fates.Select(f => $"{f.CardId} [{f.Status}]")))
            };
            var fate = _world.Active;
            if (fate == null) { lines.Add("  no fate is active"); return lines; }
            var card = Card(fate.CardId);
            lines.Add($"  {fate.CardId}, day {Today - fate.StartDay:0} of its weaving");
            if (card == null) return lines;
            foreach (var b in fate.Bindings.OrderBy(b => b.Key))
                lines.Add($"  {b.Key} = {string.Join(" & ", b.Value.Split('|').Select(k => GameRefs.Name(GameRefs.FromKey(k))))}");
            foreach (var s in card.Strands)
            {
                var st = fate.Strand(s.Id);
                var detail = st.Status == StrandStatus.Woven ? $" (day {st.WovenDay - fate.StartDay:0})"
                    : st.HoldingSinceDay >= 0 ? $" (holding {Today - st.HoldingSinceDay:0}/{s.ForDays} days)" : "";
                lines.Add($"  strand {s.Id}: {st.Status}{detail}");
            }
            foreach (var c in fate.Counters) lines.Add($"  count {c.Key} = {c.Value}");
            return lines;
        }

        // ---------- debug commands (FateConsole) ----------

        private string RunEvents(FateCard card, FateState fate, List<FateEvent> events, string why)
        {
            foreach (var e in events) Handle(card, fate, e, why);
            Check(why); // frees strands that waited, ends the fate when every required strand is woven
            if (_world.Active == null) ActivateNext();
            RefreshThreads();
            return string.Join("\n", StateLines("now"));
        }

        private string ActiveCard(string cardId, out FateCard card, out FateState fate)
        {
            fate = _world.Active;
            card = fate == null ? null : Card(fate.CardId);
            if (fate == null || card == null) return "No fate is active. Use fate.draw <card> to start one.";
            if (cardId != null && cardId != fate.CardId) return $"{cardId} is not the active fate; {fate.CardId} is.";
            return null;
        }

        public string ConsoleWeave(string cardId, string strandId)
        {
            var problem = ActiveCard(cardId, out var card, out var fate);
            if (problem != null) return problem;
            var events = new List<FateEvent>();
            problem = FateLogic.ForceWeave(card, fate, _game, strandId, Today, events);
            return problem ?? RunEvents(card, fate, events, "fate.weave");
        }

        public string ConsoleEnd(string cardId)
        {
            var problem = ActiveCard(cardId, out var card, out var fate);
            if (problem != null) return problem;
            var events = new List<FateEvent>();
            problem = FateLogic.ForceEnd(card, fate, Today, events);
            return problem ?? RunEvents(card, fate, events, "fate.end");
        }

        public string ConsoleDraw(string cardId)
        {
            var card = Card(cardId);
            if (card == null) return $"No card '{cardId}'. Cards: {string.Join(", ", _cards.Cards.Select(c => c.Id))}";
            if (!_world.HasDrawn) _world.Round = 1;
            var entry = FateLogic.PutFirst(_world, cardId);
            RefreshThreads();
            ActivateNext();
            RefreshThreads();
            var result = entry.Status == FateStatus.Active ? $"{cardId} is now the active fate."
                : $"{cardId} could not start ({entry.Reason}).";
            return result + "\n" + string.Join("\n", StateLines("now"));
        }

        public string ConsoleRedraw()
        {
            var events = new List<FateEvent>();
            var fate = _world.Active;
            var card = fate == null ? null : Card(fate.CardId);
            if (fate != null) FateLogic.ForceUnravel(fate, Today, "redrawn by a debug command", events);
            if (card != null) foreach (var e in events) Handle(card, fate, e, "fate.redraw");
            RefreshThreads();
            DrawRound();
            ActivateNext();
            RefreshThreads();
            return string.Join("\n", StateLines("redrawn"));
        }

        internal static void Log(string text, Color color)
        {
            InformationManager.DisplayMessage(new InformationMessage(text, color));
            Debug.Print("[ThreadsOfFate] " + text);
        }

        internal static void DebugLog(string text)
        {
            if (FateSettings.ShowDebugMessages) InformationManager.DisplayMessage(new InformationMessage("[ToF] " + text, Grey));
            Debug.Print("[ThreadsOfFate] " + text);
        }
    }
}
