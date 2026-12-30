using System;
using BepInEx;
using Comfort.Common;
using EFT;
using EFT.Communications;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.Builds;
using EFT.UI.Screens;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using JsonType;
using SPTushonka.Reflection.Utils;
using UnityEngine;

namespace WeaponBuildBridge
{
    /// <summary>
    /// Reads a preset from the clipboard and shows it in the game's build
    /// editor as an unsaved build. Called from the build editor button. The build object is
    /// never inserted into WeaponBuildsStorage here, so the preset list and
    /// the profile stay untouched until the player saves in the game.
    /// </summary>
    internal static class PresetOpener
    {
        // The build waiting for its editor screen to finish showing. The
        // name is applied from the screen's Show postfix (see PresetButtons)
        // because applying it when ScreenShownTask completes races the
        // screen's own initialization, which rewrites the name field from
        // the previously selected build.
        private static WeaponBuild _pendingBuild;
        private static string _pendingName;
        private static string _pendingRootId;
        private static EditBuildScreen.EditBuildScreenController _pendingController;

        // The most recent import, kept after the pending application.
        // Re-importing while the editor is already open goes through a
        // screen transition and an asynchronous weapon preview load, and
        // one of those rewrites the name field from the build storage
        // lookup - which finds nothing, because the imported build is
        // deliberately not in the storage - leaving the field empty
        // even though the name was applied. The first import does not
        // hit this: the editor starts empty and the preview is already
        // settled. RefillNameIfEmpty puts the name back when the screen
        // updates the weapon after clearing it.
        private static WeaponBuild _lastBuild;
        private static string _lastName;
        private static string _lastRootId;

        internal static void OpenFromClipboard()
        {
            try
            {
                OpenPreset(PresetDataReader.Parse(GUIUtility.systemCopyBuffer));
            }
            catch (MultiplePresetsException e)
            {
                // Not an error: the clipboard is an export-all set and
                // single Import cannot pick one. Point at Import all.
                Plugin.LogSource.LogInfo(
                    $"Import pressed with {e.Count} presets in the clipboard; " +
                    "telling the player to use Import all.");
                Notify($"Weapon Build Bridge: the clipboard holds {e.Count} " +
                       "presets. Press Import all to open them one by one.");
            }
            catch (Exception e)
            {
                Plugin.LogSource.LogError($"Opening the preset failed: {e}");
                Notify("Weapon Build Bridge: could not open the preset. See the BepInEx log.");
            }
        }

        // Import-all queue. Nothing is written to the preset list or the
        // profile: each press opens the next preset in the editor as an
        // unsaved build, exactly like a single import, and the player
        // saves the ones they want in the game. Copying a different set
        // of codes replaces the queue.
        private static System.Collections.Generic.List<PresetData> _importQueue;
        private static int _importIndex;
        private static string _importClipboard;

        internal static void OpenNextFromClipboard()
        {
            try
            {
                var clipboard = GUIUtility.systemCopyBuffer;
                if (_importQueue == null || _importIndex >= _importQueue.Count ||
                    clipboard != _importClipboard)
                {
                    _importQueue = PresetDataReader.ParseMany(clipboard);
                    _importIndex = 0;
                    _importClipboard = clipboard;
                }
                var preset = _importQueue[_importIndex++];
                OpenPreset(preset);
                var remaining = _importQueue.Count - _importIndex;
                Notify(remaining > 0
                    ? $"Weapon Build Bridge: preset {_importIndex} of " +
                      $"{_importQueue.Count} ('{preset.Name}'). Save it if you want " +
                      $"it, then press Import all for the next one."
                    : $"Weapon Build Bridge: preset {_importIndex} of " +
                      $"{_importQueue.Count} ('{preset.Name}'), the last one.");
                Plugin.LogSource.LogInfo(
                    $"Import all: opened {_importIndex}/{_importQueue.Count} " +
                    $"('{preset.Name}'), {remaining} remaining.");
            }
            catch (Exception e)
            {
                Plugin.LogSource.LogError($"Opening the next preset failed: {e}");
                Notify("Weapon Build Bridge: could not open the preset. See the BepInEx log.");
            }
        }

        private static void OpenPreset(PresetData preset)
        {

            if (!TarkovApplication.Exist(out var app) || app._menuOperation == null)
                throw new InvalidOperationException("Open the preset from the main menu, not in a raid.");
            var inventoryController = app._menuOperation.InventoryController;
            var session = PatchConstants.BackEndSession;
            if (inventoryController == null || session == null)
                throw new InvalidOperationException("The profile is not loaded yet.");

            var flatItems = new FlatItem[preset.Items.Count];
            for (var i = 0; i < preset.Items.Count; i++)
            {
                var entry = preset.Items[i];
                flatItems[i] = new FlatItem
                {
                    _id = new MongoID(entry.Id),
                    _tpl = new MongoID(entry.TemplateId),
                    parentId = entry.ParentId == null
                        ? new Il2CppSystem.Nullable<MongoID>()
                        : new Il2CppSystem.Nullable<MongoID>(new MongoID(entry.ParentId)),
                    slotId = entry.SlotId,
                    location = entry.Location == null ? null : new UnparsedData { JToken = entry.Location },
                    upd = entry.Upd == null ? null : new UnparsedData { JToken = entry.Upd },
                };
            }

            // Build the item tree with the game's own converter so templates
            // (including mod items) come from the running game.
            var factory = Singleton<ItemFactory>.Instance;
            var result = factory.FlatItemsToTree(
                new Il2CppReferenceArray<FlatItem>(flatItems),
                false,
                new Il2CppSystem.Collections.Generic.Dictionary<string, Item>());
            if (result.DeserializationErrors != null && result.DeserializationErrors.Count > 0)
            {
                foreach (var error in result.DeserializationErrors)
                    Plugin.LogSource.LogWarning($"Preset item problem: {error}");
            }
            if (result.Items == null || !result.Items.TryGetValue(preset.RootId, out var rootItem) || rootItem == null)
                throw new InvalidOperationException(
                    "The weapon body could not be created. Its template may not exist in this install.");

            // The editor's name field only accepts the BuildName character
            // set (Latin, digits, space, hyphen, underscore). A name with
            // anything else - Korean included - is stripped by the field's
            // validation, which is why such names never appeared. Apply
            // the same rule here, tell the player when it changed the
            // name, and fall back to the weapon's short name when nothing
            // usable remains, so the editor never keeps a previous name.
            var originalName = preset.Name?.Trim() ?? "";
            var name = PresetNameRules.Sanitize(originalName);
            if (string.IsNullOrEmpty(name))
                name = PresetNameRules.Sanitize(rootItem.ShortName ?? rootItem.Name ?? "");
            if (name != originalName)
            {
                Plugin.LogSource.LogWarning(
                    $"Preset name '{originalName}' is not valid in the game " +
                    $"(letters, digits, spaces, hyphens, underscores only); using '{name}'.");
                Notify($"Weapon Build Bridge: preset name adjusted to '{name}' " +
                       "(the game only allows letters, digits, spaces, hyphens, underscores).");
            }

            // A build that exists only in this object: not in the storage,
            // not in the preset list, not in the profile.
            var build = new WeaponBuild(
                MongoID.Generate(false),
                name,
                new MongoID(preset.RootId),
                new Il2CppReferenceArray<FlatItem>(flatItems));
            build.Item = rootItem;
            // Set the display name explicitly: the save name window is
            // seeded from the selected build, so HandbookName must carry
            // the imported name even if the constructor stored it elsewhere.
            build.HandbookName = name;
            Plugin.DebugLog(
                $"Imported build name: handbook '{build.HandbookName}', icon '{build.ItemIconName}'.");

            _pendingBuild = build;
            _pendingName = name;
            _pendingRootId = rootItem.Id.ToString();
            _lastBuild = build;
            _lastName = name;
            _lastRootId = _pendingRootId;
            Plugin.DebugLog(
                $"Imported root: preset id {preset.RootId}, item id {rootItem.Id}, " +
                $"name '{name}'.");

            var controller = new EditBuildScreen.EditBuildScreenController(
                rootItem, inventoryController, session);
            controller.BuildItem = rootItem;
            // The pending build belongs to this controller's show and no
            // other. Matching on the screen's _itemBody does not work:
            // the log shows it is still null in the Show postfix and even
            // when ScreenShownTask completes, so an id match never
            // succeeds and the editor keeps its previous name.
            _pendingController = controller;
            controller.ShowScreen(EScreenState.Queued);
            ShowBuildWhenReady(controller);
            Plugin.LogSource.LogInfo(
                $"Showing preset '{name}' ({preset.Items.Count} items) in the build editor, unsaved.");
        }

        private static async void ShowBuildWhenReady(
            EditBuildScreen.EditBuildScreenController controller)
        {
            try
            {
                await controller.ScreenShownTask;
                var screen = Singleton<CommonUI>.Instance?.EditBuildScreen;
                if (screen == null)
                {
                    Plugin.LogSource.LogWarning("The build editor did not appear.");
                    return;
                }
                // Final application: the Show postfix applies the pending
                // build right after Show, but the screen may finish its
                // initialization asynchronously (bundle loading) and
                // rewrite the name field from the previously selected
                // build afterwards. Re-applying here, once the screen is
                // fully shown, makes the imported name the last write.
                ApplyPendingBuild(screen, controller, final: true);
                // A re-import into the already open editor can still
                // have the name cleared after this point by the screen
                // transition or the preview load. The WeaponUpdate
                // patch refills it then; these delayed checks cover a
                // clear that happens without a weapon update. Only an
                // empty field is ever filled.
                foreach (var delay in new[] { 150, 500, 1500 })
                {
                    await System.Threading.Tasks.Task.Delay(delay);
                    RefillNameIfEmpty(
                        Singleton<CommonUI>.Instance?.EditBuildScreen);
                }
            }
            catch (Exception e)
            {
                Plugin.LogSource.LogError($"Showing the build failed: {e}");
                Notify("Weapon Build Bridge: the build editor could not show the preset. See the BepInEx log.");
            }
        }

        /// <summary>
        /// Attaches the pending unsaved build and its name to the editor.
        /// Called from the screen's Show postfix, i.e. after the screen's
        /// own initialization has run, so nothing overwrites the name
        /// afterwards. OpenBuild is not used: it re-runs UpdateItem on a
        /// screen whose manipulation context was built for the controller
        /// item and throws. SetSelectedBuild is the selection/name path.
        /// </summary>
        internal static void ApplyPendingBuild(
            EditBuildScreen screen,
            EditBuildScreen.EditBuildScreenController controller,
            bool final = false)
        {
            if (_pendingBuild == null || screen == null)
                return;
            // Only the show Import queued gets the build; a different
            // controller's show (e.g. the editor the player opens by hand
            // while ours is still queued) must not steal it. Identity is
            // the controller object itself, compared by native pointer
            // because each interop access may hand out a new wrapper.
            // The screen's _itemBody cannot be the match key: it is
            // still null in the Show postfix and at ScreenShownTask
            // completion (confirmed in the log), so it is only logged.
            if (controller != null && _pendingController != null &&
                controller.Pointer != _pendingController.Pointer)
            {
                Plugin.DebugLog(
                    $"Pending preset '{_pendingName}' not applied to this show " +
                    $"(different controller, screen body {screen._itemBody?.Id}, " +
                    $"pending root {_pendingRootId}, final: {final}).");
                if (final)
                {
                    Plugin.LogSource.LogWarning(
                        $"Pending preset '{_pendingName}' was never applied; " +
                        "the editor keeps its previous name.");
                    ClearPending();
                }
                return;
            }
            if (controller == null)
                Plugin.DebugLog(
                    "Show postfix received no controller; applying the " +
                    "pending preset to this show anyway.");

            var build = _pendingBuild;
            var name = _pendingName;
            var rootId = _pendingRootId;
            // Keep the pending build until the final application so an
            // asynchronous screen initialization cannot overwrite the
            // name after the Show postfix ran. Re-applying is idempotent:
            // the same build object and name are written again.
            if (final)
                ClearPending();
            Plugin.DebugLog(
                $"Applying imported preset '{name}' (final: {final}); before: " +
                $"name field '{screen._buildName?.text}', " +
                $"selected build '{screen._selectedBuild?.HandbookName}', " +
                $"screen body {screen._itemBody?.Id}, pending root {rootId}.");

            try
            {
                screen.SetSelectedBuild(build);
            }
            catch (Exception e)
            {
                Plugin.LogSource.LogWarning(
                    $"SetSelectedBuild failed, attaching the build directly: {e.Message}");
            }
            // SetSelectedBuild may only select builds it knows from the
            // storage; ours is deliberately not in there. If it did not
            // take, attach the build directly so the save name window is
            // seeded with the imported name.
            if (screen._selectedBuild != build)
            {
                Plugin.DebugLog(
                    "SetSelectedBuild did not select the imported build " +
                    $"(selected: {screen._selectedBuild?.HandbookName}); attaching it directly.");
                screen._selectedBuild = build;
            }

            // The name field is what Save reads. Set it without notify so
            // the field's validation cannot revert it, and always set it,
            // even to the fallback name, so no previous name survives. The
            // name was sanitized to the field's BuildName rule on import,
            // so validation accepts it as-is. The field's real length
            // limits are prefab values; read and enforce them here and log
            // them so the shared web/mod cap can be matched to the game.
            var field = screen._buildName;
            if (field != null)
            {
                if (field.characterLimit > 0 && name.Length > field.characterLimit)
                {
                    var truncated = PresetNameRules.Truncate(name, field.characterLimit);
                    Plugin.LogSource.LogWarning(
                        $"Preset name '{name}' exceeds the field limit " +
                        $"{field.characterLimit}; truncated to '{truncated}'.");
                    Notify($"Weapon Build Bridge: preset name truncated to '{truncated}' " +
                           $"(game limit {field.characterLimit} characters).");
                    name = truncated;
                    build.HandbookName = name;
                }
                if (field._minCharsCount > 0 && name.Length < field._minCharsCount)
                    Plugin.LogSource.LogWarning(
                        $"Preset name '{name}' is shorter than the field minimum " +
                        $"{field._minCharsCount} characters; the game may reject it on save.");
                field.SetTextWithoutNotify(name);
            }
            Plugin.DebugLog(
                $"Build editor name set to '{field?.text}' (final: {final}) " +
                $"(selected build: {screen._selectedBuild?.HandbookName}, " +
                $"screen body {screen._itemBody?.Id}, " +
                $"field validation: {field?._validationType}, " +
                $"character limit: {field?.characterLimit}, " +
                $"min chars: {field?._minCharsCount}).");
        }

        /// <summary>
        /// Puts the imported name back if the screen cleared the name
        /// field after it was applied. Called from the screen's
        /// WeaponUpdate postfix, which runs when the weapon preview
        /// finishes (re)loading - the point where a re-import's name
        /// was observed to become empty. Only an empty field is filled,
        /// and only while the screen still shows the imported build,
        /// so a name the player typed is never overwritten.
        /// </summary>
        internal static void RefillNameIfEmpty(EditBuildScreen screen)
        {
            if (_lastBuild == null || screen == null)
                return;
            var field = screen._buildName;
            if (field == null || !string.IsNullOrEmpty(field.text))
                return;
            // A different selected build or weapon body means the
            // player has moved on to another build; leave it alone.
            if (screen._selectedBuild != null &&
                screen._selectedBuild.Pointer != _lastBuild.Pointer)
                return;
            if (screen._itemBody != null &&
                screen._itemBody.Id.ToString() != _lastRootId)
                return;
            if (screen._selectedBuild == null)
                screen._selectedBuild = _lastBuild;
            field.SetTextWithoutNotify(_lastName);
            Plugin.DebugLog(
                $"Build editor name was cleared after import; refilled '{_lastName}'.");
        }

        private static void ClearPending()
        {
            _pendingBuild = null;
            _pendingName = null;
            _pendingRootId = null;
            _pendingController = null;
        }

        private static void Notify(string message) =>
            NotificationManager.DisplayMessageNotification(message);
    }
}
