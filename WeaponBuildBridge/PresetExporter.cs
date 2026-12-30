using System;
using System.Collections.Generic;
using System.IO;
using Comfort.Common;
using EFT;
using EFT.Communications;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.Builds;
using EFT.UI.WeaponModding;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Newtonsoft.Json.Linq;
using SPTushonka.Reflection.Utils;
using UnityEngine;

namespace WeaponBuildBridge
{
    /// <summary>
    /// Copies the build shown in the build editor (or the weapon in the
    /// modding screen) to the clipboard in the format chosen in the F12
    /// settings: a short code (WBB1.…) or the full preset JSON, both the
    /// same formats the web app exports and imports. Called from screen
    /// buttons.
    /// The item tree is flattened with the game's own TreeToFlatItems, so part
    /// data and upd values come from the running game, mod items included.
    /// Nothing is saved or changed in the game.
    /// </summary>
    internal static class PresetExporter
    {
        // Template base classes the web app checks when computing default upd.
        private const string SightsBase = "5448fe7a4bdc2d6f028b456b";
        private const string FlashlightBase = "55818b084bdc2d5b648b4571";
        private const string LightLaserBase = "55818b0e4bdc2dde698b456e";
        private const string TacticalComboBase = "55818b164bdc2ddc698b456c";

        internal static void ExportFromEditScreen(EditBuildScreen screen)
        {
            try
            {
                var root = screen?._itemBody ?? screen?.Item;
                if (root == null)
                    throw new InvalidOperationException("No build is shown in the editor yet.");
                var name = screen._buildName?.text;
                if (string.IsNullOrWhiteSpace(name))
                    name = screen._selectedBuild?.HandbookName;
                ExportToClipboard(root, name);
            }
            catch (Exception e)
            {
                Plugin.LogSource.LogError($"Exporting the preset failed: {e}");
                Notify("Weapon Build Bridge: could not export the preset. See the BepInEx log.");
            }
        }

        internal static void ExportFromModdingScreen(WeaponModdingScreen screen)
        {
            try
            {
                var root = screen?.Item;
                if (root == null)
                    throw new InvalidOperationException("No weapon is shown in the modding screen yet.");
                ExportToClipboard(root, screen._weaponName?.text);
            }
            catch (Exception e)
            {
                Plugin.LogSource.LogError($"Exporting the preset failed: {e}");
                Notify("Weapon Build Bridge: could not export the preset. See the BepInEx log.");
            }
        }

        /// <summary>
        /// Copies every saved custom preset (stock presets excluded) to the
        /// clipboard in the F12 export format: short codes one per line, or
        /// a JSON array of full presets — both forms the web app imports.
        /// Nothing is saved or changed in the game.
        /// </summary>
        internal static void ExportAllCustom()
        {
            try
            {
                var fullJson = Plugin.ExportFormatSetting.Value == ExportFormat.FullJson;
                var (count, text, skipped) = CollectCustom(fullJson);
                if (count == 0)
                {
                    Notify("Weapon Build Bridge: no custom presets to export.");
                    return;
                }
                GUIUtility.systemCopyBuffer = text;
                Plugin.LogSource.LogInfo(
                    $"Copied {count} custom preset(s) to the clipboard as " +
                    (fullJson ? "a JSON array" : "short codes") +
                    (skipped > 0 ? $" ({skipped} skipped, no item)." : "."));
                Notify($"Weapon Build Bridge: {count} custom preset(s) copied to the clipboard" +
                       (fullJson ? " as JSON." : "."));
            }
            catch (Exception e)
            {
                Plugin.LogSource.LogError($"Exporting all custom presets failed: {e}");
                Notify("Weapon Build Bridge: could not export the presets. See the BepInEx log.");
            }
        }

        /// <summary>
        /// F12 menu button: writes every custom preset to a timestamped
        /// .json file under BepInEx/config/WeaponBuildBridge, always as a
        /// JSON array of full presets regardless of the clipboard export
        /// format setting. The timestamp keeps earlier exports from being
        /// overwritten. Nothing is saved or changed in the game.
        /// </summary>
        internal static void ExportAllToFile()
        {
            try
            {
                if (!TarkovApplication.Exist(out var app) || app._menuOperation == null)
                {
                    Notify("Weapon Build Bridge: export presets to a file from the main menu, not in a raid.");
                    return;
                }
                var (count, text, skipped) = CollectCustom(fullJson: true);
                if (count == 0)
                {
                    Notify("Weapon Build Bridge: no custom presets to export.");
                    return;
                }
                var dir = Path.Combine(BepInEx.Paths.ConfigPath, "WeaponBuildBridge");
                Directory.CreateDirectory(dir);
                var fileName = "weapon-builds-" +
                    DateTime.Now.ToString("yyyyMMdd-HHmmss") +
                    ".json";
                var path = Path.Combine(dir, fileName);
                File.WriteAllText(path, text + "\n", System.Text.Encoding.UTF8);
                Plugin.LogSource.LogInfo(
                    $"Wrote {count} custom preset(s) to {path}" +
                    (skipped > 0 ? $" ({skipped} skipped, no item)." : "."));
                Notify($"Weapon Build Bridge: {count} custom preset(s) written to {path}");
            }
            catch (Exception e)
            {
                Plugin.LogSource.LogError($"Exporting all custom presets to a file failed: {e}");
                Notify("Weapon Build Bridge: could not export the presets to a file. See the BepInEx log.");
            }
        }

        private static (int Count, string Text, int Skipped) CollectCustom(bool fullJson)
        {
            var storage = PatchConstants.BackEndSession?.WeaponBuildsStorage;
            if (storage == null)
                throw new InvalidOperationException("Preset storage is not available yet.");

            var codes = new List<string>();
            var jsonArray = new JArray();
            var skipped = 0;
            foreach (var build in storage.WeaponBuilds.Values)
            {
                if (build == null || build.FromPreset)
                    continue;
                if (build.Item == null)
                {
                    skipped++;
                    Plugin.LogSource.LogWarning(
                        $"Custom preset '{build.HandbookName}' has no item; skipped in export all.");
                    continue;
                }
                var encoded = Encode(build.Item, build.HandbookName, fullJson);
                if (fullJson)
                    jsonArray.Add(encoded.FullJson);
                else
                    codes.Add(encoded.Text);
            }

            var count = fullJson ? jsonArray.Count : codes.Count;
            var text = fullJson
                ? jsonArray.ToString(Newtonsoft.Json.Formatting.Indented)
                : string.Join("\n", codes);
            return (count, text, skipped);
        }

        private static void ExportToClipboard(Item root, string name)
        {
            var fullJson = Plugin.ExportFormatSetting.Value == ExportFormat.FullJson;
            var encoded = Encode(root, name, fullJson);
            GUIUtility.systemCopyBuffer = fullJson
                ? encoded.FullJson.ToString(Newtonsoft.Json.Formatting.Indented)
                : encoded.Text;
            Plugin.LogSource.LogInfo(
                $"Copied preset '{encoded.Name}' ({encoded.ItemCount} items) to the clipboard as " +
                (fullJson ? "full JSON." : "a short code."));
            Notify($"Weapon Build Bridge: preset copied to the clipboard ({encoded.ItemCount} items" +
                   (fullJson ? ", JSON)." : ")."));
        }

        private static (string Text, JObject FullJson, int ItemCount, string Name) Encode(
            Item root, string name, bool fullJson)
        {
            var factory = Singleton<ItemFactory>.Instance;
            var flatItems = factory.TreeToFlatItems(
                new Il2CppReferenceArray<Item>(new[] { root }));

            var entries = new List<FlatEntry>();
            string rootId = null;
            foreach (var flat in flatItems)
            {
                var entry = new FlatEntry
                {
                    Id = flat._id.ToString(),
                    TemplateId = flat._tpl.ToString(),
                    ParentId = flat.parentId.HasValue ? flat.parentId.Value.ToString() : null,
                    SlotId = flat.slotId,
                    Location = flat.location?.JToken?.DeepClone(),
                    Upd = flat.upd?.JToken?.DeepClone(),
                };
                if (string.IsNullOrEmpty(entry.ParentId))
                    rootId = entry.Id;
                entries.Add(entry);
            }
            if (rootId == null)
                rootId = root.Id.ToString();

            // Same name rule as import and the web app, so a code exported
            // here always carries a name the game field accepts.
            name = PresetNameRules.Sanitize(name);
            Func<string, bool, JToken> defaultUpd =
                (templateId, isRoot) => DefaultUpd(factory, templateId, isRoot);
            // Only the chosen format is encoded; the other stays null.
            if (fullJson)
            {
                var json = PresetDataWriter.EncodeFullJson(name, rootId, entries, defaultUpd);
                return (null, json, entries.Count, name);
            }
            var code = PresetDataWriter.EncodeShortCode(name, rootId, entries, defaultUpd);
            return (code, null, entries.Count, name);
        }

        /// <summary>
        /// The default upd for a template, computed the same way the web app
        /// computes it from the SPT database, here from the game's templates.
        /// An upd equal to this is left out of the short code.
        /// </summary>
        private static JToken DefaultUpd(ItemFactory factory, string templateId, bool isRoot)
        {
            if (!factory.ItemTemplates.TryGetValue(new MongoID(templateId), out var template) ||
                template == null)
                return null;

            var upd = new JObject();
            if (isRoot)
            {
                var weapon = template as WeaponTemplate;
                var maxDurability = weapon != null ? (double)weapon.MaxDurability : 100;
                upd["Repairable"] = new JObject
                {
                    ["Durability"] = maxDurability,
                    ["MaxDurability"] = maxDurability,
                };
                if (weapon?.weapFireType != null && weapon.weapFireType.Length > 0)
                {
                    var fireMode = weapon.weapFireType[0].ToString();
                    foreach (var mode in weapon.weapFireType)
                    {
                        if (mode.ToString() == "single")
                            fireMode = "single";
                    }
                    upd["FireMode"] = new JObject { ["FireMode"] = fireMode };
                }
                if (weapon != null && weapon.Foldable)
                    upd["Foldable"] = new JObject { ["Folded"] = false };
            }
            if (IsDescendant(template, SightsBase))
            {
                var scopes = Math.Max(1, (template as SightModTemplate)?.ScopesCount ?? 1);
                upd["Sight"] = new JObject
                {
                    ["ScopesCurrentCalibPointIndexes"] = FilledArray(scopes),
                    ["ScopesSelectedModes"] = FilledArray(scopes),
                    ["SelectedScope"] = 0,
                    ["ScopeZoomValue"] = 0,
                };
            }
            if (IsDescendant(template, FlashlightBase) ||
                IsDescendant(template, LightLaserBase) ||
                IsDescendant(template, TacticalComboBase))
            {
                upd["Light"] = new JObject { ["IsActive"] = false, ["SelectedMode"] = 0 };
            }
            return upd.Count > 0 ? upd : null;
        }

        private static JArray FilledArray(int length)
        {
            var array = new JArray();
            for (var i = 0; i < length; i++)
                array.Add(0);
            return array;
        }

        private static bool IsDescendant(ItemTemplate template, string baseId)
        {
            var guard = 0;
            for (var current = template; current != null && guard++ < 64; current = current.Parent)
            {
                if (current._id.ToString() == baseId)
                    return true;
            }
            return false;
        }

        private static void Notify(string message) =>
            NotificationManager.DisplayMessageNotification(message);
    }
}
