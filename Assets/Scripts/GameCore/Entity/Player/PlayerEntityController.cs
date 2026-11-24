using System;
using GameCore.Services.InputService;
using GameCore.Services.MazeControllerService;
using UnityEngine;
using Zenject;

namespace GameCore.Entity.Player
{
    public class PlayerEntityController: IInitializable, IDisposable
    {
        private IInputService _inputService;
        private IMazeControllerService _mazeControllerService;

        private PlayerEntityView _playerEntityView;

        public Action<Vector2> OnSuccessStep;
        
        public PlayerEntityController(PlayerEntityView playerEntityView, IInputService inputService, IMazeControllerService mazeControllerService)
        {
            _inputService = inputService;
            _playerEntityView = playerEntityView;
            _mazeControllerService = mazeControllerService;
        }
        
        public void Initialize()
        {
            _inputService.OnMoveDirection += TryMoveInDirection;
        }

        public void SetForcePosition(Vector3 position)
        {
            _playerEntityView.transform.position = position;
        }

        public bool ManualInputEnabled { get; set; } = true;
        public bool IsMoving => _playerEntityView.IsMoving;
        public Vector2Int Cell => Vector2Int.RoundToInt(_mazeControllerService.WorldPosToMaze(_playerEntityView.transform.position));
        private void TryMoveInDirection(Vector2 dir) { if (ManualInputEnabled) TryMove(dir); }

        public bool TryMove(Vector2 dir)
        {
            if (_playerEntityView.IsMoving)
            {
                return false;
            }
            if (dir != Vector2.up && dir != Vector2.right && dir != Vector2.down && dir != Vector2.left) return false;
            var targetPos = _playerEntityView.transform.position + new Vector3(dir.x,dir.y,0);
            var targetCell = _mazeControllerService.WorldPosToMaze(targetPos);
            if (_mazeControllerService.IsCellFree(targetCell))
            {
                var playerNewPos = _mazeControllerService.MazeCoordToWorld(targetCell);
                _playerEntityView.MoveTo(playerNewPos);
                OnSuccessStep?.Invoke(targetCell);
                return true;
            }
            return false;
        }

        public void Dispose()
        {
            _inputService.OnMoveDirection -= TryMoveInDirection;
        }
    }
}