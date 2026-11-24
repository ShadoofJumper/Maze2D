using System;
using GameCore.MazeSolver;
using NUnit.Framework;
using UnityEngine;
public class MazeProtocolTests
{
    SolverState State() => new SolverState { moves = new[] { new MoveOption { id = "North", x = 1, y = 2 } } };
    [Test] public void RequestIsJsonAndContainsOnlyAvailableMoves()
    {
        var state = State();
        state.explored = new[] { new KnownCell { kind = "MAP_SENTINEL" } };
        state.recentActions = new[] { "HISTORY_SENTINEL" };
        state.moves[0].isExit = true;
        state.moves[0].visits = 12;
        state.moves[0].backtrack = true;
        var json = OllayaMazeClient.BuildRequest(state, "laya");
        StringAssert.Contains("Destination: exit.", json);
        StringAssert.DoesNotContain("MAP_SENTINEL", json);
        StringAssert.DoesNotContain("HISTORY_SENTINEL", json);
        StringAssert.DoesNotContain("\"moves\"", json);
        Assert.DoesNotThrow(() => JsonUtility.FromJson<Envelope>(json));
        StringAssert.Contains("\"North\"",json); StringAssert.DoesNotContain("\"South\"",json);
    }
    [TestCase(0, "never visited", "Destination: unvisited cell.")]
    [TestCase(1, "least-used connection", "Connection usage: lowest among these moves.")]
    public void RequestUsesRelevantQuestion(int visits, string question, string description)
    {
        var state = new SolverState
        {
            moves = new[]
            {
                new MoveOption { id = "North", visits = visits, traversals = 1 },
                new MoveOption { id = "East", visits = 3, traversals = 7 }
            }
        };
        var json = OllayaMazeClient.BuildRequest(state, "laya");
        StringAssert.Contains(question, json);
        StringAssert.Contains("\"North\":\"" + description + "\"", json);
        StringAssert.Contains("\"East\":", json);
    }

    [Serializable] public class Envelope { public string model; public string state; }
    [Test] public void AcceptsLegalChoice() => Assert.AreEqual("North",OllayaMazeClient.ParseResponse("{\"answers\":{\"action\":{\"type\":\"choice\",\"choice\":\"North\"}}}",State()));
    [TestCase("{}")]
    [TestCase("{\"answers\":{\"action\":{\"type\":\"choice\",\"choice\":\"South\"}}}")]
    public void RejectsInvalidChoice(string json) => Assert.Throws<InvalidOperationException>(() => OllayaMazeClient.ParseResponse(json,State()));
}
