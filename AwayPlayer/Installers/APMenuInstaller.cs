using AwayPlayer.Managers;
using AwayPlayer.Models;
using AwayPlayer.UI;
using AwayPlayer.Utils;
using Zenject;

namespace AwayPlayer.Installers
{
    internal class APMenuInstaller : Installer
    {
        public override void InstallBindings()
        {
            Container.BindInterfacesAndSelfTo<DatabaseManager>().AsSingle();
            Container.BindInterfacesAndSelfTo<CacheManager<Score>>().AsSingle();
            Container.BindInterfacesAndSelfTo<WhitelistBlacklistManager>().AsSingle();
            Container.BindInterfacesAndSelfTo<APIWrapper>().AsSingle();
            Container.BindInterfacesAndSelfTo<ScoreListManager>().AsSingle();
            Container.BindInterfacesAndSelfTo<ReplayManager>().AsSingle();
            Container.BindInterfacesAndSelfTo<APMenuFloatingScreen>().FromNewComponentAsViewController().AsSingle();
            // Edited by GPT-5 Codex Default 2026-05-20
            // Bind the three main-menu screens plus flow coordinator for AwayPlayer's filter UI.
            // This keeps the wide editor out of Beat Saber's single-screen mod settings pane.
            Container.BindInterfacesAndSelfTo<APAddFilterMenu>().FromNewComponentAsViewController().AsSingle();
            Container.BindInterfacesAndSelfTo<APMainMenu>().FromNewComponentAsViewController().AsSingle();
            Container.BindInterfacesAndSelfTo<APMapListMenu>().FromNewComponentAsViewController().AsSingle();
            //Container.BindInterfacesAndSelfTo<APSettingsMainViewController>().FromNewComponentAsViewController().AsSingle();
            Container.BindInterfacesAndSelfTo<APSettingsFlowCoordinator>().FromNewComponentOnNewGameObject().AsSingle();
            Container.BindInterfacesAndSelfTo<MenuButtonManager>().FromNewComponentAsViewController().AsSingle();
            Container.BindInterfacesAndSelfTo<ArgParser>().AsSingle();
        }
    }
}
