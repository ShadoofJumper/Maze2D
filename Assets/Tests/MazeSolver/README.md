# MazeSolver

Runtime lives in GameCore and never uses AutoQA or QARunner. It is resolved from the gameplay SceneContext and runs only when RunAsync is called. IMazeDecisionModel can be replaced by a test double before a run.

Unity Test Runner:
- EditMode: MazeProtocolTests validates the choice protocol.
- PlayMode: MazeFlowTests covers lobby, configuration, a complete server-free flow, invalid replies, cancellation, and two real AI flows.
- Category MazeSolverAIIntegration requires http://127.0.0.1:11435/v1/systemone, model laya. An unavailable server fails the test.

FlowSteps exposes composable IEnumerator steps; NUnit tests do not invoke one another. Tests use real UI controls, restore saved score keys, and set seed 42. Dimensions are normalized by the existing generator (15x10 becomes 15x11). Results include the actual seed, requests, replies and movements in Test Runner output.

MazeSolverSettings configures endpoint, model, request/total/move deadlines and move budget. Defaults: 30s / 300s / 5s and 8 * actual width * actual height. Only current and adjacent cells are revealed to AI. There is no pathfinding fallback.

Validation: source compilation with the installed Unity C# compiler succeeded. Batch PlayMode execution could not complete while the project was open; no passing Unity test result is claimed. Run the tests in the existing Editor Test Runner before merging.
