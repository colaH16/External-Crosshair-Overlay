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
            FileStream stream;
            // Only a missing file or directory is normal; access and I/O errors must propagate.
            try { stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read); }
            catch (FileNotFoundException) { return new AppPreferences(); }
            catch (DirectoryNotFoundException) { return new AppPreferences(); }
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null, MaxCharactersInDocument = 65536 };
            using (stream)
            using (var reader = XmlReader.Create(stream, settings))
            {
                var value = (AppPreferences)new XmlSerializer(typeof(AppPreferences)).Deserialize(reader);
                while (reader.Read()) { } // Reject trailing data before allowing an overwrite.
                if (value == null || value.Version != 1)
                    throw new InvalidDataException("지원하지 않는 앱 설정 형식입니다.");
                value.IdleSeconds = Math.Max(0, Math.Min(86400, value.IdleSeconds));
                return value;
            }
        }

        // Session-only location when preferences cannot be loaded. null means exit.
        public static LocationPreference? RecoveryLocation(bool explicitDocuments, Func<LocationPreference?> ask) =>
            explicitDocuments ? LocationPreference.Documents : ask();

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
