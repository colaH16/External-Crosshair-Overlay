using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml;
using System.Xml.Serialization;

namespace External_Crosshair_Overlay.Config
{
    public class UnsupportedConfigVersionException : InvalidOperationException
    {
        public UnsupportedConfigVersionException(string version)
            : base("지원하지 않는 설정 파일 버전입니다: " + version) { }
    }

    public sealed class Detection
    {
        [XmlAttribute] public string Game { get; set; }
        [XmlAttribute] public bool Enabled { get; set; }
        [XmlIgnore] public bool HasProfile { get; set; }
    }

    // Legacy files are plain lists with the same root and no detection overrides.
    [XmlRoot("ArrayOfOverlayConfig")]
    public sealed class ProfileDocument
    {
        [XmlAttribute("schemaVersion")] public int Version { get; set; } = 1;
        [XmlAttribute("backup")] public bool Backup { get; set; } = true;
        [XmlElement("OverlayConfig", IsNullable = true)] public List<OverlayConfig> Profiles = new List<OverlayConfig>();
        [XmlElement("Detection")] public List<Detection> Detection = new List<Detection>();
    }

    public sealed class ConfigSaver
    {
        const int MaxBytes = 16 * 1024 * 1024;
        static readonly XmlSerializer Serializer = new XmlSerializer(typeof(ProfileDocument));
        static readonly XmlSerializer SnapshotSerializer = new XmlSerializer(typeof(OverlayConfig));

        public string FilePath { get; }
        public bool IsDocuments { get; }
        public bool HasData => File.Exists(FilePath) || HasBackup;

        // AC-033/034/036. Classify the underlying exception, not localized OS messages.
        // The path and original diagnostic also cover conflicts specific to this store.
        public static string SaveFailureMessage(string path, Exception error)
        {
            var cause = error.GetBaseException();
            // Only interpret Win32 codes wrapped as HRESULT_FROM_WIN32.
            int code = (cause.HResult & 0xffff0000) == 0x80070000 ? cause.HResult & 0xffff : 0;
            string advice = error.Data[AdviceKey] as string;
            if (advice != null) return advice + "\n" + path + "\n" + cause.Message;
            if (cause is UnsupportedConfigVersionException)
                advice = "지원하지 않는 설정 버전입니다. 이 형식을 지원하는 앱에서 열어 주세요.";
            else if (cause is UnauthorizedAccessException || cause is System.Security.SecurityException ||
                code == 5 || code == 19)
                advice = "파일의 읽기 전용 상태와 폴더의 쓰기 권한을 확인하세요.";
            else if (code == 32 || code == 33)
                advice = "설정 파일을 사용 중입니다. 다른 앱이 파일을 닫은 뒤 다시 시도하세요.";
            else if (code == 80 || code == 183)
                advice = "저장하는 동안 같은 파일이 생겼습니다. 목록을 새로 고친 뒤 다시 시도하세요.";
            else if (code == 39 || code == 112 || code == 1295)
                advice = "디스크 여유 공간이나 저장 할당량을 확인한 뒤 다시 시도하세요.";
            else if (cause is PathTooLongException)
                advice = "파일 경로가 너무 깁니다. 더 짧은 경로를 사용하세요.";
            else if (cause is DirectoryNotFoundException || cause is FileNotFoundException || cause is DriveNotFoundException)
                advice = "설정 경로와 드라이브 연결을 확인한 뒤 다시 시도하세요.";
            else if (cause is XmlException || cause is FormatException || cause is OverflowException ||
                cause is InvalidDataException || (error is InvalidOperationException && cause is InvalidOperationException &&
                error.InnerException != null))
                advice = "설정 파일 형식을 확인하세요. 복구 전에는 원본과 백업을 따로 보관하세요.";
            else
                advice = "오류 내용을 확인한 뒤 다시 시도하세요.";
            return advice + "\n" + path + "\n" + cause.Message;
        }

        public void CopyTo(ConfigSaver destination)
        {
            if (destination == null) throw new ArgumentNullException(nameof(destination));
            Locked(() =>
            {
                // A lone .bak also counts as occupied. A zero-length .conf does too.
                if (destination.HasData || Directory.Exists(destination.FilePath))
                    throw new IOException("대상 위치에 이미 설정 파일이나 백업이 있습니다.");
                byte[] content;
                using (var source = Open(FilePath)) // throws if the source is missing
                    content = ReadBytes(source);
                // Parses before creating anything; File.Move will not overwrite.
                destination.Commit(null, content, null);
            });
        }
        public bool BackupEnabled => Read().Backup;
        public void SetBackup(bool enabled) => Update(doc => { doc.Backup = enabled; return true; });
        public bool HasBackup => File.Exists(BackupPath);
        string BackupPath => FilePath + ".bak";

        public ConfigSaver(string executable, bool documents)
        {
            IsDocuments = documents;
            FilePath = Path.ChangeExtension(executable, ".conf");
            if (documents)
            {
                var root = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if (string.IsNullOrEmpty(root)) throw new DirectoryNotFoundException("Documents");
                FilePath = Path.Combine(root, "CrosshairOverlay", Path.GetFileName(FilePath));
            }
        }

        static bool IsGame(string name) => !string.IsNullOrWhiteSpace(name) && !Same(name, "Default");

        public Detection[] Games()
        {
            var games = new Dictionary<string, Detection>(StringComparer.OrdinalIgnoreCase);
            var doc = Read();
            foreach (var profile in doc.Profiles)
                if (IsGame(profile?.Game) && !games.ContainsKey(profile.Game))
                    games.Add(profile.Game, new Detection { Game = profile.Game, HasProfile = true });
            foreach (var rule in doc.Detection)
            {
                if (!IsGame(rule?.Game)) continue;
                Detection existing;
                if (games.TryGetValue(rule.Game, out existing)) existing.Enabled = rule.Enabled;
                else if (rule.Enabled) games.Add(rule.Game, rule);
            }
            return games.Values.OrderBy(x => x.Game, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        public string[] SavedGames() => Games().Where(x => x.HasProfile).Select(x => x.Game).ToArray();

        public void SetDetection(string game, bool enabled)
        {
            if (!IsGame(game)) throw new InvalidOperationException("게임을 먼저 선택하세요.");
            Update(doc =>
            {
                doc.Detection.RemoveAll(x => Same(x?.Game, game));
                if (enabled) doc.Detection.Add(new Detection { Game = game, Enabled = true });
                return true;
            });
        }

        // Only snapshot at load/save and before leaving a profile, never on the input path.
        internal static string Snapshot(OverlayConfig value)
        {
            using (var output = new StringWriter())
            {
                SnapshotSerializer.Serialize(output, value);
                return output.ToString();
            }
        }

        // Undo only the active profile, even when it inherited Default and never had a file.
        internal static OverlayConfig RestoreSnapshot(string snapshot)
        {
            using (var text = new StringReader(snapshot))
            using (var reader = XmlReader.Create(text, new XmlReaderSettings {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                return (OverlayConfig)SnapshotSerializer.Deserialize(reader);
        }

        public OverlayConfig Load(string game, bool requireSaved = false) =>
            Resolve(Read(), game, requireSaved, false);

        // AC-035/039. A chooser may outlive the file snapshot it was built from.
        // Check the matching kind of registration in the same read as the data.
        public OverlayConfig LoadImportSource(string game) =>
            Resolve(Read(), game, IsGame(game), true);

        // AC-031/039. Resolve ownership before constructing the editor or input state.
        public OverlayConfig LoadDetected(string game) => LoadApplied(game, true);

        public OverlayConfig LoadApplied(string game, bool requireDetection = false)
        {
            var doc = Read();
            if (requireDetection && (!IsGame(game) || !Detected(doc, game))) return null;
            var config = IsGame(game) ? doc.Profiles.Find(x => Same(x?.Game, game)) : null;
            if (config != null)
                config.Game = game;
            else
            {
                config = doc.Profiles.Find(x => Same(x?.Game, "Default")) ?? new OverlayConfig();
                config.Game = "Default";
            }
            config.Normalize();
            return config;
        }

        public void SaveEditor(OverlayConfig config, bool creating)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            if (string.IsNullOrWhiteSpace(config.Game))
                throw new InvalidOperationException("게임을 먼저 선택하세요.");
            Update(doc =>
            {
                var exists = doc.Profiles.Any(x => Same(x?.Game, config.Game));
                if (creating)
                {
                    if (!IsGame(config.Game))
                        throw new InvalidOperationException("Default 설정은 새 게임으로 만들 수 없습니다.");
                    if (exists)
                        throw Advise(new InvalidOperationException("이미 저장된 게임 설정이 있어 덮어쓰지 않습니다. 목록을 새로 고쳐 주세요."),
                            "같은 게임의 프로필이 이미 생겼습니다. 새로 고침 후에도 초안은 남습니다. 변경 사항을 따로 확인한 뒤 다른 프로필로 전환해 초안을 버리고 기존 프로필을 다시 여세요.");
                }
                else if (IsGame(config.Game) && !exists)
                    throw Advise(new InvalidOperationException("저장된 게임 설정이 없습니다. 목록을 새로 고쳐 주세요."),
                        "게임 설정이 삭제되었습니다. 목록을 새로 고쳐 주세요.");
                doc.Profiles.RemoveAll(x => Same(x?.Game, config.Game));
                doc.Profiles.Add(config);
                return true;
            });
        }

        static bool Detected(ProfileDocument doc, string game) =>
            doc.Detection.LastOrDefault(x => Same(x?.Game, game))?.Enabled == true;

        static OverlayConfig Resolve(ProfileDocument doc, string game, bool requireSaved, bool profileOnly)
        {
            var profiles = doc.Profiles;
            var config = profiles.Find(x => Same(x?.Game, game));
            if (config == null && requireSaved && (profileOnly || !Detected(doc, game)))
                throw new InvalidDataException("저장된 게임을 찾을 수 없습니다. 목록을 새로 고쳐 주세요.");
            if (config == null)
                config = profiles.Find(x => Same(x?.Game, "Default")) ?? new OverlayConfig();
            config.Game = game;
            config.Normalize();
            return config;
        }

        public void Save(OverlayConfig config)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            Update(doc =>
            {
                var profiles = doc.Profiles;
                profiles.RemoveAll(x => Same(x?.Game, config.Game));
                profiles.Add(config);
                return true;
            });
        }

        public void DeleteGame(string game)
        {
            if (string.IsNullOrWhiteSpace(game))
                throw new ArgumentException("게임 이름이 필요합니다.", nameof(game));
            if (Same(game, "Default"))
                throw new InvalidOperationException("Default 설정은 삭제할 수 없습니다.");
            Update(doc =>
            {
                if (doc.Profiles.RemoveAll(x => Same(x?.Game, game)) == 0)
                    throw Advise(new InvalidOperationException("저장된 게임 설정이 없습니다."),
                        "게임 설정이 이미 삭제되었습니다. 목록을 새로 고쳐 주세요.");
                return true;
            });
        }

        public void RestoreBackup()
        {
            Locked(() =>
            {
                byte[] backup;
                using (var source = Open(BackupPath))
                    backup = ReadBytes(source);
                Parse(backup); // Refuse a newer or malformed backup.

                using (var guard = File.Exists(FilePath) ? Open(FilePath) : null)
                {
                    var current = guard == null ? null : ReadBytes(guard);
                    if (current != null && !IsDamaged(current))
                        throw new InvalidOperationException("정상 설정 파일은 백업으로 덮어쓰지 않습니다.");
                    // Preserve the damaged bytes separately, leaving the known-good backup intact.
                    Commit(current, backup, current == null ? null : FilePath + "." + Guid.NewGuid().ToString("N") + ".damaged");
                }
            });
        }

        static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        ProfileDocument Read()
        {
            if (!File.Exists(FilePath)) return new ProfileDocument();
            using (var input = Open(FilePath))
                return Parse(ReadBytes(input));
        }

        void Update(Func<ProfileDocument, bool> change)
        {
            Locked(() =>
            {
                // The open handle blocks in-place writers until the update is done.
                using (var guard = File.Exists(FilePath) ? Open(FilePath) : null)
                {
                    var original = guard == null ? null : ReadBytes(guard);
                    if (original == null && HasBackup)
                        throw Advise(new InvalidOperationException("설정 파일이 없고 백업이 있습니다. 먼저 복원해 주세요."),
                            "설정 파일이 없고 백업만 있습니다. 백업을 복원한 뒤 다시 저장하세요.");
                    var profiles = original == null ? new ProfileDocument() : Parse(original);
                    if (!change(profiles)) return;
                    var content = Serialize(profiles);
                    if (original != null && original.SequenceEqual(content)) return;
                    Commit(original, content, profiles.Backup ? BackupPath : null);
                }
            });
        }

        const string AdviceKey = "ConfigSaver.Advice";

        // Tag the exception instead of wrapping it, so callers still catch the original type.
        static Exception Advise(Exception error, string advice)
        {
            error.Data[AdviceKey] = advice;
            return error;
        }

        // File.Replace discards the previous backup. Only allow that for one this app can read.
        // Opening it, rather than testing File.Exists, tells a missing file from an inaccessible one.
        // Exclusive write access also detects read-only files and readers that would block replacement.
        void CheckBackup()
        {
            try
            {
                using (var input = new FileStream(BackupPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    Parse(ReadBytes(input));
            }
            catch (FileNotFoundException) { } // No backup yet.
            catch (Exception error)
            {
                Advise(error, error is UnsupportedConfigVersionException
                    ? "더 새 버전의 백업입니다. .bak을 옮기거나 백업을 끄고 다시 저장하세요."
                    : error is InvalidOperationException
                    ? "백업이 손상되었습니다. .bak을 옮기거나 백업을 끄고 다시 저장하세요."
                    : "백업 확인 실패. 파일 잠금과 권한을 확인하거나 백업을 끄고 다시 저장하세요.");
                throw;
            }
        }

        // expected == null means that the destination must not exist.
        void Commit(byte[] expected, byte[] content, string backupPath)
        {
            Parse(content); // Never publish a file that cannot be read back.
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            string temp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    output.Write(content, 0, content.Length);
                    output.Flush(true);
                }
                if (expected == null)
                {
                    File.Move(temp, FilePath); // Fails if a file has appeared.
                    return;
                }
                // Reopen by name and deny writes AND renames while validating both files.
                // Release the guards immediately before Replace, which needs delete access.
                using (var latest = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (!ReadBytes(latest).SequenceEqual(expected))
                        throw new IOException("설정 파일이 외부에서 변경되었습니다. 다시 시도해 주세요.");
                    if (backupPath == BackupPath) CheckBackup();
                }
                File.Replace(temp, FilePath, backupPath);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        void Locked(Action action)
        {
            // Serialize short, infrequent profile writes between local instances.
            using (var mutex = new Mutex(false, "ExternalCrosshairOverlay.ProfileWrite"))
            {
                try
                {
                    if (!mutex.WaitOne(2000)) throw new IOException("다른 인스턴스에서 설정을 사용 중입니다. 잠시 후 다시 시도하세요.");
                }
                catch (AbandonedMutexException) { } // Ownership was acquired.
                try { action(); }
                finally { mutex.ReleaseMutex(); }
            }
        }

        static FileStream Open(string path) =>
            new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);

        // Read before parsing, so that an I/O error is never mistaken for damaged XML.
        static byte[] ReadBytes(FileStream input)
        {
            // IOException, not "damaged": an oversized file must not be restored over.
            if (input.Length > MaxBytes) throw new IOException("설정 파일이 너무 큽니다.");
            using (var output = new MemoryStream())
            {
                input.CopyTo(output);
                return output.ToArray();
            }
        }

        static bool IsDamaged(byte[] data)
        {
            try { Parse(data); return false; }
            catch (UnsupportedConfigVersionException) { throw; }
            catch (InvalidOperationException) { return true; }
        }

        static ProfileDocument Parse(byte[] data)
        {
            var options = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null, MaxCharactersInDocument = 4 * 1024 * 1024 };
            try
            {
                using (var input = new MemoryStream(data, false))
                using (var reader = XmlReader.Create(input, options))
                {
                    reader.MoveToContent();
                    // Check the version before the body, which a newer app may have changed.
                    var version = reader.GetAttribute("schemaVersion");
                    if (version != null && version != "1")
                        throw new UnsupportedConfigVersionException(version);
                    var profiles = (ProfileDocument)Serializer.Deserialize(reader);
                    if (profiles == null) throw new InvalidOperationException("빈 설정 문서입니다.");
                    while (reader.Read()) { } // Reject trailing garbage.
                    if (version == null) MigrateLegacyRegistrations(profiles);
                    return profiles;
                }
            }
            catch (XmlException error)
            {
                throw new InvalidOperationException("설정 파일이 손상되었습니다.", error);
            }
        }

        // Before schema v1 a game registration and its settings shared a single entry.
        // Convert that format in memory. Only an explicit write persists the migration.
        static void MigrateLegacyRegistrations(ProfileDocument document)
        {
            var seen = new HashSet<string>(document.Detection.Select(x => x?.Game),
                StringComparer.OrdinalIgnoreCase);
            foreach (var entry in document.Profiles)
                if (IsGame(entry?.Game) && seen.Add(entry.Game))
                    document.Detection.Add(new Detection { Game = entry.Game, Enabled = true });
        }

        static byte[] Serialize(ProfileDocument document)
        {
            using (var output = new MemoryStream())
            {
                Serializer.Serialize(output, document);
                return output.ToArray();
            }
        }
    }
}
