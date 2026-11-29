using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GameCore.Arena
{
    public enum ArenaTile { Floor, Wall, Block }
    public enum ArenaOutcome { Playing, Won, Explosion, Contact, TimeExpired }
    public enum ArenaAction { Wait, Up, Down, Left, Right, PlaceBomb }

    [Serializable]
    public sealed class ArenaRules
    {
        [Min(1)] public int timeSeconds = 120;
        [Min(0.5f)] public float fuseSeconds = 3;
        [Min(1)] public int radius = 2;
        [Min(1)] public int capacity = 2;
    }

    public sealed class ArenaMatch
    {
        public const float TickSeconds = 0.25f;
        private static readonly Vector2Int[] Directions =
            { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };

        public readonly struct Bomb
        {
            public Vector2Int Cell { get; }
            public int DetonatesAt { get; }

            public Bomb(Vector2Int cell, int detonatesAt)
            {
                Cell = cell;
                DetonatesAt = detonatesAt;
            }
        }

        public sealed class Enemy
        {
            public Vector2Int Cell { get; internal set; }
            public Vector2Int Direction { get; internal set; }
            public bool Alive { get; internal set; } = true;

            internal Enemy(Vector2Int cell) { Cell = cell; }
        }

        private readonly ArenaTile[,] tiles;
        private readonly System.Random random;
        private readonly int fuseTicks, limitTicks, radius, capacity;
        private readonly List<Bomb> bombs = new();
        private readonly Dictionary<Vector2Int, int> flames = new();
        private readonly Enemy[] enemies;

        public int Width => tiles.GetLength(0);
        public int Height => tiles.GetLength(1);
        public int Seed { get; }
        public int Tick { get; private set; }
        public int Steps { get; private set; }
        public int RemainingTicks => Mathf.Max(0, limitTicks - Tick);
        public int FuseTicks => fuseTicks;
        public int Radius => radius;
        public int Capacity => capacity;
        public Vector2Int Player { get; private set; }
        public Vector2Int Exit { get; }
        public IReadOnlyList<Bomb> Bombs { get; }
        public IReadOnlyDictionary<Vector2Int, int> Flames { get; }
        public IReadOnlyList<Enemy> Enemies { get; }
        public int LivingEnemies => enemies.Count(enemy => enemy.Alive);
        public bool ExitOpen => LivingEnemies == 0;
        public ArenaOutcome Outcome { get; private set; }

        public ArenaMatch(ArenaTile[,] layout, Vector2Int start, Vector2Int exit,
            IEnumerable<Vector2Int> enemyCells, int seed, ArenaRules rules)
        {
            tiles = (ArenaTile[,])layout.Clone();
            Player = start;
            Exit = exit;
            Seed = seed;
            random = new System.Random(seed);
            enemies = enemyCells.Select(cell => new Enemy(cell)).ToArray();
            Enemies = Array.AsReadOnly(enemies);
            Bombs = bombs.AsReadOnly();
            Flames = new System.Collections.ObjectModel.ReadOnlyDictionary<Vector2Int, int>(flames);
            fuseTicks = Mathf.Max(2, Mathf.CeilToInt(rules.fuseSeconds / TickSeconds));
            limitTicks = Mathf.Max(1, Mathf.CeilToInt(rules.timeSeconds / TickSeconds));
            radius = Mathf.Max(1, rules.radius);
            capacity = Mathf.Max(1, rules.capacity);
        }

        public static ArenaMatch Generate(int width, int height, int seed, ArenaRules rules)
        {
            width = Mathf.Max(5, width);
            height = Mathf.Max(5, height);
            width |= 1;
            height |= 1;
            var layout = new ArenaTile[width, height];
            var random = new System.Random(seed);
            bool hasBlocks = false;
            // Keep the inner perimeter open. All remaining floor or block cells connect to it.
            for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
            {
                if (x == 0 || y == 0 || x == width - 1 || y == height - 1 ||
                    (x % 2 == 0 && y % 2 == 0))
                    layout[x, y] = ArenaTile.Wall;
                else if (x > 1 && x < width - 2 && y > 1 && y < height - 2 && random.Next(100) < 55)
                {
                    layout[x, y] = ArenaTile.Block;
                    hasBlocks = true;
                }
            }

            if (!hasBlocks) layout[2, 2] = ArenaTile.Block;

            return new ArenaMatch(layout, new Vector2Int(1, 1), new Vector2Int(width - 2, height - 2),
                new[] { new Vector2Int(width - 2, 1), new Vector2Int(1, height - 2) }, seed, rules);
        }

        public ArenaTile Tile(Vector2Int cell) =>
            cell.x >= 0 && cell.y >= 0 && cell.x < Width && cell.y < Height
                ? tiles[cell.x, cell.y] : ArenaTile.Wall;

        public bool CanAct(ArenaAction action)
        {
            if (Outcome != ArenaOutcome.Playing) return false;
            if (action == ArenaAction.Wait) return true;
            if (action == ArenaAction.PlaceBomb)
                return bombs.Count < capacity && !HasBomb(Player);
            return action >= ArenaAction.Up && action <= ArenaAction.Right &&
                   IsPassable(Destination(action), true);
        }

        public Vector2Int Destination(ArenaAction action) =>
            action >= ArenaAction.Up && action <= ArenaAction.Right
                ? Player + Directions[(int)action - (int)ArenaAction.Up] : Player;
        private bool HasBomb(Vector2Int cell) => bombs.Exists(bomb => bomb.Cell == cell);
        private bool IsPassable(Vector2Int cell, bool player) =>
            Tile(cell) == ArenaTile.Floor && !HasBomb(cell) && (!player || cell != Exit || ExitOpen);

        public bool Advance(ArenaAction action)
        {
            if (!CanAct(action)) return false;
            var previous = Player;
            if (action == ArenaAction.PlaceBomb)
                bombs.Add(new Bomb(Player, Tick + fuseTicks));
            else if (action != ArenaAction.Wait)
            {
                Player = Destination(action);
                Steps++;
            }

            Tick++;
            foreach (var cell in flames.Where(pair => pair.Value <= Tick).Select(pair => pair.Key).ToArray())
                flames.Remove(cell);

            bool contact = MoveEnemies(previous);
            var ignition = ResolveExplosions(tiles, bombs, Tick);
            foreach (var cell in ignition)
                flames[cell] = Tick + 2;
            foreach (var enemy in enemies)
                if (enemy.Alive && flames.ContainsKey(enemy.Cell)) enemy.Alive = false;

            if (flames.ContainsKey(Player)) Outcome = ArenaOutcome.Explosion;
            else if (contact) Outcome = ArenaOutcome.Contact;
            else if (RemainingTicks == 0) Outcome = ArenaOutcome.TimeExpired;
            else if (Player == Exit && ExitOpen) Outcome = ArenaOutcome.Won;
            return true;
        }

        private bool MoveEnemies(Vector2Int previousPlayer)
        {
            bool contact = false;
            foreach (var enemy in enemies)
            {
                if (!enemy.Alive) continue;
                var previous = enemy.Cell;
                if (Tick % 2 == 0)
                {
                    var choices = Directions.Where(dir => IsPassable(previous + dir, false)).ToList();
                    if (choices.Count > 1) choices.Remove(-enemy.Direction);
                    if (choices.Count > 0)
                    {
                        enemy.Direction = choices[random.Next(choices.Count)];
                        enemy.Cell += enemy.Direction;
                    }
                }
                contact |= Player == enemy.Cell || (Player == previous && previousPlayer == enemy.Cell);
            }
            return contact;
        }

        public IEnumerable<(Vector2Int Cell, int Tick)> ForecastIgnitions()
        {
            if (bombs.Count == 0) yield break;
            var projectedTiles = (ArenaTile[,])tiles.Clone();
            var pending = new List<Bomb>(bombs);
            while (pending.Count > 0)
            {
                int tick = pending.Min(bomb => bomb.DetonatesAt);
                foreach (var cell in ResolveExplosions(projectedTiles, pending, tick))
                    yield return (cell, tick);
            }
        }

        private HashSet<Vector2Int> ResolveExplosions(ArenaTile[,] terrain, List<Bomb> pending, int tick)
        {
            var queue = new Queue<Bomb>(pending.Where(bomb => bomb.DetonatesAt <= tick));
            var ignited = new HashSet<Vector2Int>();
            var destroyed = new HashSet<Vector2Int>();
            while (queue.Count > 0)
            {
                var bomb = queue.Dequeue();
                if (!pending.Remove(bomb)) continue;
                ignited.Add(bomb.Cell);
                foreach (var dir in Directions)
                for (int distance = 1; distance <= radius; distance++)
                {
                    var cell = bomb.Cell + dir * distance;
                    if (cell.x < 0 || cell.y < 0 || cell.x >= Width || cell.y >= Height) break;
                    var tile = terrain[cell.x, cell.y];
                    if (tile == ArenaTile.Wall) break;
                    ignited.Add(cell);
                    if (tile == ArenaTile.Block)
                    {
                        destroyed.Add(cell);
                        break;
                    }
                    int chained = pending.FindIndex(other => other.Cell == cell);
                    if (chained >= 0) queue.Enqueue(pending[chained]);
                }
            }
            foreach (var cell in destroyed) terrain[cell.x, cell.y] = ArenaTile.Floor;
            return ignited;
        }
    }
}
