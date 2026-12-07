using System;
using System.IO;
using UnityEngine;

namespace OceanFFT
{
    /// <summary>
    /// JSON file schema: { "defaultPreset": "Moderate", "parameters": { ...OceanParameters... } }.
    /// Note: enum fields inside "parameters" (fftResolution, debugViewMode) serialize as ints by JsonUtility
    /// (fftResolution: 64/128/256/512, debugViewMode: 0/1/2). "defaultPreset" is a string (Calm/Moderate/Storm).
    /// </summary>
    [Serializable]
    public class OceanConfigFile
    {
        public string defaultPreset;
        public OceanParameters parameters;
    }

    /// <summary>Tiny probe used for the first pass of loading (reads only defaultPreset).</summary>
    [Serializable]
    internal class OceanConfigPresetProbe
    {
        public string defaultPreset;
    }

    public static class OceanConfig
    {
        public const string DirectoryName = "OceanConfigs";
        public const string DefaultFileName = "ocean_default.json";
        public const string FileExtension = ".json";
        public const string DefaultUserFileBaseName = "ocean_config";
        public const OceanPresetType FallbackPreset = OceanPresetType.Moderate;

        public static string DirectoryPath => Path.Combine(Application.streamingAssetsPath, DirectoryName);
        public static string DefaultFilePath => Path.Combine(DirectoryPath, DefaultFileName);

        /// <summary>Removes invalid chars and the .json suffix typed by the user; empty gives the default base name.</summary>
        public static string SanitizeBaseName(string input)
        {
            string name = (input ?? string.Empty).Trim();
            char[] invalid = Path.GetInvalidFileNameChars();
            System.Text.StringBuilder sb = new System.Text.StringBuilder(name.Length);
            for (int i = 0; i < name.Length; i++)
            {
                if (Array.IndexOf(invalid, name[i]) < 0)
                    sb.Append(name[i]);
            }
            name = sb.ToString().Trim();
            if (name.EndsWith(FileExtension, StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - FileExtension.Length).Trim();
            name = name.Trim('.');
            return name.Length == 0 ? DefaultUserFileBaseName : name;
        }

        public static string ToFileName(string userInput)
        {
            return SanitizeBaseName(userInput) + FileExtension;
        }

        public static string ParsePresetOrFallback(string value, out OceanPresetType preset)
        {
            preset = FallbackPreset;
            if (!string.IsNullOrWhiteSpace(value)
                && Enum.TryParse<OceanPresetType>(value.Trim(), true, out OceanPresetType parsed)
                && Enum.IsDefined(typeof(OceanPresetType), parsed))
            {
                preset = parsed;
            }
            return preset.ToString();
        }

        public static bool Exists(string fileName)
        {
            try
            {
                return File.Exists(Path.Combine(DirectoryPath, fileName));
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// Loads a config file from the config directory. Partial files are fine: the preset named by
        /// "defaultPreset" is built first, then only fields present in the file overwrite it.
        /// Never throws. Returns false (with message) if the file is missing or unparsable.
        /// </summary>
        public static bool TryLoad(string fileName, out OceanPresetType defaultPreset, out OceanParameters parameters, out string message)
        {
            defaultPreset = FallbackPreset;
            parameters = OceanParameters.CreatePreset(FallbackPreset);
            string path = Path.Combine(DirectoryPath, fileName);

            try
            {
                if (!File.Exists(path))
                {
                    message = "Nie znaleziono pliku: " + fileName;
                    return false;
                }

                string json = File.ReadAllText(path);

                // Pass 1: only the preset name.
                OceanConfigPresetProbe probe = new OceanConfigPresetProbe();
                JsonUtility.FromJsonOverwrite(json, probe);
                ParsePresetOrFallback(probe.defaultPreset, out defaultPreset);

                // Pass 2: overlay the file onto a wrapper pre-filled with that preset.
                OceanConfigFile file = new OceanConfigFile
                {
                    defaultPreset = defaultPreset.ToString(),
                    parameters = OceanParameters.CreatePreset(defaultPreset)
                };
                JsonUtility.FromJsonOverwrite(json, file);

                parameters = file.parameters;
                message = "Wczytano: " + fileName;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[OceanConfig] Failed to load '{path}': {e.Message}");
                message = "Błąd wczytywania: " + fileName;
                return false;
            }
        }

        /// <summary>Writes the config (pretty-printed) into the config directory, creating it if needed. Never throws.</summary>
        public static bool TrySave(string fileName, OceanPresetType defaultPreset, in OceanParameters parameters, out string message)
        {
            string path = Path.Combine(DirectoryPath, fileName);
            try
            {
                Directory.CreateDirectory(DirectoryPath);
                OceanConfigFile file = new OceanConfigFile
                {
                    defaultPreset = defaultPreset.ToString(),
                    parameters = parameters
                };
                File.WriteAllText(path, JsonUtility.ToJson(file, true));
                message = "Zapisano: " + fileName;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[OceanConfig] Failed to save '{path}': {e.Message}");
                message = "Błąd zapisu: " + fileName;
                return false;
            }
        }
    }
}
