using System.IO;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.ModuleManager;
using TaleWorlds.MountAndBlade;
using ThreadsOfFate.Fates;

namespace ThreadsOfFate
{
    public class SubModule : MBSubModuleBase
    {
        public const string ModuleId = "ThreadsOfFate";

        private bool _greeted;

        protected override void OnBeforeInitialModuleScreenSetAsRoot()
        {
            base.OnBeforeInitialModuleScreenSetAsRoot();
            if (_greeted) return;
            _greeted = true;
            InformationManager.DisplayMessage(new InformationMessage("Threads of Fate loaded", Color.FromUint(0xFFD4AF37)));
        }

        protected override void OnGameStart(Game game, IGameStarter gameStarterObject)
        {
            base.OnGameStart(game, gameStarterObject);
            if (!(game.GameType is Campaign) || !(gameStarterObject is CampaignGameStarter starter)) return;

            // Cards are read fresh for each campaign, new or loaded.
            var folder = Path.Combine(ModuleHelper.GetModuleFullPath(ModuleId), "ModuleData", "fates");
            starter.AddBehavior(new FateCampaignBehavior(FateCardLoader.LoadFolder(folder)));
        }
    }
}
