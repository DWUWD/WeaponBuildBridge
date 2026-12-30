using System;
using System.Reflection;
using EFT.UI;
using EFT.UI.Builds;
using EFT.UI.WeaponModding;
using HarmonyLib;
using Il2CppInterop.Runtime;
using SPTushonka.Reflection.Patching;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace WeaponBuildBridge
{
    /// <summary>
    /// Adds Import/Export buttons to the build editor in their own panel
    /// below the left menu, cloning the menu's own buttons so the style
    /// matches. The panel lives in the screen hierarchy and is found by
    /// name on later shows, so it is created once and never duplicated.
    /// Other mods' panels in the same column can overlap it on the
    /// first show; that settles once the screen is reopened, and no
    /// attempt is made to move anything around for it.
    /// </summary>
    internal sealed class EditBuildScreenButtonsPatch : ModulePatch
    {
        private const string PanelName = "WeaponBuildBridgePanel";
        private const string ImportButtonName = "WeaponBuildBridgeImport";
        private const string ExportButtonName = "WeaponBuildBridgeExport";
        private const string ExportAllButtonName = "WeaponBuildBridgeExportAll";
        private const string ImportAllButtonName = "WeaponBuildBridgeImportAll";

        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(
                typeof(EditBuildScreen),
                nameof(EditBuildScreen.Show),
                new[] { typeof(EditBuildScreen.EditBuildScreenController) });

        [PatchPostfix]
        public static void Postfix(
            EditBuildScreen __instance,
            EditBuildScreen.EditBuildScreenController __0)
        {
            // After the screen's own initialization: attach an imported
            // build and its name so nothing overwrites them afterwards.
            // The controller argument identifies the show Import queued;
            // the screen's _itemBody is still null at this point.
            PresetOpener.ApplyPendingBuild(__instance, __0);
            try
            {
                var template = __instance._openBuildButton
                               ?? __instance._newBuildButton
                               ?? __instance._saveAsBuildButton;
                if (template == null || template.transform.parent == null)
                {
                    Plugin.LogSource.LogWarning(
                        "Build editor has no button to clone; import/export buttons not added.");
                    return;
                }
                // A separate panel instead of extra menu items:
                // inside the menu the four buttons either grew the
                // menu into the panel below it (stacked) or truncated
                // their labels (2x2 at half width, where the cloned
                // label's icon inset ate the text). In their own
                // panel the buttons keep the full menu width, icon
                // and label exactly as the menu items have them.
                var panel = EnsurePanel(__instance, template);
                CloneButton(panel, template, ImportButtonName, "Import code",
                    PresetOpener.OpenFromClipboard);
                CloneButton(panel, template, ExportButtonName, "Export code",
                    () => PresetExporter.ExportFromEditScreen(__instance));
                CloneButton(panel, template, ImportAllButtonName, "Import all",
                    PresetOpener.OpenNextFromClipboard);
                CloneButton(panel, template, ExportAllButtonName, "Export all",
                    PresetExporter.ExportAllCustom);
            }
            catch (Exception e)
            {
                Plugin.LogSource.LogError($"Adding build editor buttons failed: {e}");
            }
        }

        // The panel sits in the left column below the menu: as the
        // menu's next sibling when the column is a vertical layout
        // (so rows under it flow down), otherwise parented to the
        // screen root and positioned under the menu by hand.
        private static Transform EnsurePanel(EditBuildScreen screen, Button template)
        {
            var menu = template.transform.parent;
            var panel = FindPanel(screen, menu);
            if (panel == null)
                panel = CreatePanel(template);
            var column = menu.parent;
            if (column != null && column.GetComponent<VerticalLayoutGroup>() != null)
            {
                if (panel.parent != column)
                    panel.SetParent(column, false);
                panel.SetSiblingIndex(menu.GetSiblingIndex() + 1);
            }
            else
            {
                if (panel.parent != screen.transform)
                    panel.SetParent(screen.transform, false);
                panel.SetAsLastSibling();
                PlaceBelowMenu(screen, menu, panel);
            }
            panel.gameObject.SetActive(true);
            return panel;
        }

        private static Transform FindPanel(EditBuildScreen screen, Transform menu)
        {
            // Where EnsurePanel put it last time: the menu's column
            // when that is a vertical layout, the screen root otherwise.
            return menu.parent?.Find(PanelName)
                   ?? screen.transform.Find(PanelName);
        }

        private static Transform CreatePanel(Button template)
        {
            var panelObject = new GameObject(
                PanelName, [Il2CppType.Of<RectTransform>()]);

            // Semi-transparent dark background in the game's panel
            // style; not a raycast target, so it never eats clicks
            // meant for what is behind it.
            var background = panelObject.AddComponent<Image>();
            background.color = new Color(0.04f, 0.04f, 0.04f, 0.62f);
            background.raycastTarget = false;

            var vertical = panelObject.AddComponent<VerticalLayoutGroup>();
            vertical.padding = new RectOffset(6, 6, 6, 6);
            vertical.spacing = 4f;
            vertical.childForceExpandWidth = true;
            vertical.childForceExpandHeight = false;
            vertical.childControlWidth = true;
            vertical.childControlHeight = true;

            // Height from content; width comes from the column layout
            // or is set to the menu width in the fallback placement.
            var fitter = panelObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Occupy the same width the layout gives a menu item.
            var layout = panelObject.AddComponent<LayoutElement>();
            var templateLayout = template.GetComponent<LayoutElement>();
            if (templateLayout != null)
            {
                layout.minWidth = templateLayout.minWidth;
                layout.preferredWidth = templateLayout.preferredWidth;
                layout.flexibleWidth = templateLayout.flexibleWidth;
            }
            else
            {
                layout.flexibleWidth = 1f;
            }

            AddHeader(panelObject.transform, template);
            return panelObject.transform;
        }

        // A small caption in the menu button label's own font so it
        // matches the screen.
        private static void AddHeader(Transform panel, Button template)
        {
            try
            {
                var source = template.GetComponentInChildren<TextMeshProUGUI>(true);
                if (source == null)
                    return;
                var headerObject = new GameObject(
                    PanelName + "Header", [Il2CppType.Of<RectTransform>()]);
                headerObject.transform.SetParent(panel, false);
                var header = headerObject.AddComponent<TextMeshProUGUI>();
                header.font = source.font;
                header.fontSize = Math.Max(12f, source.fontSize * 0.85f);
                header.color = new Color(0.75f, 0.75f, 0.75f, 1f);
                header.alignment = TextAlignmentOptions.Left;
                header.text = "WEAPON BUILD BRIDGE";
                header.raycastTarget = false;
                var layout = headerObject.AddComponent<LayoutElement>();
                layout.preferredHeight = header.fontSize + 6f;
                layout.flexibleWidth = 1f;
            }
            catch (Exception e)
            {
                Plugin.LogSource.LogWarning($"Panel header not added: {e.Message}");
            }
        }

        // Fallback when the left column has no vertical layout:
        // anchor to the screen root's top-left and sit under the
        // menu, as wide as the menu.
        private static void PlaceBelowMenu(
            EditBuildScreen screen, Transform menu, Transform panel)
        {
            var menuRect = menu.GetComponent<RectTransform>();
            var panelRect = panel.GetComponent<RectTransform>();
            var rootRect = screen.GetComponent<RectTransform>();
            if (panelRect == null || menuRect == null || rootRect == null)
                return;
            LayoutRebuilder.ForceRebuildLayoutImmediate(menuRect);
            var scale = rootRect.lossyScale.x > 0 ? rootRect.lossyScale.x : 1f;
            var width = menuRect.rect.width * menuRect.lossyScale.x / scale;
            // Menu's bottom-left in root-local coordinates.
            // Computed, not GetWorldCorners: the managed corner
            // array is not filled back through IL2CPP.
            var menuSize = menuRect.rect.size;
            var menuScale = menuRect.lossyScale;
            var bottomLeftWorld = new Vector3(
                menuRect.position.x - menuRect.pivot.x * menuSize.x * menuScale.x,
                menuRect.position.y - menuRect.pivot.y * menuSize.y * menuScale.y,
                menuRect.position.z);
            var bottomLeft = rootRect.InverseTransformPoint(bottomLeftWorld);
            panelRect.anchorMin = new Vector2(0f, 1f);
            panelRect.anchorMax = new Vector2(0f, 1f);
            panelRect.pivot = new Vector2(0f, 1f);
            panelRect.anchoredPosition = new Vector2(
                bottomLeft.x + rootRect.rect.width / 2f,
                bottomLeft.y - rootRect.rect.height / 2f - 8f);
            panelRect.sizeDelta = new Vector2(
                width > 0 ? width : 260f, panelRect.sizeDelta.y);
        }

        private static void CloneButton(
            Transform panel, Button template, string name, string label, Action onClick)
        {
            var existing = panel.Find(name);
            if (existing != null)
            {
                existing.gameObject.SetActive(true);
                ApplyLabel(existing.gameObject, label);
                FitButton(existing.gameObject, template);
                return;
            }

            var clone = UnityEngine.Object.Instantiate(template, panel, false);
            clone.name = name;
            clone.gameObject.SetActive(true);
            clone.interactable = true;
            ApplyLabel(clone.gameObject, label);
            FitButton(clone.gameObject, template);

            clone.onClick.RemoveAllListeners();
            clone.onClick.AddListener(onClick);
        }

        // Full panel width and the template's own height. The icon
        // and label keep the menu item's arrangement, which fits
        // these labels at full width; the earlier half-width grid
        // was what clipped them.
        private static void FitButton(GameObject button, Button template)
        {
            var layout = button.GetComponent<LayoutElement>()
                         ?? button.AddComponent<LayoutElement>();
            layout.minWidth = 0f;
            layout.preferredWidth = 0f;
            layout.flexibleWidth = 1f;
            var templateRect = template.GetComponent<RectTransform>();
            var height = templateRect != null && templateRect.rect.height > 0
                ? templateRect.rect.height
                : templateRect != null
                    ? Math.Abs(templateRect.sizeDelta.y)
                    : 0f;
            if (height > 0)
            {
                layout.preferredHeight = height;
                layout.minHeight = height;
            }
            layout.flexibleHeight = 0f;
        }

        // The label TMP shares its object with a LocalizedText that owns the
        // displayed string. Destroying that component left the label blank
        // (its teardown clears the text), so keep it and point its key at
        // our label instead: a key with no locale entry displays as itself,
        // the same trick UIFixes uses for its cloned controls. Setting the
        // TMP text directly covers the first frame before the locale update.
        private static void ApplyLabel(GameObject button, string label)
        {
            var localized = button.GetComponentsInChildren<LocalizedText>(true);
            foreach (var text in localized)
                text.LocalizationKey = label;
            var tmp = button.GetComponentInChildren<TextMeshProUGUI>(true);
            if (tmp != null)
                tmp.text = label;
            else if (localized.Length == 0)
                Plugin.LogSource.LogWarning(
                    $"Cloned button '{button.name}' has no text label.");
        }
    }

    /// <summary>
    /// Adds an "Export code" button to the weapon modding screen by cloning
    /// its back button. Import belongs to the build editor, so only export
    /// is offered here.
    /// </summary>
    internal sealed class WeaponModdingScreenButtonsPatch : ModulePatch
    {
        private const string ExportButtonName = "WeaponBuildBridgeExport";

        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(
                typeof(WeaponModdingScreen),
                nameof(WeaponModdingScreen.Show),
                new[] { typeof(WeaponModdingScreen.WeaponModdingScreenController) });

        [PatchPostfix]
        public static void Postfix(WeaponModdingScreen __instance)
        {
            try
            {
                var template = __instance._backButton;
                if (template == null || template.transform.parent == null)
                {
                    Plugin.LogSource.LogWarning(
                        "Modding screen has no back button to clone; export button not added.");
                    return;
                }
                var parent = template.transform.parent;
                var existing = parent.Find(ExportButtonName);
                if (existing != null)
                {
                    existing.gameObject.SetActive(true);
                    // OnEnable reapplies the button's own text state; set the
                    // raw label again after activation so it cannot revert
                    // to the cloned back-button text.
                    existing.GetComponent<DefaultUIButton>()?.SetRawText("Export code", 20);
                    return;
                }

                var clone = UnityEngine.Object.Instantiate(template, parent, false);
                clone.name = ExportButtonName;
                clone.transform.SetSiblingIndex(template.transform.GetSiblingIndex() + 1);
                clone.gameObject.SetActive(true);
                clone.Interactable = true;
                // No LocalizedText teardown here either: SetRawText is the
                // button's own raw-label path and survives locale updates.
                clone.SetRawText("Export code", 20);

                clone.OnClick.RemoveAllListeners();
                clone.OnClick.AddListener(
                    () => PresetExporter.ExportFromModdingScreen(__instance));

                if (parent.GetComponent<LayoutGroup>() == null)
                {
                    // Beside the back button, not below it: below is where
                    // the weapon name and stats live.
                    var rect = clone.GetComponent<RectTransform>();
                    var templateRect = template.GetComponent<RectTransform>();
                    if (rect != null && templateRect != null)
                    {
                        var width = templateRect.rect.width > 0
                            ? templateRect.rect.width
                            : Math.Abs(templateRect.sizeDelta.x);
                        if (width <= 0)
                            width = 120f;
                        var position = rect.anchoredPosition;
                        position.x += width + 8f;
                        rect.anchoredPosition = position;
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.LogSource.LogError($"Adding modding screen button failed: {e}");
            }
        }
    }

    /// <summary>
    /// Refills the imported preset name if the screen cleared it while
    /// updating the weapon. Re-importing into an already open editor
    /// transitions the screen and reloads the weapon preview, and that
    /// path rewrites the name field from the build storage, where the
    /// unsaved imported build does not exist.
    /// </summary>
    internal sealed class EditBuildScreenWeaponUpdatePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(
                typeof(EditBuildScreen),
                nameof(EditBuildScreen.WeaponUpdate));

        [PatchPostfix]
        public static void Postfix(EditBuildScreen __instance) =>
            PresetOpener.RefillNameIfEmpty(__instance);
    }

    /// <summary>
    /// Logs the save name window's field limits, only when the Debug
    /// setting is on. They are serialized prefab values, absent from
    /// the reference assemblies, so the only way to learn the game's
    /// real preset name length limit is to read the live field. The
    /// logged values are what the web/mod name cap must match.
    /// </summary>
    internal sealed class EditBuildNameWindowLogPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(
                typeof(EditBuildNameWindow),
                nameof(EditBuildNameWindow.Show),
                new[] { typeof(string), typeof(string), typeof(string) });

        [PatchPostfix]
        public static void Postfix(EditBuildNameWindow __instance, string savedName)
        {
            if (!Plugin.DebugEnabled)
                return;
            var field = __instance._inputField;
            Plugin.DebugLog(
                $"Build name window: saved name '{savedName}', field text '{field?.text}', " +
                $"validation {field?._validationType}, " +
                $"character limit {field?.characterLimit}, " +
                $"min chars {field?._minCharsCount}, " +
                $"max digits {field?._maxDigitsCount}.");
        }
    }
}
