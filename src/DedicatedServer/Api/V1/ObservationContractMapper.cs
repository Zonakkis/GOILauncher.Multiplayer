using System;
using System.Linq;
using GOILauncher.Multiplayer.Server.Services;

namespace GOILauncher.Multiplayer.DedicatedServer.Api.V1
{
    public static class ObservationContractMapper
    {
        public const int SchemaVersion = 1;

        public static ObservationSnapshotDto Map(
            ServerObservationSnapshot snapshot,
            int gamePort,
            DateTimeOffset generatedAt)
        {
            return new ObservationSnapshotDto(
                SchemaVersion,
                generatedAt.ToUniversalTime(),
                new ServerStatusDto(
                    snapshot.IsRunning,
                    ToDateTimeOffset(snapshot.StartedAt),
                    snapshot.Uptime.HasValue ? (long?)snapshot.Uptime.Value.TotalSeconds : null,
                    snapshot.PollCount,
                    (long)snapshot.MaxPollGap.TotalMilliseconds,
                    snapshot.UnattributedNetworkErrors,
                    gamePort),
                MapTraffic(snapshot.Traffic),
                snapshot.Rooms
                    .OrderBy(room => room.Info.Id)
                    .Select(MapRoom)
                    .ToList(),
                snapshot.Connections
                    .OrderBy(connection => connection.PlayerId)
                    .Select(MapConnection)
                    .ToList());
        }

        private static RoomDto MapRoom(RoomObservation room)
        {
            var info = room.Info;
            return new RoomDto(
                info.Id,
                info.Name,
                info.IsLobby,
                info.HasPassword,
                info.PlayerCount,
                info.MaxPlayers > 0 ? info.MaxPlayers : (int?)null,
                info.OwnerPlayerId,
                room.OwnerName);
        }

        private static ConnectionDto MapConnection(ConnectionObservation connection)
        {
            return new ConnectionDto(
                connection.PlayerId,
                connection.Name,
                connection.HasHandshaked ? connection.Platform.ToString() : null,
                connection.HasHandshaked,
                connection.IsInGame,
                connection.HasHandshaked ? connection.Status.ToString() : null,
                connection.RoomId >= 0 ? connection.RoomId : (int?)null,
                connection.LatencyMilliseconds,
                MapTraffic(connection.Statistics),
                connection.NetworkErrorCount);
        }

        // Null-tolerant so it serves both callers: a connection's Statistics may be null (no sample
        // yet → null DTO), while the server aggregate is never null (Empty when absent).
        private static TrafficDto MapTraffic(TrafficObservation traffic)
        {
            if (traffic == null) return null;

            return new TrafficDto(
                traffic.PacketsSent,
                traffic.PacketsReceived,
                traffic.BytesSent,
                traffic.BytesReceived,
                traffic.PacketLoss,
                traffic.PacketLossPercent);
        }

        private static DateTimeOffset? ToDateTimeOffset(DateTime? value)
        {
            return value.HasValue ? new DateTimeOffset(value.Value).ToUniversalTime() : (DateTimeOffset?)null;
        }
    }
}
