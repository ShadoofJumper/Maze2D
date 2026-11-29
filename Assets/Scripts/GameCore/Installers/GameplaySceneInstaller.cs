using GameCore.Arena;
using GameCore.Controllers;
using GameCore.Models;
using GameCore.Services;
using GameCore.Services.GameMechanicsService;
using UI.HUD;
using UnityEngine;
using Zenject;

namespace GameCore.Installers
{
    public class GameplaySceneInstaller : MonoInstaller
    {
        [SerializeField] private HUDView _hudView;
        [SerializeField] private SceneView _sceneView;
        [SerializeField] private ArenaRules _arenaRules = new ArenaRules();

        public override void InstallBindings()
        {
            Container.BindInstance(Instantiate(_sceneView));
            Container.BindInstance(Instantiate(_hudView));
            Container.BindInstance(_arenaRules);
            Container.Bind<GameSessionModel>().AsSingle();
            Container.BindInterfacesAndSelfTo<GameMechanicsService>().AsSingle();
            Container.BindInterfacesAndSelfTo<GameSessionService>().AsSingle().NonLazy();
            Container.BindInterfacesAndSelfTo<HUDController>().AsSingle().NonLazy();
            Container.BindInterfacesAndSelfTo<GameCore.MazeSolver.MazeSolver>().AsSingle();
        }
    }
}
