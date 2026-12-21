using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using static DeliveryBot.Editor.HudBuilderUtil;

namespace DeliveryBot.Editor
{
    /// <summary>
    /// Tools > Delivery Bot > Build Mission Flow HUD: generates UI/Panels/MissionFlowHud.prefab, the read-only brick strip
    /// that shows the running flow. The root carries <see cref="MissionFlowHud"/> and stays active; the child Panel (card
    /// background plus the strip) is shown while a flow runs. Nothing in it takes pointer events. Build Sim HUD nests it
    /// as a top-centre panel. Change the layout here, not in the prefab.
    /// </summary>
    public static class MissionFlowHudPrefabBuilder
    {
        public const string PrefabPath = CameraPanelPrefabBuilder.PanelFolder + "/MissionFlowHud.prefab";
        const float k_CardWidth = 140f;
        const float k_CardHeight = 56f;
        const float k_Gap = 24f;
        const float k_Padding = 6f;

        [MenuItem("Tools/Delivery Bot/Build Mission Flow HUD")]
        public static void Build()
        {
            if (!AssetDatabase.IsValidFolder(CameraPanelPrefabBuilder.PanelFolder))
                AssetDatabase.CreateFolder("Assets/DeliveryBot/UI", "Panels");

            var root = new GameObject("MissionFlowHud", typeof(RectTransform));
            try
            {
                Stretch(root.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero);
                var hud = root.AddComponent<MissionFlowHud>();

                var panel = CreatePanel(root.transform, "Panel");
                Stretch(panel, Vector2.zero, Vector2.zero);
                panel.GetComponent<Image>().raycastTarget = false;
                hud.panelRoot = panel.gameObject;

                hud.strip = FlowBrickStripBuilder.Create(panel, "FlowStrip", k_CardWidth, k_CardHeight, k_Gap, false);
                var stripRect = hud.strip.GetComponent<RectTransform>();
                stripRect.anchorMin = new Vector2(0f, 0.5f);
                stripRect.anchorMax = new Vector2(1f, 0.5f);
                stripRect.pivot = new Vector2(0.5f, 0.5f);
                stripRect.offsetMin = new Vector2(k_Padding, -(k_CardHeight + 4f) / 2f);
                stripRect.offsetMax = new Vector2(-k_Padding, (k_CardHeight + 4f) / 2f);
                hud.strip.ReadOnly = true;

                panel.gameObject.SetActive(false);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[DeliveryBot] Built {PrefabPath}. Run Tools > Delivery Bot > Build Sim HUD to nest it.");
        }
    }
}
