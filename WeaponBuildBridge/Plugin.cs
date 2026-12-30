using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using SPTushonka.Reflection.Patching;

namespace WeaponBuildBridge
{
    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency("com.sptushonka.core", "~5.0.0")]
    public class Plugin : BasePlugin
    {
        public const string Guid = "com.dwuwd.weaponbuildbridge";
        public const string Name = "Weapon Build Bridge";
        public const string Version = "1.0.0";

        internal static ManualLogSource LogSource;

        /// <summary>Clipboard format for Export / Export all (F12 settings).</summary>
        internal static ConfigEntry<ExportFormat> ExportFormatSetting;

        /// <summary>Extra diagnostic logging (F12 settings, off by default).</summary>
        internal static ConfigEntry<bool> DebugLoggingSetting;

        internal static bool DebugEnabled => DebugLoggingSetting?.Value ?? false;

        /// <summary>
        /// Diagnostic detail for issue reports. Written only when the
        /// Debug setting is on, so a normal log stays readable; it goes
        /// out at Info level so turning the setting on is enough to see
        /// it, without also changing BepInEx's own log levels.
        /// </summary>
        internal static void DebugLog(object data)
        {
            if (DebugEnabled)
                LogSource.LogInfo(data);
        }

        public override void Load()
        {
            LogSource = Log;
            ExportFormatSetting = Config.Bind(
                "Export", "Export format", ExportFormat.ShortCode,
                "Format copied to the clipboard by Export and Export all. " +
                "ShortCode is the compact WBB1. code shared with the Weapon Build " +
                "Workbench web app; FullJson is the full preset JSON in the game's " +
                "own format (Export all copies a JSON array). Import accepts both " +
                "formats regardless of this setting.");
            // A button in the F12 menu (ConfigurationManager custom drawer);
            // the bool value itself is never used.
            Config.Bind(
                "Export", "Export all presets to file", false,
                new ConfigDescription(
                    "Writes every custom preset (stock presets excluded) to a " +
                    "timestamped .json file under BepInEx/config/WeaponBuildBridge " +
                    "as a JSON array of full presets, regardless of the clipboard " +
                    "export format chosen above.",
                    null,
                    new ConfigurationManagerAttributes
                    {
                        CustomDrawer = entry =>
                        {
                            if (UnityEngine.GUILayout.Button("Export all presets to file"))
                                PresetExporter.ExportAllToFile();
                        },
                        HideDefaultButton = true,
                    }));
            DebugLoggingSetting = Config.Bind(
                "Debug", "Debug logging", false,
                "Writes extra diagnostic detail to the BepInEx log (import " +
                "state, name field values and limits). Leave it off unless " +
                "you are collecting a log for an issue report.");
            Enable(new EditBuildScreenButtonsPatch());
            Enable(new EditBuildScreenWeaponUpdatePatch());
            Enable(new WeaponModdingScreenButtonsPatch());
            Enable(new EditBuildNameWindowLogPatch());
            LogSource.LogInfo($"{Name} {Version} loaded");
        }

        /// <summary>A patch that no longer fits the game must not take the other down.</summary>
        private static void Enable(ModulePatch patch)
        {
            try
            {
                patch.Enable();
            }
            catch (Exception e)
            {
                LogSource.LogError($"{patch.GetType().Name} could not be enabled: {e}");
            }
        }
    }

    /// <summary>
    /// Read by the ConfigurationManager F12 menu by type name and field
    /// name (its documented way to add a custom drawer without a hard
    /// reference to the ConfigurationManager assembly).
    /// </summary>
    public class ConfigurationManagerAttributes
    {
        public System.Action<ConfigEntryBase> CustomDrawer;
        public bool? HideDefaultButton;
        public bool? HideSettingName;
        public bool? IsAdvanced;
        public int? Order;
    }

    internal enum ExportFormat
    {
        ShortCode,
        FullJson,
    }
}
