using System;
using System.Collections.Generic;
using System.IO;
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

        public OverlayConfig Load(string game)
        {
            var profiles = Read();
            var config = profiles.Find(x => string.Equals(x?.Game, game, StringComparison.OrdinalIgnoreCase))
                ?? profiles.Find(x => x?.Game == "Default") ?? new OverlayConfig();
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
