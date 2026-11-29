#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using UI.Screens;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GameCore.MazeSolver
{
    public sealed class MazeScenarioMenu : MonoBehaviour
    {
        CancellationTokenSource run;
        bool expanded;
        string status = "Ready";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            var host = new GameObject("Maze scenarios");
            DontDestroyOnLoad(host);
            host.AddComponent<MazeScenarioMenu>();
        }

        void OnGUI()
        {
            var previous = GUI.matrix;
            float scale = Mathf.Max(1, Screen.width / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            GUILayout.BeginArea(new Rect(12, 12, Mathf.Min(380, Screen.width / scale - 24), Screen.height / scale - 24));
            if (GUILayout.Button(expanded ? "Hide Maze QA" : "Maze QA")) expanded = !expanded;
            if (expanded)
            {
                GUILayout.Label(status);
                GUILayout.Label(JevMazeClient.IsConfigured
                    ? "JEV API key configured"
                    : "Set JEV_API_KEY to your TypeSafe Console key and restart Unity");
                if (run != null)
                {
                    if (GUILayout.Button("Cancel")) run.Cancel();
                }
                else
                {
                    if (GUILayout.Button("Full 5 x 5 (offline)")) StartFull(5, 5, 1, false);
                    if (GUILayout.Button("Full 5 x 5 (JEV)")) StartFull(5, 5, 1, true);
                    if (GUILayout.Button("Full 15 x 10 (JEV)")) StartFull(15, 10, 2, true);
                    if (SceneManager.GetActiveScene().name == GameConstants.GamePlayScene
                        && FlowSteps.Visible<UI.Popups.EndGamePopup>() == null
                        && GUILayout.Button("Solve current maze (JEV)"))
                    {
                        StartScenario((steps, token, settings) => steps.SolveGameplay(true, token, settings));
                    }
                }
            }
            GUILayout.EndArea();
            GUI.matrix = previous;
        }

        void StartFull(int width, int height, int exits, bool real)
        {
            StartScenario((steps, token, settings) => FullFromMenu(steps, width, height, exits, real, token, settings));
        }

        static IEnumerator FullFromMenu(FlowSteps steps, int width, int height, int exits, bool real,
            CancellationToken token, MazeSolverSettings settings)
        {
            yield return SceneManager.LoadSceneAsync(GameConstants.MainMenuScene);
            token.ThrowIfCancellationRequested();
            yield return steps.Full(width, height, exits, real, token, settings);
        }

        void StartScenario(Func<FlowSteps, CancellationToken, MazeSolverSettings, IEnumerator> scenario)
        {
            run = new CancellationTokenSource();
            status = "Running...";
            var steps = new FlowSteps { Report = message => Debug.Log(message) };
            StartCoroutine(Execute(scenario(steps, run.Token, new MazeSolverSettings())));
        }

        IEnumerator Execute(IEnumerator scenario)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(scenario);
            try
            {
                while (stack.Count > 0)
                {
                    var current = stack.Peek();
                    object instruction;
                    try
                    {
                        run.Token.ThrowIfCancellationRequested();
                        if (!current.MoveNext())
                        {
                            (stack.Pop() as IDisposable)?.Dispose();
                            continue;
                        }

                        instruction = current.Current;
                    }
                    catch (Exception error)
                    {
                        status = run.IsCancellationRequested ? "Cancelled" : "Failed: " + error.Message;
                        yield break;
                    }

                    if (instruction is IEnumerator child) stack.Push(child);
                    else yield return instruction;
                }
                status = run.IsCancellationRequested ? "Cancelled" : "Passed";
            }
            finally
            {
                run.Cancel();
                while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose();
                run.Dispose();
                run = null;
            }
        }
    }
}
#endif
