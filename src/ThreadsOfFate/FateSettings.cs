using System.Collections.Generic;
using TaleWorlds.CampaignSystem.ViewModelCollection;

namespace ThreadsOfFate
{
    /// <summary>Player settings for the current campaign. Saved by FateCampaignBehavior.</summary>
    public static class FateSettings
    {
        public const string NewFatesOptionId = "ThreadsOfFate_NewFatesAfterSeventh";

        /// <summary>When all 7 fates are finished, draw 7 more. On by default (spec, question 5).</summary>
        public static bool NewFatesAfterSeventh = true;

        /// <summary>Show the engine's working notes (draws, casting, strand changes) in the message log.
        /// On while the mod is in development; the fates are meant to stay secret in a release.</summary>
        public static bool ShowDebugMessages = true;

        public static void ResetToDefaults()
        {
            NewFatesAfterSeventh = true;
        }
    }

    /// <summary>Puts "New fates after the seventh" on the game's own campaign options screen, both when starting
    /// a campaign and in game. The game finds this class by itself (CampaignOptionsManager scans every module).
    /// Its label and description are in module/ModuleData/module_strings.xml.</summary>
    public class FateCampaignOptionsProvider : ICampaignOptionProvider
    {
        public IEnumerable<ICampaignOptionData> GetGameplayCampaignOptions()
        {
            yield return NewFatesOption();
        }

        public IEnumerable<ICampaignOptionData> GetCharacterCreationCampaignOptions()
        {
            yield return NewFatesOption();
        }

        private static ICampaignOptionData NewFatesOption() =>
            new BooleanCampaignOptionData(FateSettings.NewFatesOptionId, 5000, CampaignOptionEnableState.Enabled,
                () => FateSettings.NewFatesAfterSeventh ? 1f : 0f,
                value => FateSettings.NewFatesAfterSeventh = value > 0.5f);
    }
}
