using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameCore.Arena
{
    public enum ArenaFixture { Escape, ClearRoute }

    public static class ArenaFixtures
    {
        public static ArenaMatch Create(ArenaFixture fixture, int seed, ArenaRules rules)
        {
            // Rows are written from top to bottom. N marks an enemy spawn.
            var rows = fixture switch
            {
                ArenaFixture.Escape => new[] { "#######", "#######", "###E###", "##NPN##", "###.###", "###..##", "#######" },
                ArenaFixture.ClearRoute => new[] { "#######", "#..E..#", "###B###", "#N.P.N#", "###.###", "###..##", "#######" },
               _ => throw new ArgumentOutOfRangeException(nameof(fixture))
            };
            var layout = new ArenaTile[rows[0].Length, rows.Length];
            Vector2Int player = default, exit = default;
            var enemies = new List<Vector2Int>();
            for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < layout.GetLength(0); x++)
            {
                var cell = new Vector2Int(x, y);
                char tile = rows[rows.Length - y - 1][x];
                if (tile == 'P') player = cell;
                if (tile == 'E') exit = cell;
                if (tile == 'N') enemies.Add(cell);
                layout[x, y] = tile == '#' ? ArenaTile.Wall : tile == 'B' ? ArenaTile.Block : ArenaTile.Floor;
            }
            return new ArenaMatch(layout, player, exit, enemies, seed, rules);
        }
    }
}
