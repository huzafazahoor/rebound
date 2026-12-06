using System.Collections.Generic;
using System.IO;
using GameKit.UIArchitecture;
using TankArena.Game;
using TankArena.Game.Ui;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace TankArena.EditorTools
{
    /// <summary>
    /// Builds the UI from the Layer Lab pack in the GameKit submodule: the <see cref="UiKit"/> asset
    /// (fonts, sprites, icons), one prefab per GameKit view, the layer canvas, and the UiManager,
    /// EventSystem and <see cref="GameUi"/> in the scene.
    /// </summary>
    public static class UiSetup
    {
        private const string LayerLab = "Assets/GameKit/Layer Lab/GUI Pro-CasualGame";
        private const string Picto128 = LayerLab + "/ResourcesData/Sprite/Components/Icon_PictoIcons/128";
        private const string Fonts = LayerLab + "/ResourcesData/Fonts";
        private const string UiDir = "Assets/TankArena/UI";
        private const string KitPath = "Assets/TankArena/Data/UiKit.asset";

        public static UiKit BuildKit(GameArt art)
        {
            var kit = AssetDatabase.LoadAssetAtPath<UiKit>(KitPath);
            if (kit == null)
            {
                kit = ScriptableObject.CreateInstance<UiKit>();
                AssetDatabase.CreateAsset(kit, KitPath);
            }

            kit.Display = Load<TMP_FontAsset>($"{Fonts}/LilitaOne-Regular Outline_Extended ASCII_54 SDF.asset");
            kit.DisplaySmall = Load<TMP_FontAsset>($"{Fonts}/LilitaOne-Regular Outline_Extended ASCII_32 SDF.asset");
            kit.Body = Load<TMP_FontAsset>("Assets/GameKit/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");

            kit.ButtonBlue = Sprite("Button01_Blue");
            kit.ButtonYellow = Sprite("Button01_Yellow");
            kit.ButtonRed = Sprite("Button01_Red");
            kit.ButtonGreen = Sprite("Button01_Green");
            kit.ButtonGray = Sprite("Button01_Gray");
            kit.ButtonPurple = Sprite("Button01_Purple");
            kit.ButtonCircle = Sprite("Button_Circle147_Navy");
            kit.ButtonSquare = Sprite("Button_Square03_Navy");

            kit.Panel = Sprite("BasicFrame_Round20");
            kit.Popup = Sprite("Popup01_Single_Navy");
            kit.Pill = Sprite("Label_Round02_White");
            kit.TimerBg = Sprite("Play_Time_Bg_pvp");
            kit.Tab = Sprite("Menu_TopBtn");
            kit.TabFocus = Sprite("Menu_TopBtn_Focus");
            kit.RibbonBlue = Sprite("Title_Ribbon_Bg_Blue");
            kit.RibbonOrange = Sprite("Title_Ribbon_Bg_Orange");
            kit.RibbonYellow = Sprite("Title_Ribbon_Bg_Yellow");
            kit.ActionBlue = Sprite("Play_ActionText_Frame_Blue");
            kit.ActionOrange = Sprite("Play_ActionText_Frame_Orange");
            kit.ActionPurple = Sprite("Play_ActionText_Frame_Purple");
            kit.ActionRed = Sprite("Play_ActionText_Frame_Red");
            kit.VsText = Sprite("Image_Vs_text");
            kit.Glow = Sprite("Common_Popup_Glow");
            kit.TitleLine = Sprite("Common_Popup_TitleLIne");

            kit.SliderBg = Sprite("Slider_Basic02_Bg");
            kit.SliderFill = Sprite("Slider_Basic02_Fill_White");
            kit.SliderHandle = Sprite("Slider_Handle_Icon");
            kit.SwitchOnFrame = Sprite("Toggle_Switch_On_Frame");
            kit.SwitchOnHandle = Sprite("Toggle_Switch_On_Handle");
            kit.SwitchOffFrame = Sprite("Toggle_Switch_Off_Frame");
            kit.SwitchOffHandle = Sprite("Toggle_Switch_Off_Handle");
            kit.BarBg = Sprite("Slider_BasicTrapezoid01_Bg");
            kit.BarFill = Sprite("Slider_BasicTrapezoid01_Fill_White");

            kit.IconPlay = Sprite("Icon_PictoIcon_Play");
            kit.IconPause = Sprite("Icon_PictoIcon_Pause");
            kit.IconClose = Sprite("Icon_PictoIcon_Close");
            kit.IconCrown = Sprite("Icon_StatsIcon_Crown");
            kit.IconBattle = Sprite("Icon_ImageIcon_Knife_Battle");
            kit.IconTuning = Sprite("Pictoicon_Slidebar", Picto128);
            kit.IconEye = Sprite("Pictoicon_Eyeball", Picto128);
            kit.IconNew = Sprite("Pictoicon_Refresh", Picto128);
            kit.IconDice = Sprite("Pictoicon_Dice", Picto128);
            kit.IconSkull = Sprite("Pictoicon_Skull", Picto128);
            kit.IconSound = Sprite("Icon_PictoIcon_Sound_on");
            kit.IconSoundOff = Sprite("Icon_PictoIcon_Sound_off");

            kit.Art = art;
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            return kit;
        }

        private static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null) throw new FileNotFoundException($"UI asset not found: {path}");
            return asset;
        }

        /// <summary>Finds a Layer Lab sprite by file name (the pack mixes .png and .Png).</summary>
        private static Sprite Sprite(string name, string folder = LayerLab)
        {
            foreach (string guid in AssetDatabase.FindAssets(name + " t:Sprite", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) != name) continue;
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sprite != null) return sprite;
            }
            throw new FileNotFoundException($"Layer Lab sprite not found: {name} in {folder}");
        }

        /// <summary>Adds the EventSystem, GameKit's UiManager (with every view registered) and the game's UI coordinator.</summary>
        public static void AddToScene(GameObject gameRoot, GameController game, UiKit kit)
        {
            Directory.CreateDirectory(UiDir);
            Canvas canvas = BuildCanvasPrefab();
            var views = new List<Views>
            {
                ViewPrefab<MatchHud>("MatchHud"),
                ViewPrefab<TuningPanel>("TuningPanel"),
                ViewPrefab<VsScreen>("VsScreen"),
                ViewPrefab<ResultsPopup>("ResultsPopup"),
            };

            var esGo = new GameObject("EventSystem");
            var es = esGo.AddComponent<EventSystem>();
            es.sendNavigationEvents = false;
            esGo.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();

            var managerGo = new GameObject("UiManager");
            var manager = managerGo.AddComponent<UiManager>();
            var so = new SerializedObject(manager);
            so.FindProperty("views.canvasPrefab").objectReferenceValue = canvas;
            SerializedProperty list = so.FindProperty("views.allViews");
            list.arraySize = views.Count;
            for (int i = 0; i < views.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = views[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            var ui = gameRoot.AddComponent<GameUi>();
            ui.Game = game;
            ui.Kit = kit;
        }

        private static Canvas BuildCanvasPrefab()
        {
            string path = $"{UiDir}/LayerCanvas.prefab";
            var go = new GameObject("LayerCanvas", typeof(RectTransform)) { layer = 5 };
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 |
                                              AdditionalCanvasShaderChannels.Normal |
                                              AdditionalCanvasShaderChannels.Tangent;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(2560, 1440);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;
            scaler.referencePixelsPerUnit = 100f;
            go.AddComponent<GraphicRaycaster>();
            go.AddComponent<AdaptiveCanvasScaler>();
            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<Canvas>();
        }

        /// <summary>
        /// A view prefab is just a full-screen root with the view's script: each view composes its
        /// own content from the UiKit when GameKit's UiManager first shows it.
        /// </summary>
        private static T ViewPrefab<T>(string name) where T : Views
        {
            string path = $"{UiDir}/{name}.prefab";
            var go = new GameObject(name, typeof(RectTransform)) { layer = 5 };
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            go.AddComponent<CanvasGroup>();
            go.AddComponent<T>();
            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<T>();
        }
    }
}
