using System;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace GOILauncher.Multiplayer.DedicatedServer.Web
{
    /// <summary>
    /// 面向运维面板的轻量内存会话认证：凭据仅保留 SHA-256 摘要并做常量时间比对，
    /// 登录颁发随机 Bearer Token，进程重启或登出后失效。
    /// </summary>
    public sealed class ObservationAuthService
    {
        public const string DefaultUsername = "goi";
        public const string DefaultPassword = "goi";
        private static readonly TimeSpan DefaultSessionLifetime = TimeSpan.FromHours(12);
        private const string BearerPrefix = "Bearer ";

        private readonly byte[] _usernameHash;
        private readonly byte[] _passwordHash;
        private readonly Func<DateTimeOffset> _clock;
        private readonly TimeSpan _sessionLifetime;
        private readonly ConcurrentDictionary<string, DateTimeOffset> _sessions = new();

        public ObservationAuthService(
            string username,
            string password,
            Func<DateTimeOffset> clock = null,
            TimeSpan? sessionLifetime = null)
        {
            if (string.IsNullOrWhiteSpace(username))
                throw new ArgumentException("Username cannot be empty.", nameof(username));
            if (string.IsNullOrEmpty(password))
                throw new ArgumentException("Password cannot be empty.", nameof(password));

            _usernameHash = Hash(username);
            _passwordHash = Hash(password);
            _clock = clock ?? (() => DateTimeOffset.UtcNow);
            _sessionLifetime = sessionLifetime ?? DefaultSessionLifetime;
        }

        public bool TryLogin(string username, string password, out string token)
        {
            token = null;
            if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
                return false;

            var usernameMatched = CryptographicOperations.FixedTimeEquals(_usernameHash, Hash(username));
            var passwordMatched = CryptographicOperations.FixedTimeEquals(_passwordHash, Hash(password));
            if (!(usernameMatched & passwordMatched))
                return false;

            var now = _clock();
            PruneExpired(now);

            token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
            _sessions[token] = now.Add(_sessionLifetime);
            return true;
        }

        public bool TryAuthenticate(string authorizationHeader, out string token)
        {
            token = ExtractBearerToken(authorizationHeader);
            if (token == null)
                return false;

            if (!_sessions.TryGetValue(token, out var expiresAt))
                return false;

            var now = _clock();
            if (expiresAt <= now)
            {
                _sessions.TryRemove(token, out _);
                token = null;
                return false;
            }

            _sessions[token] = now.Add(_sessionLifetime);
            return true;
        }

        public void Logout(string authorizationHeader)
        {
            var token = ExtractBearerToken(authorizationHeader);
            if (token != null)
                _sessions.TryRemove(token, out _);
        }

        private void PruneExpired(DateTimeOffset now)
        {
            foreach (var pair in _sessions)
            {
                if (pair.Value <= now)
                    _sessions.TryRemove(pair.Key, out _);
            }
        }

        private static string ExtractBearerToken(string authorizationHeader)
        {
            if (string.IsNullOrWhiteSpace(authorizationHeader))
                return null;

            if (!authorizationHeader.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase))
                return null;

            var token = authorizationHeader.Substring(BearerPrefix.Length).Trim();
            return token.Length == 0 ? null : token;
        }

        private static byte[] Hash(string value)
        {
            return SHA256.HashData(Encoding.UTF8.GetBytes(value));
        }
    }
}
