using AutoQA.UGUI;
using UnityEngine;
using UI.Screens;
using System;

namespace AutoQA.Maze2D
{
    public sealed class Maze2DQABootstrap : MonoBehaviour
    {
        public const string ShopScenarioId = "maze2d.shop-buy";
        public static Maze2DQABootstrap Instance { get; private set; }
        public RuntimeFacade Runtime { get; private set; }
        public QARunner Runner { get; private set; }
        public QAScenarioCatalog Catalog { get; private set; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ClearStatic()
        {
            Instance = null;
            MainMenuScreen.TestShopRequested = RunShopFromMenu;
            MainMenuScreen.TestShopRunning = false;
            MainMenuScreen.TestShopStatus = null;
        }

        public static Maze2DQABootstrap Ensure() => Instance ? Instance :
            new GameObject("Maze2D AutoQA").AddComponent<Maze2DQABootstrap>();

        static void RunShopFromMenu()
        {
            try { Ensure().StartRun(ShopScenarioId); }
            catch (Exception ex) { MainMenuScreen.TestShopStatus = ex.Message; }
        }

        public string StartRun(string scenarioId, QARunOverrides overrides = null, IDecisionPolicy policy = null,
            string requestedRunId = null)
        {
            var scenario = Catalog.Find(scenarioId);
            if (!scenario) throw new ArgumentException("Unknown AutoQA scenario: " + scenarioId);
            if (scenarioId != ShopScenarioId) return Runner.StartRun(scenario, overrides, policy, requestedRunId);
            if (Runner.GetRunStatus(Runner.ActiveRunId ?? "") is QARunStatus current && !current.IsTerminal)
                throw new InvalidOperationException("An AutoQA run is already active");

            SkinShop.BeginTest();
            var initialCount = SkinShop.OwnedCount;
            MainMenuScreen.TestShopRunning = true;
            MainMenuScreen.TestShopStatus = "Shop test running";
            Runner.RunCompleted += FinishShop;
            try
            {
                return Runner.StartRun(scenario, overrides, policy, requestedRunId, () =>
                {
                    var menu = FindFirstObjectByType<MainMenuScreen>();
                    return menu && menu.Shop && menu.Shop.IsOpen && !menu.Shop.IsConfirming &&
                        SkinShop.OwnedCount == initialCount + 1 && SkinShop.ActiveSkin >= 0 &&
                        !menu.Shop.CardVisible(SkinShop.ActiveSkin);
                });
            }
            catch
            {
                Runner.RunCompleted -= FinishShop;
                SkinShop.EndTest();
                MainMenuScreen.TestShopRunning = false;
                throw;
            }
        }

        void FinishShop(QARunStatus status)
        {
            Runner.RunCompleted -= FinishShop;
            SkinShop.EndTest();
            MainMenuScreen.TestShopRunning = false;
            MainMenuScreen.TestShopStatus = "Shop test: " + status.state + " (" + status.code + ")";
        }
        // Explicit opt-in: attach to a test entry scene or create from a test harness.
        void Awake()
        {
            if (Instance && Instance != this) { Destroy(gameObject); return; }
            Instance = this; DontDestroyOnLoad(gameObject);
            var adapter = new Maze2DAdapter();
            Runtime = new RuntimeFacade(new UGUIInteractionProvider(adapter, adapter), adapter, adapter);
            Runner = gameObject.AddComponent<QARunner>();
            Runner.Initialize(Runtime);
            Catalog = Resources.Load<QAScenarioCatalog>("AutoQA/Maze2DCatalog");
        }
        void OnDestroy()
        {
            if (Runner) Runner.Shutdown();
            Runtime?.Dispose(); Runtime = null;
            if (Instance == this) Instance = null;
        }
    }
}
