using MirrorDeck.Core;

internal static class LogTests
{
    public static void Run()
    {
        static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        var root = Directory.CreateTempSubdirectory("md-log-");
        try
        {
            // 1. Rotation test (512 byte cap, 2 archives max)
            var rotating = new AppLog(root.FullName, maxBytes: 512, maxArchives: 2);
            for (int i = 0; i < 40; i++)
            {
                Check(rotating.Info("airplay", "state", ("state", "Ready"), ("count", i)), "Log write failed");
            }
            Check(File.Exists(rotating.LogPath), "Active log missing");
            Check(File.Exists(rotating.LogPath + ".1"), "First archive missing");
            Check(File.Exists(rotating.LogPath + ".2"), "Second archive missing");
            Check(!File.Exists(rotating.LogPath + ".3"), "Exceeded maxArchives");

            // 2. Redaction & allowlist test
            var privateRoot = Directory.CreateTempSubdirectory("md-log-redact-");
            try
            {
                var safe = new AppLog(privateRoot.FullName);
                string hash64 = new string('a', 64);
                safe.Info("cast", "start",
                    ("mode", "192.168.1.42 fe80::1234:abcd AA:BB:CC:DD:EE:01"),
                    ("reason", @"C:\Users\Alice\Desktop /home/bob/secret user@example.com " + hash64),
                    ("action", "ok\r\n[ERR] forged"),
                    ("deviceName", "Alice's iPhone"),
                    ("serial", "SECRET_SERIAL_99"),
                    ("pin", "4321"),
                    ("ip", "10.0.0.5"));

                string content = File.ReadAllText(safe.LogPath);
                Check(!content.Contains("192.168.1.42"), "IPv4 leaked");
                Check(!content.Contains("fe80::1234"), "IPv6 leaked");
                Check(!content.Contains("AA:BB:CC:DD:EE:01"), "MAC leaked");
                Check(!content.Contains(hash64), "Hash leaked");
                Check(!content.Contains("Alice"), "Windows user path or disallowed field leaked");
                Check(!content.Contains("bob"), "Unix user path leaked");
                Check(!content.Contains("example.com"), "Email leaked");
                Check(!content.Contains("SECRET_SERIAL_99"), "Serial leaked");
                Check(!content.Contains("4321"), "PIN leaked");
                Check(!content.Contains("10.0.0.5"), "Disallowed IP leaked");
                Check(!content.Contains("\n[ERR] forged"), "Log newline injection not sanitized");
                Check(content.Contains("[ip]") && content.Contains("[mac]") && content.Contains("[hash]") && content.Contains("[userpath]"),
                    "Expected redaction markers missing");
            }
            finally { privateRoot.Delete(true); }

            // 3. Access failure test: pre-existing file blocks LogsDirectory creation, and locked log file
            var blockedRoot = Directory.CreateTempSubdirectory("md-log-fail-");
            try
            {
                File.WriteAllText(Path.Combine(blockedRoot.FullName, "logs"), "not-a-directory");
                var blocked = new AppLog(blockedRoot.FullName);
                Check(!blocked.Info("app", "test"), "Blocked path should return false");
                Check(blocked.WriteFailures == 1, "WriteFailures should increment on directory collision");

                var lockRoot = Directory.CreateTempSubdirectory("md-log-lock-");
                try
                {
                    var lockedLog = new AppLog(lockRoot.FullName);
                    Directory.CreateDirectory(lockedLog.LogsDirectory);
                    using (var fs = new FileStream(lockedLog.LogPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                    {
                        Check(!lockedLog.Info("app", "locked"), "Locked file should return false");
                        Check(lockedLog.WriteFailures == 1, "WriteFailures should increment on share violation");
                    }
                    Check(lockedLog.Info("app", "recovered"), "Write should succeed after lock release");
                }
                finally { lockRoot.Delete(true); }
            }
            finally { blockedRoot.Delete(true); }

            Console.WriteLine("Log rotation, access-failure handling and privacy redaction checks passed.");
        }
        finally { root.Delete(true); }
    }
}
