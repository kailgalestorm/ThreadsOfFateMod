using System.Collections.Generic;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using ThreadsOfFate.Fates;

namespace ThreadsOfFate
{
    /// <summary>The fate engine's home in the campaign. Task 6: holds the loaded cards and reports them.
    /// Task 7 adds drawing, casting, strand checks, and saving.</summary>
    public class FateCampaignBehavior : CampaignBehaviorBase
    {
        private static readonly Color Gold = Color.FromUint(0xFFD4AF37);
        private static readonly Color Red = Color.FromUint(0xFFE05050);

        private readonly FateCardLoader.Result _cards;

        public FateCampaignBehavior(FateCardLoader.Result cards)
        {
            _cards = cards;
        }

        public IReadOnlyList<FateCard> Cards => _cards.Cards;

        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, OnSessionLaunched);
        }

        public override void SyncData(IDataStore dataStore)
        {
            // Nothing saved yet (task 7).
        }

        private void OnSessionLaunched(CampaignGameStarter starter)
        {
            Log($"Threads of Fate: {_cards.Cards.Count} fate card(s) loaded", Gold);
            foreach (var card in _cards.Cards)
                Log($"  {new TextObject(card.Title)}: {card.Roles.Count} roles, {card.Strands.Count} strands, {card.Ending.Count} ending steps", Gold);
            foreach (var error in _cards.Errors)
                Log($"Threads of Fate card error: {error}", Red);
        }

        /// <summary>Shows a line in the game's message log and writes it to the game's log file.</summary>
        internal static void Log(string text, Color color)
        {
            InformationManager.DisplayMessage(new InformationMessage(text, color));
            Debug.Print("[ThreadsOfFate] " + text);
        }
    }
}
