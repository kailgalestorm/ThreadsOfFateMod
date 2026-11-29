using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace ThreadsOfFate
{
    public class SubModule : MBSubModuleBase
    {
        private bool _greeted;

        protected override void OnBeforeInitialModuleScreenSetAsRoot()
        {
            base.OnBeforeInitialModuleScreenSetAsRoot();
            if (_greeted) return;
            _greeted = true;
            InformationManager.DisplayMessage(new InformationMessage("Threads of Fate loaded", Color.FromUint(0xFFD4AF37)));
        }
    }
}
