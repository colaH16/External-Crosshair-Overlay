using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Serialization;

namespace External_Crosshair_Overlay.Config
{
    public sealed class ConfigSaver
    {
        static readonly XmlSerializer Serializer = new XmlSerializer(typeof(List<OverlayConfig>));
        public string FilePath { get; }

        public ConfigSaver(string executable, bool documents)
        {
            FilePath = Path.ChangeExtension(executable, ".conf");
            if (documents)
            {
                var root = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if (string.IsNullOrEmpty(root)) throw new DirectoryNotFoundException("Documents");
                FilePath = Path.Combine(root, "CrosshairOverlay", Path.GetFileName(FilePath));
            }
        }

        List<OverlayConfig> Read()
        {
            if (!File.Exists(FilePath)) return new List<OverlayConfig>();
            var options = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null, MaxCharactersInDocument = 4 * 1024 * 1024 };
            using (var reader = XmlReader.Create(FilePath, options))
                return (List<OverlayConfig>)Serializer.Deserialize(reader);
        }

        public string[] SavedGames()
        {
            var comparer = StringComparer.OrdinalIgnoreCase;
            return Read().Select(x => x?.Game)
                .Where(name => !string.IsNullOrWhiteSpace(name) && !comparer.Equals(name, "Default"))
                .Distinct(comparer).OrderBy(name => name, comparer).ToArray();
        }

        // Only snapshot at load/save and before leaving a profile, never on the input path.
        internal static string Snapshot(OverlayConfig value)
        {
            using (var output = new StringWriter())
            {
                Serializer.Serialize(output, new List<OverlayConfig> { value });
                return output.ToString();
            }
        }

        public OverlayConfig Load(string game, bool requireSaved = false)
        {
            var profiles = Read();
            var config = profiles.Find(x => string.Equals(x?.Game, game, StringComparison.OrdinalIgnoreCase));
            if (config == null && requireSaved)
                throw new InvalidDataException("저장된 게임을 찾을 수 없습니다. 목록을 새로 고쳐 주세요.");
            if (config == null)
                config = profiles.Find(x => x?.Game == "Default") ?? new OverlayConfig();
            config.Game = game;
            config.Normalize();
            return config;
        }

        public void Save(OverlayConfig config)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            // Read again to preserve other games, including edits made outside the app.
            // A malformed file must never be silently replaced with a single profile.
            var profiles = Read();
            profiles.RemoveAll(x => string.Equals(x?.Game, config.Game, StringComparison.OrdinalIgnoreCase));
            profiles.Add(config);
            Write(profiles);
        }

        public void DeleteGame(string game)
        {
            if (string.IsNullOrWhiteSpace(game) || string.Equals(game, "Default", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("기본 설정은 삭제할 수 없습니다.");
            var profiles = Read();
            if (profiles.RemoveAll(x => string.Equals(x?.Game, game, StringComparison.OrdinalIgnoreCase)) == 0)
                throw new InvalidOperationException("이미 삭제된 게임입니다. 목록을 새로 고쳐 주세요.");
            Write(profiles);
        }

        void Write(List<OverlayConfig> profiles)
        {
            string temp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    Serializer.Serialize(output, profiles);
                if (File.Exists(FilePath)) File.Replace(temp, FilePath, null);
                else File.Move(temp, FilePath);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
