using System;
using GameCore.Controllers.MazeBuilder;
using GameCore.MazeSolver;
using NUnit.Framework;
using UnityEngine;

public class MazeProtocolTests
{
    [Serializable]
    sealed class Request
    {
        public string model;
        public RequestState state;
        public RequestQuestions questions;
    }

    [Serializable]
    sealed class RequestState
    {
        public Position position;
        public Neighbor[] moves;
        public string[] recentActions;
    }

    [Serializable]
    sealed class Position { public int x, y; }

    [Serializable]
    sealed class Neighbor
    {
        public string id, cellType;
        public int visits, traversals;
        public bool backtrack;
    }

    [Serializable]
    sealed class RequestQuestions { public RequestAction action; }

    [Serializable]
    sealed class RequestAction { public string type; }

    [Test]
    public void RequestContainsOnlyEligibleMovesAndCompactState()
    {
        var state = new SolverState
        {
            x = 1, y = 1, step = 8,
            moves = new[]
            {
                new MoveOption { id = "North", x = 1, y = 2, cellType = MazeCellType.Floor, visits = 2, traversals = 1, backtrack = true },
                new MoveOption { id = "East", x = 2, y = 1, cellType = MazeCellType.Exit },
                new MoveOption { id = "South", x = 1, y = 0, cellType = MazeCellType.Wall },
                new MoveOption { id = "West", x = 0, y = 1, cellType = MazeCellType.Wall }
            },
            recentActions = new[] { "West", "North", "East", "South" }
        };

        var settings = new MazeSolverSettings();
        var json = JevMazeClient.BuildRequest(state, settings.model);
        var request = JsonUtility.FromJson<Request>(json);
        Assert.AreEqual("jev-latest", request.model);
        Assert.AreEqual("choice", request.questions.action.type);
        StringAssert.Contains("\"criteria\":{\"North\":\"Move North\",\"East\":\"Move East\"}", json);
        StringAssert.DoesNotContain("\"step\"", json);
        StringAssert.DoesNotContain("\"explored\"", json);

        var sentState = request.state;
        Assert.AreEqual(1, sentState.position.x);
        Assert.AreEqual(1, sentState.position.y);
        Assert.AreEqual(4, sentState.moves.Length);
        Assert.AreEqual("North", sentState.moves[0].id);
        Assert.AreEqual("East", sentState.moves[1].id);
        Assert.AreEqual("Floor", sentState.moves[0].cellType);
        Assert.AreEqual("Exit", sentState.moves[1].cellType);
        Assert.AreEqual("Wall", sentState.moves[2].cellType);
        Assert.AreEqual("Wall", sentState.moves[3].cellType);
        Assert.AreEqual(2, sentState.moves[0].visits);
        Assert.AreEqual(1, sentState.moves[0].traversals);
        Assert.IsTrue(sentState.moves[0].backtrack);
        CollectionAssert.AreEqual(state.recentActions, sentState.recentActions);
    }

    [Test]
    public void RequestIncludesTheOnlyWalkableDirection()
    {
        var state = new SolverState
        {
            moves = new[]
            {
                new MoveOption { id = "North", cellType = MazeCellType.Wall },
                new MoveOption { id = "East", cellType = MazeCellType.Wall },
                new MoveOption { id = "South", cellType = MazeCellType.Wall },
                new MoveOption { id = "West", cellType = MazeCellType.Floor }
            }
        };
        StringAssert.Contains("\"criteria\":{\"West\":\"Move West\"}", JevMazeClient.BuildRequest(state, "jev-latest"));
    }

    [Test]
    public void AcceptsChoiceFromTypeSafeResponse()
    {
        const string json = "{\"model\":\"jev-latest\",\"answers\":{\"action\":{\"type\":\"choice\",\"choice\":\"North\"}}}";
        Assert.AreEqual("North", JevMazeClient.ParseResponse(json));
    }

    [TestCase("not JSON", "invalidJevResponse")]
    [TestCase("{}", "invalidModelChoice")]
    [TestCase("{\"answers\":{\"action\":{\"type\":\"choice\"}}}", "invalidModelChoice")]
    [TestCase("{\"answers\":{\"action\":{\"type\":\"noul\",\"choice\":\"North\"}}}", "invalidModelChoice")]
    public void RejectsInvalidTypeSafeResponse(string json, string reason)
    {
        Assert.AreEqual(reason, Assert.Throws<InvalidOperationException>(() => JevMazeClient.ParseResponse(json)).Message);
    }
}
