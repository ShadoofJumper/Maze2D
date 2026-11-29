# MazeSolver arena tests

**Arena QA** reports whether the running Unity process can see `JEV_API_KEY`. Set it to your existing TypeSafe Console key and restart Unity after changing it. MazeSolver uses `https://api.typesafe.ai/v1/systemone` with the default model `jev-latest`.

## Run the live Jev test

In **Window → General → Test Runner → PlayMode**, select `MazeFlowTests.LiveJevPlaysLargestArena` and run that test individually. It loads the main menu, opens the lobby, sets the production maximum dimensions and seed 42, then starts the generated arena. The lobby accepts 20 × 15 and the grid generator rounds the width up to 21.

To launch the test from PowerShell with Unity closed for this project:

```powershell
$unity = 'C:\Program Files\Unity\Hub\Editor\6000.3.10f1\Editor\Unity.exe'
& $unity -projectPath "$PWD" -runTests -testPlatform PlayMode `
  -testFilter '^MazeSolverTests\.MazeFlowTests\.LiveJevPlaysLargestArena$' `
  -testResults "$PWD\Temp\JevPlayMode.xml" -logFile "$PWD\Temp\JevPlayMode.log"
```

Run the command from the project root. Add `-batchmode -nographics` to run without the editor window.

Jev chooses one action per simulated tick. A victory or an in-game defeat counts as a completed test. Invalid choices, API failures, and solver timeouts fail the test. The Console and test log report the outcome, actions, request count, and latency. The test is explicit because it consumes Jev credits, and it skips if Unity cannot see the key.

## Offline checks

- **Edit Mode** `MazeProtocolTests` covers action filtering, TypeSafe response parsing, seeded NPC movement, timed hazards, and scripted victory on the escape and route fixtures.
- **Play Mode** `MazeFlowTests` covers scene flow, victory, defeat, restart, invalid choices, and cancellation on the largest arena with stubbed Jev responses.
