using System;
using System.Linq;
using GameCore.Arena;
using GameCore.MazeSolver;
using NUnit.Framework;
using UnityEngine;

public class MazeProtocolTests
{
    [Test]
    public void RequestContainsLegalActionsAndArenaState()
    {
        var match = ArenaFixtures.Create(ArenaFixture.Escape, 42, new ArenaRules());
        var state = new SolverState(match, new[] { "wait" });
        var json = JevMazeClient.BuildRequest(state, "test-model");

        Assert.That(state.Actions.Keys, Is.EquivalentTo(new[] { "move_down", "move_left", "move_right", "place_bomb", "wait" }));
        Assert.That(state.Situation, Is.EqualTo("enemy"));
        StringAssert.Contains("\"type\":\"choice\"", json);
        StringAssert.Contains("\"map\"", json);
        StringAssert.Contains("\"exitOpen\":false", json);
        StringAssert.Contains("\"recentActions\":[\"wait\"]", json);
    }

    [Test]
    public void ImminentBlastChangesQuestionWithoutRemovingRiskyActions()
    {
        var match = ArenaFixtures.Create(ArenaFixture.Escape, 42, new ArenaRules());
        match.Advance(ArenaAction.PlaceBomb);
        match.Advance(ArenaAction.Down);
        match.Advance(ArenaAction.Down);
        while (match.Tick < 11) match.Advance(ArenaAction.Wait);
        var state = new SolverState(match, Array.Empty<string>());

        Assert.That(state.Situation, Is.EqualTo("blast"));
        Assert.That(state.Actions, Contains.Key("wait"));
        Assert.That(state.Actions, Contains.Key("move_up"));
        Assert.That(state.Actions, Contains.Key("move_right"));
        var json = JevMazeClient.BuildRequest(state, "test-model");
        StringAssert.Contains("Escape the upcoming blast", json);
        StringAssert.Contains("\"wait\":{\"destination\":{\"x\":3,\"y\":1},\"ticksUntilBlast\":1,\"hitNextTick\":true}", json);
        StringAssert.Contains("\"move_right\":{\"destination\":{\"x\":4,\"y\":1},\"ticksUntilBlast\":null,\"hitNextTick\":false}", json);
    }

    [Test]
    public void AcceptsTypeSafeChoice()
    {
        const string json = "{\"answers\":{\"action\":{\"type\":\"choice\",\"choice\":\"wait\"}}}";
        Assert.That(JevMazeClient.ParseResponse(json), Is.EqualTo("wait"));
        Assert.That(new MazeSolverSettings().model, Is.EqualTo("jev-latest"));
    }

    [TestCase("bad json", "invalidJevResponse")]
    [TestCase("{}", "invalidModelChoice")]
    [TestCase("{\"answers\":{\"action\":{\"type\":\"noul\",\"choice\":\"wait\"}}}", "invalidModelChoice")]
    public void RejectsInvalidResponses(string json, string reason)
    {
        Assert.That(Assert.Throws<InvalidOperationException>(() => JevMazeClient.ParseResponse(json)).Message,
            Is.EqualTo(reason));
    }

    [Test]
    public void BombBlocksReentryAndChainsThroughOpenCells()
    {
        var tiles = new ArenaTile[7, 7];
        tiles[3, 3] = ArenaTile.Block;
        tiles[2, 1] = ArenaTile.Wall;
        var match = new ArenaMatch(tiles, new Vector2Int(2, 2), new Vector2Int(6, 6),
            Array.Empty<Vector2Int>(), 42, new ArenaRules());
        match.Advance(ArenaAction.PlaceBomb);
        match.Advance(ArenaAction.Right);
        Assert.That(match.CanAct(ArenaAction.Left), Is.False);
        match.Advance(ArenaAction.PlaceBomb);
        match.Advance(ArenaAction.Right);
        match.Advance(ArenaAction.Up);

        var forecast = match.ForecastIgnitions().ToLookup(entry => entry.Cell);
        Assert.That(forecast[new Vector2Int(3, 3)], Is.EquivalentTo(new[] { (new Vector2Int(3, 3), 12) }));
        Assert.That(forecast.Contains(new Vector2Int(3, 4)), Is.False);
        Assert.That(forecast.Contains(new Vector2Int(2, 1)), Is.False);
        while (match.Tick < 12) match.Advance(ArenaAction.Wait);
        Assert.That(match.Bombs, Is.Empty);
        Assert.That(match.Tile(new Vector2Int(3, 3)), Is.EqualTo(ArenaTile.Floor));
        Assert.That(match.Flames.ContainsKey(new Vector2Int(4, 2)), Is.True);
        Assert.That(match.Outcome, Is.EqualTo(ArenaOutcome.Playing));
    }

    [Test]
    public void EnemyContactAndTimeoutConcludeTheMatch()
    {
        var contact = ArenaFixtures.Create(ArenaFixture.Escape, 42, new ArenaRules());
        contact.Advance(ArenaAction.Left);
        Assert.That(contact.Outcome, Is.EqualTo(ArenaOutcome.Contact));

        var timeout = new ArenaMatch(new ArenaTile[5, 5], Vector2Int.zero, Vector2Int.one,
            Array.Empty<Vector2Int>(), 42, new ArenaRules { timeSeconds = 1 });
        for (int i = 0; i < 4; i++) timeout.Advance(ArenaAction.Wait);
        Assert.That(timeout.Outcome, Is.EqualTo(ArenaOutcome.TimeExpired));
        Assert.That(timeout.Advance(ArenaAction.Wait), Is.False);
    }

    [TestCase(ArenaFixture.Escape)]
    [TestCase(ArenaFixture.ClearRoute)]
    public void FixedArenasAllowBlastEscapeAndVictory(ArenaFixture fixture)
    {
        var match = ArenaFixtures.Create(fixture, 42, new ArenaRules());
        Assert.That(match.Advance(ArenaAction.PlaceBomb), Is.True);
        Assert.That(match.Advance(ArenaAction.Down), Is.True);
        Assert.That(match.Advance(ArenaAction.Down), Is.True);
        Assert.That(match.Advance(ArenaAction.Right), Is.True);
        for (int tick = 4; tick < 14; tick++)
            Assert.That(match.Advance(ArenaAction.Wait), Is.True);

        Assert.That(match.ExitOpen, Is.True);
        Assert.That(match.Advance(ArenaAction.Left), Is.True);
        while (match.Player != match.Exit)
            Assert.That(match.Advance(ArenaAction.Up), Is.True);
        Assert.That(match.Outcome, Is.EqualTo(ArenaOutcome.Won));
    }

    [Test]
    public void SameSeedReproducesArenaAndNpcMovement()
    {
        var first = ArenaMatch.Generate(14, 10, 42, new ArenaRules());
        var second = ArenaMatch.Generate(14, 10, 42, new ArenaRules());
        for (int x = 0; x < first.Width; x++)
        for (int y = 0; y < first.Height; y++)
            Assert.That(first.Tile(new Vector2Int(x, y)), Is.EqualTo(second.Tile(new Vector2Int(x, y))));
        for (int i = 0; i < 24; i++)
        {
            first.Advance(ArenaAction.Wait);
            second.Advance(ArenaAction.Wait);
            for (int j = 0; j < first.Enemies.Count; j++)
                Assert.That(first.Enemies[j].Cell, Is.EqualTo(second.Enemies[j].Cell));
            Assert.That(first.Outcome, Is.EqualTo(second.Outcome));
        }
    }
}
