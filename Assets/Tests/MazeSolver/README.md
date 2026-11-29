# MazeSolver

MazeSolver runs from the gameplay SceneContext. The Maze QA menu is available
in Unity Editor and local Development Builds and offers offline and JEV runs.

## JEV setup

Create a Windows user environment variable named `JEV_API_KEY` with your existing
API key from https://console.typesafe.ai/keys, then restart Unity (and Rider or Unity Hub if it launches the
Editor). The Maze QA menu displays whether Unity can see the variable. Keep the
value in the environment, outside the Git checkout and Unity assets.

The JEV client uses TypeSafe's `https://api.typesafe.ai/v1/systemone`. The
default model is `jev-latest`. Each move starts with one Choice request. The
state includes all four adjacent cell types, local visit and traversal counts,
and up to four recent directions. JEV chooses among walkable directions and
is instructed to enter an adjacent exit or keep exploring. The Unity Console logs the request
and response bodies with the step number and HTTP status. Headers are omitted
and any literal occurrence of the key in a body is redacted.

## Verification

- EditMode `MazeProtocolTests` covers adjacent cell types, walkable directions, and
  response parsing.
- PlayMode `MazeFlowTests` covers the offline flow, an invalid direction,
  cancellation, and a JEV integration flow.
- Run the `MazeSolverAIIntegration` category separately with `JEV_API_KEY` set.
  It makes live requests that consume credits. The scenario requests a
  15×10 maze at seed 42 (normalized to 15×11) and requires a JEV decision for
  each move. The 5×5 scenario uses the offline decision model. Use the Console to
  inspect JEV calls and token usage returned by TypeSafe.

`MazeSolverSettings` configures model, request, run and movement deadlines, and
move budget. Defaults are 30s, 300s, 5s, and eight times the generated maze area.
