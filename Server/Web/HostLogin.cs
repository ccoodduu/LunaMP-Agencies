using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Server.Web
{
    public enum LoginResult { Ok, WrongPassword, TooManyTries, NoPasswordSet }

    /// <summary>
    /// Who may act as the host: whoever knows the admin password. Wrong ones on the website and in the game count together, or somebody could
    /// guess where nobody counts. Sessions of the website live in memory, so a restart ends them.
    /// </summary>
    public class HostLogin
    {
        public const int MinimumPasswordLength = 8;
        public const int TriesPerAddress = 5;
        public const int TriesTogether = 50;
        public static readonly TimeSpan TryWindow = TimeSpan.FromMinutes(10);
        public static readonly TimeSpan SessionTime = TimeSpan.FromHours(12);

        private readonly Func<string> _password;
        private readonly Func<DateTime> _now;
        private readonly object _lock = new object();
        private readonly List<(string Address, DateTime Time)> _failures = new List<(string, DateTime)>();
        private readonly Dictionary<string, DateTime> _sessions = new Dictionary<string, DateTime>();

        public HostLogin(Func<string> password, Func<DateTime> now)
        {
            _password = password;
            _now = now;
        }

        /// <summary>
        /// The website asks for a longer password than the game: a visitor does not need the password of the server, so strangers can guess there.
        /// </summary>
        public bool Possible => (_password() ?? "").Length >= MinimumPasswordLength;

        /// <param name="knownHost">Gave the right password before. Somebody else at the same address, like a guest behind the same router, must not
        /// be able to shut the host out by guessing</param>
        public LoginResult Check(IPAddress address, string password, bool knownHost = false)
        {
            if (string.IsNullOrEmpty(_password())) return LoginResult.NoPasswordSet;
            var from = AddressKey(address);
            lock (_lock)
            {
                var now = _now();
                _failures.RemoveAll(f => f.Time <= now - TryWindow);
                if (!knownHost && (_failures.Count >= TriesTogether || _failures.Count(f => f.Address == from) >= TriesPerAddress)) return LoginResult.TooManyTries;
                if (CryptographicOperations.FixedTimeEquals(Hash(password), Hash(_password()))) return LoginResult.Ok;
                if (!knownHost) _failures.Add((from, now));
                return LoginResult.WrongPassword;
            }
        }

        public LoginResult TryLogin(IPAddress address, string password, out string session)
        {
            session = null;
            if (!Possible) return LoginResult.NoPasswordSet;
            var result = Check(address, password);
            if (result != LoginResult.Ok) return result;
            lock (_lock)
            {
                var now = _now();
                foreach (var old in _sessions.Where(s => s.Value <= now).Select(s => s.Key).ToArray()) _sessions.Remove(old);
                session = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
                _sessions.Add(session, now + SessionTime);
            }
            return LoginResult.Ok;
        }

        public bool IsLoggedIn(string session)
        {
            if (string.IsNullOrEmpty(session)) return false;
            lock (_lock) return _sessions.TryGetValue(session, out var end) && end > _now();
        }

        public void Logout(string session)
        {
            if (string.IsNullOrEmpty(session)) return;
            lock (_lock) _sessions.Remove(session);
        }

        private static byte[] Hash(string text) => SHA256.HashData(Encoding.UTF8.GetBytes(text ?? ""));

        /// <summary>
        /// One IPv6 customer has at least 2^64 addresses, so they count as one.
        /// </summary>
        private static string AddressKey(IPAddress address)
        {
            if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
            return address.AddressFamily == AddressFamily.InterNetworkV6 ? Convert.ToHexString(address.GetAddressBytes(), 0, 8) : address.ToString();
        }
    }
}
