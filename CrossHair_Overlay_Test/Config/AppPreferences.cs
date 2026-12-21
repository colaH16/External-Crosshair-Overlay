using System;
using System.IO;
using System.Xml;
using System.Xml.Serialization;

namespace External_Crosshair_Overlay.Config
{
    // Per-user application options, separate from the game file and its backup.
    public sealed class AppPreferences
    {
        [XmlAttribute] public int Version { get; set; } = 1;
        public LocationPreference Location { get; set; }
        public int IdleSeconds { get; set; }
        public bool StartInTray { get; set; }
        public bool MinimizeToTray { get; set; } = true;
        public bool CloseToTray { get; set; } = true;

        public static AppPreferences Load(string file)
        {
            if (!File.Exists(file)) return new AppPreferences();
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null, MaxCharactersInDocument = 65536 };
            using (var reader = XmlReader.Create(file, settings))
            {
                var value = (AppPreferences)new XmlSerializer(typeof(AppPreferences)).Deserialize(reader);
                if (value == null || value.Version != 1)
                    throw new InvalidDataException("지원하지 않는 앱 설정 형식입니다.");
                value.IdleSeconds = Math.Max(0, Math.Min(86400, value.IdleSeconds));
                return value;
            }
        }

        public void Save(string file)
        {
            // Refuse to replace unreadable or newer preferences.
            Load(file);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    new XmlSerializer(typeof(AppPreferences)).Serialize(output, this);
                if (File.Exists(file)) File.Replace(temp, file, null);
                else File.Move(temp, file);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
