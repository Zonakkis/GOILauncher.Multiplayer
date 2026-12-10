export const OBSERVATION_SCHEMA_VERSION = 1;

export interface ObservationSnapshotDto {
  schemaVersion: number;
  generatedAt: string;
  server: ServerStatusDto;
  traffic: TrafficDto;
  rooms: RoomDto[];
  connections: ConnectionDto[];
}

export interface ServerStatusDto {
  isRunning: boolean;
  startedAt: string | null;
  uptimeSeconds: number | null;
  pollCount: number;
  maxPollGapMs: number;
  unattributedNetworkErrors: number;
  gamePort: number;
}

export interface RoomDto {
  id: number;
  name: string | null;
  isLobby: boolean;
  hasPassword: boolean;
  playerCount: number;
  maxPlayers: number | null;
  ownerPlayerId: number | null;
  ownerName: string | null;
}

export interface ConnectionDto {
  playerId: number;
  name: string | null;
  platform: string | null;
  hasHandshaked: boolean;
  isInGame: boolean;
  status: string | null;
  roomId: number | null;
  latencyMs: number | null;
  traffic: TrafficDto | null;
  networkErrorCount: number;
}

export interface TrafficDto {
  packetsSent: number;
  packetsReceived: number;
  bytesSent: number;
  bytesReceived: number;
  packetLoss: number;
  packetLossPercent: number;
}

export interface LogEntryDto {
  seq: number;
  timestamp: string;
  time: string;
  level: string;
  logger: string;
  message: string;
}

export interface LogBatchDto {
  rows: LogEntryDto[];
  nextSeq: number;
  reset: boolean;
}

export interface LoginRequestDto {
  username: string;
  password: string;
}

export interface LoginResponseDto {
  token: string;
}
