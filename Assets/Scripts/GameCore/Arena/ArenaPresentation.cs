using System;
using System.Collections.Generic;
using GameCore.Controllers;
using GameCore.Controllers.MazeBuilder;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GameCore.Arena
{
    public sealed class ArenaPresentation : IDisposable
    {
        private readonly Transform root;
        private readonly Transform player;
        private readonly int spriteLayer;
        private readonly Sprite square;
        private readonly Sprite circle;
        private readonly List<SpriteRenderer> markers = new();
        private int usedMarkers;

        public ArenaPresentation(SceneView scene, ArenaMatch match)
        {
            root = new GameObject("Arena sprites").transform;
            root.SetParent(scene.transform);
            player = scene.CreatePlayerView().transform;
            player.SetParent(root);
            var playerRenderer = player.GetComponentInChildren<SpriteRenderer>();
            if (UI.Screens.SkinShop.ActiveColor is Color tint) playerRenderer.color = tint;
            spriteLayer = playerRenderer.sortingLayerID;
            playerRenderer.sortingOrder = 2;
            square = MakeSprite(false);
            circle = MakeSprite(true);

            scene.ClearMaze();
            for (int x = 0; x < match.Width; x++)
            for (int y = 0; y < match.Height; y++)
            {
                var type = match.Tile(new Vector2Int(x, y)) == ArenaTile.Wall ? MazeCellType.Wall : MazeCellType.Floor;
                scene.CreateMazeCell(new MazeCell(x, y, type));
            }

            var camera = Camera.main;
            if (camera)
            {
                camera.transform.position = new Vector3(match.Width * 0.5f, match.Height * 0.5f, camera.transform.position.z);
                camera.orthographicSize = Mathf.Max(match.Height, match.Width / camera.aspect) * 0.55f;
            }
        }

        public void Draw(ArenaMatch match)
        {
            usedMarkers = 0;
            player.position = World(match.Player);
            for (int x = 0; x < match.Width; x++)
            for (int y = 0; y < match.Height; y++)
            {
                var cell = new Vector2Int(x, y);
                if (match.Tile(cell) == ArenaTile.Block)
                    Mark(cell, square, new Color(0.62f, 0.36f, 0.18f), 0.93f, 1);
            }
            Mark(match.Exit, square, match.ExitOpen ? Color.green : Color.gray, 0.72f, 1);
            foreach (var bomb in match.Bombs) Mark(bomb.Cell, circle, Color.black, 0.60f, 3);
            foreach (var enemy in match.Enemies)
                if (enemy.Alive) Mark(enemy.Cell, square, new Color(0.62f, 0.18f, 0.85f), 0.66f, 3);
            foreach (var flame in match.Flames)
                Mark(flame.Key, square, new Color(1f, 0.42f, 0.04f, 0.83f), 0.92f, 4);
            for (int i = usedMarkers; i < markers.Count; i++) markers[i].enabled = false;
        }

        private void Mark(Vector2Int cell, Sprite sprite, Color color, float size, int order)
        {
            if (usedMarkers == markers.Count)
            {
                var renderer = new GameObject("Arena marker").AddComponent<SpriteRenderer>();
                renderer.transform.SetParent(root);
                renderer.sortingLayerID = spriteLayer;
                markers.Add(renderer);
            }
            var marker = markers[usedMarkers++];
            marker.transform.position = World(cell);
            marker.transform.localScale = new Vector3(size, size, 1);
            marker.sprite = sprite;
            marker.color = color;
            marker.sortingOrder = order;
            marker.enabled = true;
        }

        private static Vector3 World(Vector2Int cell) => new Vector3(cell.x + 0.5f, cell.y + 0.5f, 0);

        private static Sprite MakeSprite(bool round)
        {
            const int size = 32;
            var texture = new Texture2D(size, size) { filterMode = FilterMode.Point };
            for (int x = 0; x < size; x++)
            for (int y = 0; y < size; y++)
            {
                var offset = new Vector2(x + 0.5f, y + 0.5f) - Vector2.one * (size / 2f);
                texture.SetPixel(x, y, !round || offset.sqrMagnitude <= size * size / 4f ? Color.white : Color.clear);
            }
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        public void Dispose()
        {
            if (root) Object.Destroy(root.gameObject);
            ReleaseSprite(square);
            ReleaseSprite(circle);
        }

        private static void ReleaseSprite(Sprite sprite)
        {
            if (!sprite) return;
            Object.Destroy(sprite.texture);
            Object.Destroy(sprite);
        }
    }
}
