using GOILauncher.Multiplayer.Client.Events;
using GOILauncher.Multiplayer.Client.Synchronization;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Core.Event;
using GOILauncher.Multiplayer.Unity.Models;
using UnityEngine;

namespace GOILauncher.Multiplayer.Unity.Player
{
    /// <summary>
    /// Unity adapter for the player-state sync Module. It samples the local Player in
    /// LateUpdate and applies accepted remote states after the PlayerManager has created
    /// their pooled instances.
    /// </summary>
    public class PlayerStateSynchronizer : MonoBehaviour
    {
        public ClientPlayerStateSync StateSync { get; set; }
        public IClientEventBus EventBus { get; set; }
        public IGameManager GameManager { get; set; }
        public IPlayerManager PlayerManager { get; set; }

        private readonly PlayerStateSendThrottle _sendThrottle = new PlayerStateSendThrottle();

        public void Init()
        {
            EventBus.Subscribe<PlayerStateReceivedEvent>(OnPlayerStateReceived);
            EventBus.Subscribe<RoomMembershipChangedEvent>(_ => _sendThrottle.Reset());
            EventBus.Subscribe<ServerDisconnectedEvent>(_ => _sendThrottle.Reset());
        }

        public void LateUpdate()
        {
            if (!GameManager.IsInGame || !StateSync.CanSend)
            {
                _sendThrottle.Reset();
                return;
            }

            var localPlayer = PlayerManager.LocalPlayer;
            if (localPlayer == null || localPlayer.IsFrozenForSpectating)
            {
                _sendThrottle.Reset();
                return;
            }

            if (!_sendThrottle.AdvanceSampleTick(Time.deltaTime))
            {
                return;
            }

            PlayerState state;
            if (localPlayer.TryCaptureState(out state) && _sendThrottle.ShouldSend(state))
            {
                StateSync.Send(state);
            }
        }

        private void OnPlayerStateReceived(PlayerStateReceivedEvent e)
        {
            if (!GameManager.IsInGame)
            {
                return;
            }

            var remotePlayer = PlayerManager.GetPlayer(e.PlayerId) as RemotePlayer;
            if (remotePlayer != null)
            {
                remotePlayer.ApplyState(e.State);
            }
        }
    }
}
