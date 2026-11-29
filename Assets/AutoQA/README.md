# Maze2D AutoQA integration

## JEV and the shop scenario

AutoQA and MazeSolver use the same TypeSafe Console key from `JEV_API_KEY`.
The key must be present when Unity starts. AutoQA calls
`https://api.typesafe.ai/v1/systemone` with `jev-latest` and reads `answers.action`.
In the open Editor, use `unity command autoqa run --scenario-id maze2d.shop-buy`
to run the shop scenario and `unity command autoqa status --run-id <id>` to check it.

Build with **Tools > AutoQA > Build Windows QA Player** or pass
`-batchmode -nographics -quit -executeMethod AutoQA.Maze2D.Editor.AutoQAPlayerVerification.BuildFromCommandLine`
to Unity with the project closed. The executable is `Temp/AutoQAPlayer/Maze2D.exe`.

- Launch the executable without arguments and click **TEST SHOP** in the main
  menu to run the scenario and see its status.
- To automate it outside Editor Play Mode, run from PowerShell:

  ```powershell
  $player = Start-Process Temp/AutoQAPlayer/Maze2D.exe -Wait -PassThru -ArgumentList @(
      '-batchmode', '-nographics', '--autoqa-scenario', 'maze2d.shop-buy',
      '--autoqa-goal', '"Open the Shop and confirm buying any available skin."'
  )
  $player.ExitCode
  ```

`--autoqa-goal` is optional. JEV chooses from currently available UGUI actions.
The shop scenario verifies the purchase, active skin, removed card and closed
confirmation in game state. Only `Passed` produces CLI exit code 0. It uses a fresh
in-memory shop profile for each run. Normal **SHOP** purchases persist locally.

Run artifacts are stored under `Application.persistentDataPath/AutoQA/Runs/<runId>`.
`jevUnauthorized` points to the key, and `jevCreditsRequired` points to the account
balance. The trace contains candidate selections and action results.

The sections below document earlier AutoQA iterations. Ollaya configuration and
its integration results are historical. JEV is the default decision policy.

Runtime package: Packages/com.maze2d.autoqa. Game-specific providers and fixtures
are under GameIntegration/Runtime. No QAContext descriptors are required or added
to the game scenes. The shared game description is Config/GAME_DESCRIPTION.md;
loading it into a model is deferred to the future Host.

For Jev arena runs, see [MazeSolver arena tests](../Tests/MazeSolver/README.md).

## Run the first scenario

1. Let Unity import/compile the package.
2. Open Assets/Scenes/MainMenuScene.unity and enter Play Mode.
3. Choose Tools > AutoQA > Run Maze2D Scenario (Play Mode).
4. The harness reloads MainMenuScene, creates an explicitly opted-in persistent
   bootstrap, opens Lobby, sets width=8/height=7/seed=42 and starts gameplay.
5. Console reports success only after the game initialization signal and the
   configured-parameter oracle pass. Every wait has a 15-second deadline.

Alternatively run AutoQA.Maze2D.Tests in the Test Runner PlayMode tab, or use
Tools > AutoQA > Tests > Run PlayMode to run all AutoQA PlayMode tests. This test
changes the active scene. The bootstrap is not automatically enabled in normal
play or production. An explicitly created instance exposes Runtime for manual
capture/execution and survives scene changes until destroyed or Play Mode ends.
Do not launch multiple scenario runs concurrently.

Game integration reads existing private UI references through a cached,
type-checked GameFieldReader; no QA public accessors are needed in game views.
Missing or renamed fields fail explicitly through Observer diagnostics. The
adapter uses a game-specific scale-animation heuristic for UI readiness, and
checks the existing player controller, player view and camera for gameplay
startup. These checks are not a universal initialization guarantee.
link.xml preserves the reflected fields for Player stripping; an actual IL2CPP
build has not been verified. It obtains game services from their
existing Zenject containers without introducing Zenject into the package.
The current oracle verifies gameplay startup, not solving the maze.

## Verification in this implementation session

Compiled Core, UGUI, the modified UI assembly, the complete game runtime sources,
and package test assemblies with Unity's bundled Roslyn compiler against this
project's Unity/reference assemblies. No compilation errors; existing game
warnings remain. Runtime sources were compiled without UNITY_EDITOR.

Unity batch mode refused to open the project because it is already open in the
Editor. Tests were subsequently launched inside that Editor through its Test
Runner API. The initial seven EditMode tests passed, and the real Maze2D
end-to-end PlayMode scenario passed without descriptors. The separate UGUI test
initially failed because it also matched controls from the loaded game scene;
its assertions now explicitly select the fixture targets. That correction and
two additional EditMode cases compile, but their final Editor rerun remains
pending. The recorded initial results are in Temp/AutoQA-EditMode-Editor.xml
and Temp/AutoQA-PlayMode-Editor.xml. A full Player build has not been run.

Use Tools > AutoQA > Tests to rerun the final tests. The helper writes XML to
the paths above and does not start tests automatically.

## In-process QA Runner

Runner lives inside Unity (Editor or Player); local Ollaya chooses the next action
through IDecisionPolicy. No external Host controls the loop.

The included Resources/AutoQA/Maze2DCatalog references the maze2d.start-game
scenario and its QARunConfig. Create additional assets using Create > AutoQA.
A scenario contains a goal, testData JSON TextAsset, gameDescription TextAsset,
run config and success-check keys. It contains no ordered actions or click targets.
The game adapter maps testData parameters to valid input candidates. Success
is determined by configured oracle check keys, never just by completing steps.

For a future menu button, create/find Maze2DQABootstrap and call:

```csharp
var id = bootstrap.Runner.StartRun(bootstrap.Catalog.Find("maze2d.start-game"),
    new QARunOverrides { actionDelaySeconds = 2, totalTimeoutSeconds = 180 });
bootstrap.Runner.SetActionDelay(id, 0); // change tempo during a run
bootstrap.Runner.CancelRun(id);
var status = bootstrap.Runner.GetRunStatus(id);
```

The bootstrap is explicit opt-in. Only one run is accepted at a time. Each run
reloads its initial scene and owns a fresh QA session. Production gameplay does
not start a test automatically. The included Resources catalog is intentionally
available in Player. AutoQAPlayerSmoke is an explicit test-only entry component;
do not attach it to normal game scenes (it exits the application on completion).

Waiting readiness/oracle captures run immediately and then at one-second real
intervals. Necessary captures before actions and Executor validation are separate.
Action delay defaults to zero and measures from completion of the previous action;
readiness time overlaps the delay. Changing tempo does not change Time.timeScale.
The total run deadline includes pacing. All waits use real time, including when
the game is paused. Cancellation cannot interrupt/undo a synchronous callback.

With the Unity CLI connected to this project:

```text
unity command autoqa run --scenario-id maze2d.start-game --delay 2 --timeout 180
unity command autoqa status --run-id <returned-id>
unity command autoqa cancel --run-id <returned-id>
```

Run enters Play Mode when needed. Status/cancel work against the runtime; the
last CLI status is retained in Editor SessionState after leaving Play Mode.
Pending start requests survive entering Play Mode/domain reload. The scenario
catalog is the allowlist; arbitrary asset paths are not accepted.

Trace JSONL and summary.json are written under
Application.persistentDataPath/AutoQA/Runs/<runId>. Each trace record contains a
type, elapsedSeconds and a JSON payload string. A run reports Passed, Failed,
TimedOut, Cancelled or Error with a reason code. A trace failure is an Error.

AutoQAPlayerVerification.Build() builds a development Windows smoke Player into
Temp/AutoQAPlayer using a temporary test scene and restores the Editor scene setup.
It refuses dirty scenes. Run that Player to exercise the same SO scenario.

## Runner validation (2026-11-22)

Unity Editor compilation passed. AutoQA EditMode: 12/12 passed; PlayMode: 4/4
passed, including the real Maze2D scenario, one-second busy polling, cancellation,
and adjustable action pacing with timeScale=0. CLI run/status passed from Edit
Mode using a 0.2-second override (five completed actions, oraclePassed).
A development Windows Mono Player built successfully and ran headlessly through
the same SO scenario: oraclePassed, five actions, process exit code 0.
IL2CPP and device builds were not tested. Editor/Player verification artifacts
are under Temp; runtime run artifacts are under persistentDataPath as above.

## Goal-driven scenarios and local Ollaya

Maze2DStartGame has a text goal and references Maze2DParameters.json (width,
height, seed). Change that file or reference another JSON TextAsset to test other
parameters. Maze2DAdapter validates ranges and uses the same requested values for
UI candidates and the gameplay oracle; no 8/7/2 constants remain in the adapter.
Already satisfied input values do not produce redundant setValue candidates.

LocalOllaya settings reference the verified installed API:
http://127.0.0.1:11435/v1/systemone, model laya. Ollaya must be running and the model
available on the machine hosting the Player/Editor. A remote device needs a
reachable configured endpoint; localhost refers to that device itself.

Every decision sends goal, test data, game description, current observation and
bounded recent results. A choice question offers only current action IDs. The
response is checked against that exact candidate set. Model, confidence and raw
response are traced. Unavailable services, invalid decisions and timeouts produce
explicit errors; there is no fallback to an authored route. FixedSequencePolicy
is retained solely as an explicitly injected test double for Runner tests.

Runner temporarily enables runInBackground for its run and restores it afterward.
It does not change timeScale. SO config owns endpoint/model settings and decision
timeout; the included local config allows 30 seconds for a cold model decision.

### Current model-driven validation

The goal/data migration replaces the earlier fixed-route acceptance results.
The installed Ollaya API is verified with real HTTP decisions; it requires at
least two choices, so requests include an explicit __no_action__ refusal option.
The adapter sends a compact projection to fit laya's limited context, retaining
full observations in trace. No local service installation/model changes were made.

15 EditMode tests pass. Runner pacing/polling and UGUI regressions pass. The real
OllayaIntegration acceptance test currently FAILS: installed laya:en selects Play
before changing the requested fields. The oracle correctly reports oracleFailed;
this is a model decision-quality limitation, not a successful QA run. The same
field-selection probe with the already installed laya:multilingual also selected
Play prematurely; it was not substituted as the configured model. Model selection
remains editable in LocalOllaya. There is no scripted fallback or hidden route.

Final runtime verification: the alternate 9x6/3 data integration test passes with
an explicitly injected test policy, confirming fixtures/oracle are data-driven.
PlayMode: 4 passed, 1 failed (the real OllayaIntegration goal acceptance above).

The updated development Windows Player also builds and reaches the real Ollaya
service successfully. Its model-driven smoke test exits 1 with Failed/oracleFailed
(two executed actions), matching the Editor model-quality failure. Earlier Player
exit-0 results above refer to the previous fixed-route implementation.

## Manual visual assessment (current behavior)

Automatic game success/failure judgement is removed. QAScenario no longer has
successChecks; Maze2DAdapter no longer implements configuredGameplay or compares
final game parameters. Runner ignores observation checks for run termination.
Readiness remains solely to avoid acting during scene/UI initialization.

Observe the game visually and stop through CancelRun or the CLI cancel command.
Configure delayBetweenActionsSeconds in Maze2DRunConfig (and increase total timeout
for slow observation). Runner does not change the configured delay.
Completed means a policy finished its work; Stopped means no next action is
available or the model declined to choose. Neither means the test passed.
Technical errors and time/step limits still stop a run. The neutral terminal
states preserve the final scene for manual inspection. Earlier automatic-oracle
validation results in this document describe historical behavior only.
