using System;
using System.IO;
using UnityEngine;
using WarehouseIQ.Core;

namespace WarehouseIQ.Runtime
{
    /// <summary>
    /// Saves and loads the PlayerProfile as JSON in Application.persistentDataPath
    /// (on macOS: ~/Library/Application Support/&lt;company&gt;/&lt;product&gt;/).
    ///
    /// Robustness rules:
    ///  - Missing file      -> start with a default profile.
    ///  - Corrupt/invalid   -> keep a copy as *.corrupt for inspection, then use defaults.
    ///  - Writes go to a temporary file first and are then swapped in, so a crash in the middle
    ///    of saving cannot leave a half-written profile behind.
    /// </summary>
    public sealed class SaveManager
    {
        public const string FileName = "warehouseiq_profile.json";
        public string FilePath { get; }
        public string LastError { get; private set; }

        public SaveManager() : this(Path.Combine(Application.persistentDataPath, FileName)) { }

        public SaveManager(string filePath)
        {
            FilePath = filePath;
        }

        public PlayerProfile Load()
        {
            LastError = null;
            try
            {
                if (!File.Exists(FilePath)) return PlayerProfile.CreateDefault();
                string json = File.ReadAllText(FilePath);
                if (string.IsNullOrWhiteSpace(json)) throw new InvalidDataException("Save file is empty.");
                var profile = JsonUtility.FromJson<PlayerProfile>(json);
                if (profile == null || !profile.Sanitize()) throw new InvalidDataException("Save file failed validation.");
                return profile;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                Debug.LogWarning("[WarehouseIQ] Could not load profile (" + ex.Message + "). Using defaults.");
                TryBackupCorruptFile();
                return PlayerProfile.CreateDefault();
            }
        }

        public bool Save(PlayerProfile profile)
        {
            if (profile == null) return false;
            try
            {
                string directory = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                string tempPath = FilePath + ".tmp";
                File.WriteAllText(tempPath, JsonUtility.ToJson(profile, true));
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tempPath, FilePath);
                LastError = null;
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                Debug.LogWarning("[WarehouseIQ] Could not save profile: " + ex.Message);
                return false;
            }
        }

        private void TryBackupCorruptFile()
        {
            try
            {
                if (File.Exists(FilePath)) File.Copy(FilePath, FilePath + ".corrupt", true);
            }
            catch (Exception)
            {
                // Backup is best-effort only.
            }
        }
    }
}
